"""What the first-run page and the Agent page need: which programs are here, which are signed in, and connecting them.

Every sign-in happens in the provider's own window. Nothing is typed for the owner and no login is read.
"""
import asyncio
import time
import winreg

import claude_room
import cli
import codex_room
import dot_background
from settings import DATA

FRESH = 45  # seconds a status answer is reused
WEBVIEW = r"SOFTWARE\{}Microsoft\EdgeUpdate\Clients\{{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}}"


def webview():
    """Edge WebView2 is part of Windows 11 and most of Windows 10. The private chats and social pages need it."""
    for root, middle in ((winreg.HKEY_LOCAL_MACHINE, "WOW6432Node\\"), (winreg.HKEY_LOCAL_MACHINE, ""), (winreg.HKEY_CURRENT_USER, "")):
        try:
            with winreg.OpenKey(root, WEBVIEW.format(middle)) as key:
                version = winreg.QueryValueEx(key, "pv")[0]
                if version and version != "0.0.0.0":
                    return True
        except OSError:
            continue
    return False


class Setup:
    def __init__(self, hub, rooms=None, outside=None):
        self.hub, self.rooms, self.outside = hub, rooms, outside
        self.found, self.at = None, 0
        self.lock = asyncio.Lock()
        self.windows = {}  # agent -> task that waits for its sign-in window to close
        self.version = 0
        self.looking = None

    async def programs(self, again=False):
        async with self.lock:
            if again or self.found is None or time.monotonic()-self.at > FRESH:
                claude, codex = await asyncio.gather(claude_room.login(), codex_room.login())
                self.found = dict(claude=claude, codex=codex, neon="ok" if cli.agy_exe() else "missing",
                                  webview=webview())
                self.at = time.monotonic()
        return self.found

    def driver(self, agent):
        """The hidden page of a private chat: its worker, and the switch that lets the Hub send there."""
        if agent == "dot":
            return self.hub.direct.background
        if agent in self.hub.companions:
            return self.hub.companions[agent]
        raise ValueError("無效的 Agent")

    async def view(self, again=False):
        return dict(settings=self.hub.settings.view(), programs=await self.programs(again), signing=list(self.windows),
                    looks=self.hub.faces.looks())

    async def tools(self, op, data):
        """The owner's own MCP servers. Reading a pasted setting starts nothing, only \"add\" does."""
        own = self.hub.own
        if op == "list" and not data:
            pass
        elif op == "read" and set(data) == {"text"}:
            return {"found": own.preview(data["text"])}
        elif op == "add" and set(data) == {"text", "names"}:
            return {"added": await own.add(data["text"], data["names"]), "servers": own.view()}
        elif op == "switch" and set(data) == {"server", "tool", "key", "value"}:
            own.switch(data["server"], data["tool"], data["key"], data["value"])
        elif op == "page" and set(data) == {"server", "page", "on"}:
            own.show(data["server"], data["page"], data["on"])
        elif op == "again" and set(data) == {"server"}:
            await own.again(data["server"])
        elif op == "remove" and set(data) == {"server"}:
            gone = await own.remove(data["server"])
            if self.rooms:
                await self.rooms.forget_tools(gone)
        else:
            raise ValueError("無效的設定")
        return {"servers": own.view()}

    async def action(self, data):
        op = data.pop("op", None)
        if isinstance(op, str) and op.startswith("tools-"):
            return await self.tools(op.removeprefix("tools-"), data)
        if self.outside and isinstance(op, str) and op.startswith(("phone-", "guests-")):
            return await self.outside.action(op, data)
        if op == "view" and set(data) <= {"again"}:
            return await self.view(data.get("again") is True)
        if op == "settings":
            if data.get("withdraw") == "direct":
                # An unfinished message stops this with a sentence, and the switch stays as it was.
                self.all_off()
            changed = self.hub.settings.change(data)
            if data.get("agree") == "direct":
                self.official()
            return changed
        if op == "picture" and set(data) in ({"who", "data"}, {"who", "look"}):
            self.hub.faces.change(**data)
            self.version += 1
            return {"ok": True}
        if op == "login" and set(data) == {"agent"} and data["agent"] in ("claude", "codex"):
            cli.open_login(data["agent"])
            self.found = None
            return {"ok": True}
        if op == "reconnect" and set(data) == {"agent"}:
            if not self.hub.settings.agreed("direct"):
                raise ValueError("請先看過直接對話的說明並同意，再連接")
            if data["agent"] in self.windows:
                raise ValueError("登入視窗已經開著，完成後把它關掉就會連上")
            self.resume(data["agent"])
            return {"ok": True}
        if op in ("connect", "disconnect") and set(data) <= {"agent", "fresh"}:
            agent = data.get("agent")
            self.driver(agent)
            if op == "disconnect":
                self.switch(agent, False)
                return {"ok": True}
            if not self.hub.settings.agreed("direct"):
                raise ValueError("請先看過直接對話的說明並同意，再連接")
            if agent in self.windows:
                raise ValueError("登入視窗已經開著，完成後把它關掉就會連上")
            self.switch(agent, False)
            if data.get("fresh") is True:
                (self.hub.direct if agent == "dot" else self.hub.companions[agent]).forget()
            task = asyncio.create_task(self.sign_in(agent))
            self.windows[agent] = task
            self.version += 1
            task.add_done_callback(lambda t: self.closed(agent, t))
            return {"ok": True}
        raise ValueError("無效的設定")

    def official(self):
        """Look for Dot's official picture without holding anything up. Only the installed copy looks."""
        if self.hub.folder == DATA and not self.looking:
            self.looking = asyncio.create_task(asyncio.to_thread(self.hub.faces.fetch_dot))
            self.looking.add_done_callback(self.looked)

    def looked(self, task):
        self.looking = None
        if not task.cancelled() and not task.exception() and task.result():
            self.version += 1

    def all_off(self):
        for agent in ("dot", "duet", "muse"):
            self.switch(agent, False)

    def switch(self, agent, on):
        driver = self.driver(agent)
        if agent == "dot":
            if not on and (self.hub.direct.active() or driver.queued()):
                raise ValueError("還有訊息正在送給 Dot，請等它完成再切換")
            if driver.enabled != on:
                with self.hub.db:
                    driver.select(on)
            if self.hub.direct.enabled != on:
                with self.hub.db:
                    self.hub.db.execute("INSERT OR REPLACE INTO dot_direct_config VALUES(1,?)", (on,))
        elif driver.enabled != on:
            driver.owner({"enabled": on})

    def resume(self, agent):
        """Start the hidden page again with the sign-in and the conversation it already has."""
        driver = self.driver(agent)
        if not driver.enabled or agent == "dot" and not self.hub.direct.enabled:
            self.switch(agent, True)
        elif agent == "dot":
            with self.hub.db:
                driver.select(True)
        else:
            driver.owner({"enabled": True})

    def closed(self, agent, task):
        self.windows.pop(agent, None)
        self.version += 1
        if not task.cancelled():
            task.exception()

    async def sign_in(self, agent):
        """Open the provider's page in a window. When the owner closes it, the hidden page takes over."""
        driver = self.driver(agent)
        for _ in range(40):  # the hidden page still holds the sign-in folder until it is closed
            if driver.proc is None:
                break
            await asyncio.sleep(0.25)
        exe = dot_background.EXE.with_name(agent.title()+"Background.exe")
        if not exe.is_file():
            raise ValueError("找不到背景程式")
        p = await asyncio.create_subprocess_exec(str(exe), stdin=asyncio.subprocess.DEVNULL,
            stdout=asyncio.subprocess.DEVNULL, stderr=asyncio.subprocess.DEVNULL)
        if await p.wait() == 0 and self.hub.settings.agreed("direct"):
            self.switch(agent, True)

    def stop(self):
        for task in self.windows.values():
            task.cancel()
