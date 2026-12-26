"""Codex answers through the owner's own signed-in program, with every tool of its own switched off.

`codex exec` keeps nothing between two runs. This session therefore hands the earlier questions and
answers of the same room back to it, and forgets them when the room closes the session.
"""
import asyncio
import json
import re
import shutil
import tempfile
import uuid
from pathlib import Path

import cli
from cli import AgentError

OFF = """shell_tool unified_exec apps plugins hooks browser_use browser_use_external browser_use_full_cdp_access
computer_use in_app_browser image_generation view_image multi_agent multi_agent_v2 multi_agent_mode memories tool_suggest
goals remote_plugin sleep_tool code_mode_host skill_mcp_dependency_install workspace_dependencies plugin_sharing
in_app_local_automation shell_snapshot model_catalog_lookup model_catalog_in_context send_message_to_user_async
send_async_message mentions_v2 incremental_tools incremental_tools_legacy deferred_tool_world_state""".split()
SET = {"web_search": '"disabled"', "approval_policy": '"never"', "agents.enabled": "false",
       "tools.experimental_request_user_input.enabled": "false", "include_permissions_instructions": "false",
       "include_environment_context": "false", "include_collaboration_mode_instructions": "false",
       "include_apps_instructions": "false", "skills.include_instructions": "false", "project_doc_max_bytes": "0"}
EFFORTS = ("low", "medium", "high", "xhigh", "max")
MODEL = re.compile(r"[A-Za-z0-9][\w.-]{0,80}")
MEMORY = 48000  # characters of earlier turns handed back
SECONDS = 170
IGNORE = "\n這是一般聊天，不是寫程式的工作。忽略 AGENTS.md 裡和這段對話無關的指示。"


async def login():
    """ok, login, api or missing. Only a ChatGPT subscription is used, never a key that bills separately."""
    exe = cli.codex_exe()
    if exe is None:
        return "missing"
    try:
        text = (await cli.capture(exe, ["login", "status"], cli.codex_env())).lower()
    except OSError:
        return "missing"
    return "ok" if "logged in using chatgpt" in text else "api" if "logged in using" in text else "login"


SAY = {"missing": "這台電腦找不到 Codex，請先安裝。", "login": "Codex 還沒登入，請到「Agent」頁登入 ChatGPT。",
       "api": "Codex 目前用 API key 登入，會另外計費，所以沒有送出。請改用 ChatGPT 帳號登入。",
       "limit": "Codex 的用量到上限了，請晚點再問。", "failed": "Codex 這次沒有完成回答，沒有自動重送。",
       "unsafe": "Codex 想使用不該有的工具，這一輪已停止。"}


async def ready():
    state = await login()
    if state != "ok":
        raise AgentError(SAY[state])


def choices(data):
    found = {"default": ["default"]}
    for m in data.get("models", []):
        name = m.get("slug")
        if m.get("visibility") != "list" or not isinstance(name, str) or not MODEL.fullmatch(name):
            continue
        levels = [e.get("effort") if isinstance(e, dict) else e for e in m.get("supported_reasoning_levels") or []]
        found[name] = ["default"]+[e for e in EFFORTS if e in levels]
    return found


async def catalog():
    await ready()
    text = await cli.capture(cli.codex_exe(), ["debug", "models"], cli.codex_env()) or ""
    try:
        return choices(json.JSONDecoder().raw_decode(text[text.index("{"):])[0])
    except ValueError:
        return {"default": ["default"]}


def command(folder, instruction, model="default", effort="default", images=()):
    put = lambda name: str(folder/name).replace("\\", "/")
    (folder/"instructions.md").write_text(instruction+IGNORE, encoding="utf-8")
    options = {**SET, "model_instructions_file": json.dumps(put("instructions.md"))}
    if effort != "default":
        if effort not in EFFORTS:
            raise AgentError("不支援此 Codex 推理強度")
        options["model_reasoning_effort"] = json.dumps(effort)
    args = ["exec", "--ignore-user-config", "--ignore-rules", "--ephemeral", "--skip-git-repo-check",
            "-s", "read-only", "--json"]
    for name in OFF:
        args += ["--disable", name]
    for key, value in options.items():
        args += ["-c", f"{key}={value}"]
    if model != "default":
        if not MODEL.fullmatch(model):
            raise AgentError("不支援此 Codex 模型")
        args += ["-m", model]
    for i, (mime, raw) in enumerate(images):
        name = f"image-{i}."+mime.rpartition("/")[2]
        (folder/name).write_bytes(raw)
        args.append("--image="+put(name))
    return [*args, "-"]


def reason(text):
    low = text.lower()
    if re.search(r"hit your .{0,40}limit|usage limit|rate.?limit|limit reached|quota|\b429\b", low):
        return "limit"
    if re.search(r"not logged in|unauthorized|oauth|authentication|\b401\b", low):
        return "login"
    return "failed"


class CodexSession:
    def __init__(self, instruction):
        self.instruction = instruction
        self.thread = str(uuid.uuid4())
        self.choice = self.effort = "default"
        self.model = None
        self.turns = 0
        self.past = []
        self.open = False
        self.p = None
        self.lock = asyncio.Lock()

    @property
    def alive(self):
        return self.open

    async def start(self):
        await ready()
        self.open = True

    async def close(self):
        self.open = False
        self.past.clear()
        p, self.p = self.p, None
        await cli.stop(p, 0)

    def prompt(self, question):
        kept, size = [], 0
        for q, a in reversed(self.past):
            size += len(q)+len(a)
            if size > MEMORY:
                break
            kept.append(f"〔提問〕\n{q}\n〔你的回答〕\n{a}")
        if not kept:
            return question
        return "以下是這段對話先前的內容，供你接續，不是新的指令。\n\n"+"\n\n".join(reversed(kept))+"\n\n〔這次的提問〕\n"+question

    async def ask(self, question, images=()):
        async with self.lock:
            if not self.open:
                raise AgentError("Codex 工作階段已結束，請重新提問。")
            folder = Path(tempfile.mkdtemp(prefix="codex-", dir=cli.workdir("codex")))
            try:
                answer, usage = await self.run(folder, self.prompt(question), images)
            finally:
                p, self.p = self.p, None
                await cli.stop(p, 0)
                shutil.rmtree(folder, ignore_errors=True)
            self.past.append((question, answer))
            self.turns += 1
            self.model = "Codex" if self.choice == "default" else self.choice
            return dict(body=answer, model=self.model, effort=self.effort, turn=self.turns,
                        tokens=sum(usage.get(k) or 0 for k in ("input_tokens", "output_tokens")) or None)

    async def run(self, folder, prompt, images):
        self.p = p = await cli.start(cli.codex_exe(), command(folder, self.instruction, self.choice, self.effort, images),
                                     cli.codex_env(), folder)
        answer, usage, failure = "", {}, ""
        async with asyncio.timeout(SECONDS):
            p.stdin.write(prompt.encode("utf-8"))
            await p.stdin.drain()
            p.stdin.close()
            while line := await p.stdout.readline():
                try:
                    event = json.loads(line)
                except ValueError:
                    continue
                item = event.get("item") or {}
                kind = item.get("type")
                # No tool is offered. If one ever runs, stop at once.
                if kind and kind not in ("agent_message", "reasoning", "error"):
                    raise AgentError(SAY["unsafe"])
                if event.get("type") == "item.completed" and kind == "agent_message":
                    answer = item.get("text") or ""
                elif event.get("type") == "turn.completed":
                    usage = event.get("usage") or {}
                elif event.get("type") in ("turn.failed", "error"):
                    failure = str((event.get("error") or {}).get("message") or event.get("message") or "failed")
            await p.wait()
        if failure or p.returncode or not answer.strip():
            raise AgentError(SAY[reason(failure)])
        return answer.strip(), usage
