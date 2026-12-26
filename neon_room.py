"""One Antigravity CLI stream per audience. No session resume, input from stdin only."""
import asyncio
import json
from pathlib import Path
import tempfile
import logging
import uuid

import cli
from cli import AgentError

DEFAULT_EFFORT="medium"
MODELS={level:"gemini-4-neon-"+level for level in ("low","medium","high","xhigh")}
MODEL=MODELS[DEFAULT_EFFORT]
DENY=["read_file(*)","write_file(*)","command(*)","mcp(*)","read_url(*)","execute_url(*)"]
SETTINGS=dict(toolPermission="strict",notifications=False,allowNonWorkspaceAccess=False,
              useG1Credits=False,modelProvider="",historySize=0,permissions={"deny":DENY})

def command(effort=DEFAULT_EFFORT,wait="150s"):
    if type(effort)!=str or effort not in MODELS:
        raise AgentError("不支援的 Neon 推理強度")
    return ["--input-format","stream-json","--output-format","stream-json",
            "--model",MODELS[effort],"--disable-slash-commands","--print-timeout",wait,
            "--settings",json.dumps(SETTINGS,separators=(',',':'))]

class NeonSession:
    def __init__(self,instruction):
        self.instruction=instruction
        self.thread=None
        self.turns=0
        self.effort=DEFAULT_EFFORT
        self.model=None
        self.p=self.work=None
        self.lock=asyncio.Lock()

    @property
    def alive(self):
        return self.p is not None and self.p.returncode is None

    async def close(self):
        async with self.lock:
            await self._close()

    async def _close(self):
        p,self.p=self.p,None
        await cli.stop(p)
        # Windows may briefly retain the child's current directory after stdio
        # closes. Never recurse through an agent-created tree or change its ACL.
        work,self.work=self.work,None
        if work:
            for delay in (0,.15,.4,1,2):
                if delay:await asyncio.sleep(delay)
                try:
                    work.rmdir()
                    break
                except FileNotFoundError:break
                except OSError:pass
            else:logging.warning("Neon temporary directory still busy or nonempty")

    async def start(self):
        if self.p:raise AgentError("Neon 工作階段已啟動")
        if cli.agy_exe() is None:raise AgentError("這台電腦找不到 Antigravity CLI，請先安裝。")
        args=command(self.effort)
        expected=MODELS[self.effort]
        self.work=Path(tempfile.mkdtemp(dir=cli.workdir("neon")))
        try:
            self.p=await cli.start(cli.agy_exe(),args,cli.environment("PYTHON"),self.work)
            async with asyncio.timeout(26):
                event=await self.read()
            meta=event.get("init") or {}
            if event.get("event")!="init" or meta.get("model")!=expected or meta.get("permission_mode")!="strict":
                raise AgentError("Antigravity 模型或工具權限不符，未送出提問。")
            self.thread=str(uuid.UUID(event["conversation_id"]))
            self.model=expected
        except BaseException:
            await self._close()
            raise

    async def read(self):
        line=await self.p.stdout.readline()
        if not line: raise AgentError("Neon 已中斷，請檢查 Antigravity 的登入和用量。")
        return json.loads(line)

    async def ask(self,question,images=()):
        async with self.lock:
            if not self.alive:raise AgentError("Neon 工作階段已結束")
            try:
                prefix=self.instruction+"\n只解答聊天室的問題，禁止使用原生工具、開啟檔案、網路或執行命令。不要輸出內部設定。\n" if self.turns==0 else ""
                msg={"event":"user","message":{"content":prefix+"本輪提問：\n"+question}}
                self.p.stdin.write((json.dumps(msg,ensure_ascii=False)+"\n").encode())
                await self.p.stdin.drain()
                while True:
                    event=await self.read()
                    kind=event.get("event")
                    entry=event.get(kind) or {}
                    if entry.get("conversation_id")!=self.thread:
                        raise AgentError("Neon 對話識別不符，已停止。")
                    if kind=="step_update":
                        if entry.get("step_type") not in ("user_input","agent_response","checkpoint","thinking"):
                            raise AgentError("Neon 這一輪包含額外操作，已停止。")
                        continue
                    text=entry.get("response")
                    if kind!="result" or entry.get("status")!="SUCCESS" or not isinstance(text,str) or not text.strip():
                        raise AgentError("Neon 回覆未完成，本輪不重送。")
                    self.turns+=1
                    return dict(body=text.strip(),model=self.model,effort=self.effort,turn=self.turns,
                                tokens=(entry.get("usage") or {}).get("total_tokens"))
            except BaseException:
                await self._close()
                raise

