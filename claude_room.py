"""Room-local Claude Code streaming session. No native tools, project, MCP, plugins, hooks or memory files."""
import asyncio
import base64
import json
import re
import uuid

import cli
from cli import AgentError

async def _shutdown(proc):
    await cli.stop(proc)

async def login():
    """ok, login, api or missing. Only a Claude subscription is used, never an API key."""
    exe=cli.claude_exe()
    if exe is None:return "missing"
    try:
        out=await cli.capture(exe,["auth","status","--json"],cli.claude_env())
        state=json.JSONDecoder().raw_decode(out[out.index("{"):])[0]
    except OSError:return "missing"
    except ValueError:return "login"
    if not state.get("loggedIn"):return "login"
    if (state.get("authMethod")!="claude.ai" or state.get("apiProvider")!="firstParty" or state.get("apiKeySource")
        or state.get("subscriptionType") not in {"max","pro","ultra","team","enterprise"}):return "api"
    return "ok"

SAY={"missing":"這台電腦找不到 Claude Code，請先安裝。","login":"Claude Code 還沒登入，請到「Agent」頁登入。",
     "api":"Claude Code 目前不是用訂閱帳號登入，會另外計費，所以沒有送出。請改用 Claude 訂閱帳號登入。"}

async def status():
    state=await login()
    if state!="ok":raise AgentError(SAY[state])
    return True

def stream_args(thread,instruction):
    return ["-p","--strict-mcp-config","--tools","","--setting-sources","","--safe-mode","--no-chrome",
            "--disable-slash-commands","--permission-mode","dontAsk","--no-session-persistence",
            "--input-format","stream-json","--output-format","stream-json","--verbose",
            "--session-id",thread,"--system-prompt",instruction]

async def launch(*args):
    return await cli.start(cli.claude_exe(),args,cli.claude_env(),cli.workdir("claude"))

EFFORTS=("low","medium","high","xhigh","max")

def choices(response):
    # Use the subscription's resolved IDs. Never accept arbitrary CLI flags or
    # environment overrides from a browser. "default" deliberately omits --model.
    available={}
    for m in response.get("models",[]):
        resolved=m.get("resolvedModel","")
        if not isinstance(resolved,str) or not re.fullmatch(r"claude-[a-z0-9.-]{1,80}",resolved):continue
        name="default" if m.get("value")=="default" else resolved
        levels=m.get("supportedEffortLevels") or []
        available[name]=dict(resolved=resolved,levels=["default"]+[e for e in EFFORTS
            if m.get("supportsEffort") and e in levels])
    if not available: raise AgentError("Claude Code 未提供模型清單")
    return available

async def catalog():
    await status()
    sid=str(uuid.uuid4())
    p=await launch(*stream_args(sid,"List capabilities only."))
    try:
        req=dict(type="control_request",request_id=sid,request=dict(subtype="initialize",hooks={},sdkMcpServers=[]))
        p.stdin.write((json.dumps(req)+"\n").encode())
        await p.stdin.drain()
        async with asyncio.timeout(20):
            while line:=await p.stdout.readline():
                msg=json.loads(line)
                if msg.get("type")!="control_response": continue
                reply=msg.get("response",{})
                if reply.get("request_id")!=sid or reply.get("subtype")!="success":break
                return choices(reply["response"])
        raise AgentError("無法取得 Claude Code 模型")
    finally: await _shutdown(p)

def selection(model,effort):
    args=[]
    if model!="default":
        if not re.fullmatch(r"claude-[a-z0-9.-]{1,80}",model):raise AgentError("不支援此 Claude 模型")
        args+=["--model",model]
    if effort!="default":
        if effort not in EFFORTS:raise AgentError("不支援此 Claude 推理強度")
        args+=["--effort",effort]
    return args

def failure(event):
    # Never relay raw provider errors, credentials or protocol messages to a shared room.
    detail=str(event.get("result","")).lower()+" "+str(event.get("errors",[])).lower()
    if any(x in detail for x in ("unauthorized","authenticat","oauth","401","login","log in","sign in","revoked")):
        return AgentError("Claude 登入已失效，請到「Agent」頁重新登入。")
    if any(x in detail for x in ("rate limit","usage limit","429","limit reached")):
        return AgentError("Claude 額度或速率受限，未切換其他計費方式。")
    return AgentError("Claude Code 未完成回答，本次上下文已中止，未自動重送。")

class ClaudeSession:
    """A single ordered JSONL conversation, lifetime bounded by the Hub's room policy."""
    def __init__(self,instruction):
        self.instruction=instruction
        self.thread=str(uuid.uuid4())
        self.p=None
        self.model=None
        self.turns=0
        self.choice="default"
        self.effort="default"
        self.lock=asyncio.Lock()

    @property
    def alive(self):
        return self.p is not None and self.p.returncode is None

    async def start(self):
        if self.p is not None: raise AgentError("Claude Code 重複啟動")
        await status()
        self.p=await launch(*stream_args(self.thread,self.instruction),*selection(self.choice,self.effort))

    async def close(self):
        p,self.p=self.p,None
        await _shutdown(p)

    async def ask(self,question,images=()):
        async with self.lock:
            if not self.alive: raise AgentError("Claude 工作階段已中斷，請重新提問。")
            try:
                return await self._turn(question,images)
            except BaseException:
                await self.close()
                raise

    async def _turn(self,question,images=()):
        content=[*({"type":"image","source":{"type":"base64","media_type":mime,"data":base64.b64encode(raw).decode()}}
                   for mime,raw in images),{"type":"text","text":question}]
        packet={"type":"user","session_id":self.thread,"parent_tool_use_id":None,
                "message":{"role":"user","content":content if images else question}}
        self.p.stdin.write((json.dumps(packet,ensure_ascii=False)+"\n").encode())
        await self.p.stdin.drain()
        while True:
            line=await self.p.stdout.readline()
            if not line: raise AgentError("Claude Code 已中斷，未自動重送。")
            e=json.loads(line)
            kind=e.get("type")
            if e.get("session_id") not in (None,"",self.thread):
                raise AgentError("Claude 工作階段識別不符，已中止。")
            if kind=="system" and e.get("subtype")=="init":
                if (e.get("tools") or e.get("mcp_servers") or e.get("permissionMode")!="dontAsk"
                    or e.get("apiKeySource") not in ("none",None)):
                    raise AgentError("Claude 工具或帳號來源與隔離設定不符，已中止。")
                self.model=e.get("model") or "Claude Code"
                if self.choice!="default" and self.model!=self.choice:
                    raise AgentError("Claude Code 的實際模型與房間選擇不符，已停止。")
            if kind=="assistant" and self.choice!="default" and e.get("message",{}).get("model") not in (None,self.choice):
                raise AgentError("Claude Code 回覆模型與選擇不符，已停止。")
            if kind in ("control_request","tool_use","tool_result"):
                raise AgentError("Claude 工作階段不允許呼叫原生工具。")
            if kind=="assistant" and any(b.get("type") in ("tool_use","server_tool_use")
                    for b in e.get("message",{}).get("content",[]) if isinstance(b,dict)):
                raise AgentError("已拒絕 Claude 的額外工具要求。")
            if kind!="result": continue
            if e.get("is_error") or e.get("subtype")!="success": raise failure(e)
            answer=e.get("result")
            if e.get("session_id")!=self.thread or not self.model or not isinstance(answer,str) or not answer.strip():
                raise AgentError("Claude 回覆不完整，已停止此工作階段。")
            self.turns+=1
            usage=e.get("usage") or {}
            return dict(body=answer.strip(),model=self.model,effort=self.effort,turn=self.turns,
                        tokens=sum(usage.get(k) or 0 for k in ("input_tokens","output_tokens",
                              "cache_read_input_tokens","cache_creation_input_tokens")) or None)


