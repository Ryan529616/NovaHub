"""Pages the owner adds beside the chats: MCP Apps from a server that own_tools.py connected.

A page is shown in a frame without an origin. It cannot reach the Hub, its data or another page, only its own server through
the few requests the Hub passes on, and the websites it named when it was connected.
A folder with an MCPB manifest.json can be connected by its path. Reading the manifest starts nothing.
"""
import asyncio
import base64
import json
import re
import time
from pathlib import Path

MARK = "io.github.ryan529616.agent-hub"  # our own keys, in a manifest and in the _meta of a result
MIME = "text/html;profile=mcp-app"
ICON, HTML = 64*1024, 6*1024*1024
LOOK, AGAIN = 30, 300         # seconds between two looks at an unread count, and after a look that failed
SITE = re.compile(r"(https|wss)://(\*\.)?[a-z0-9-]+(\.[a-z0-9-]+)+(:\d{1,5})?")
IMAGE = {".svg": "image/svg+xml", ".png": "image/png"}


class ToolError(ValueError):
    """A sentence for the owner."""


def part(value, key, kind=dict):
    """value[key] when it has the expected shape, else an empty one. Everything here was written by someone else."""
    found = value.get(key) if isinstance(value, dict) else None
    return found if isinstance(found, kind) else kind()


# A folder that describes itself ---------------------------------------------------------------------------------------

def folder(text):
    """The folder a pasted path means, or nothing when the text is something else."""
    text = text.strip().strip('"')
    if "\n" in text or not re.match(r"[A-Za-z]:[\\/]", text):
        return None
    path = Path(text)
    try:
        if path.name.lower() == "manifest.json" and path.is_file():
            return path.parent
        return path if path.is_dir() else None
    except (OSError, ValueError):
        return None


def sentences(value):
    value = value if isinstance(value, list) else [value]
    return [s for s in (re.sub(r"\s+", " ", v).strip()[:200] for v in value[:12] if isinstance(v, str)) if s]


def manifest(path):
    """What manifest.json says: how to start the server, and what its author says it does."""
    try:
        raw = (path/"manifest.json").read_bytes()
        data = json.loads(raw.decode("utf-8-sig")) if len(raw) < 200_000 else None
    except FileNotFoundError:
        raise ToolError("這個資料夾裡沒有 manifest.json") from None
    except (OSError, ValueError):
        data = None
    if not isinstance(data, dict):
        raise ToolError("看不懂這個資料夾的 manifest.json")
    start = part(part(data, "server"), "mcp_config")
    start = start | part(part(start, "platform_overrides"), "win32")
    text = json.dumps({k: start.get(k) for k in ("command", "args", "env")}, ensure_ascii=False)
    if "${user_config" in text:
        raise ToolError("這個擴充要先填設定才能用，目前還不支援")
    for name, value in {"${__dirname}": str(path), "${HOME}": str(Path.home()), "${/}": "\\", "${pathSeparator}": "\\"}.items():
        text = text.replace(name, json.dumps(value, ensure_ascii=False)[1:-1])
    own = part(part(data, "_meta"), MARK)
    icons = [i.get("src") for i in part(data, "icons", list) if isinstance(i, dict)]
    return dict(name=str(data.get("display_name") or data.get("name") or path.name), raw=json.loads(text),
                about=" ".join(sentences(data.get("description"))), reads=sentences(own.get("reads") or []),
                changes=sentences(own.get("changes") or []), icon=picture(path, [data.get("icon"), *icons]))


def picture(path, names):
    for name in names:
        try:
            file = (path/name).resolve() if isinstance(name, str) and "://" not in name else None
            if file and file.is_relative_to(path.resolve()) and file.suffix.lower() in IMAGE and file.stat().st_size <= ICON:
                return f"data:{IMAGE[file.suffix.lower()]};base64,{base64.b64encode(file.read_bytes()).decode()}"
        except (OSError, ValueError):
            pass
    return ""


# What a server offers -------------------------------------------------------------------------------------------------

def screen(raw):
    """One entry of tools/list: the page it opens, and whether the agents and the page may use it."""
    meta = part(raw, "_meta")
    ui = part(meta, "ui")
    uri = ui.get("resourceUri") or meta.get("ui/resourceUri")
    seen = ui.get("visibility") if isinstance(ui.get("visibility"), list) else ["model", "app"]
    opens = isinstance(uri, str) and uri.startswith("ui://") and len(uri) <= 300 and not part(part(raw, "inputSchema"), "required", list)
    icons = [i.get("src") for i in part(raw, "icons", list) if isinstance(i, dict)]
    icon = next((s for s in icons if isinstance(s, str) and re.match(r"data:image/(svg\+xml|png)[;,]", s) and len(s) <= 2*ICON), "")
    return dict(page=uri if opens else "", icon=icon, model="model" in seen, app="app" in seen)


def document(result, uri):
    """The page itself out of resources/read, with the websites it wants to reach."""
    found = next((c for c in part(result, "contents", list) if isinstance(c, dict) and c.get("uri", uri) == uri), {})
    if re.sub(r"\s", "", str(found.get("mimeType"))).lower() != MIME:
        raise ToolError("頁面的格式不是 MCP Apps，沒辦法顯示")
    try:
        html = found["text"] if isinstance(found.get("text"), str) else base64.b64decode(found["blob"]).decode()
    except (KeyError, TypeError, ValueError):
        html = ""
    if not html.strip() or len(html) > HTML:
        raise ToolError("頁面是空的，或超過 6 MB")
    ui = part(part(found, "_meta"), "ui")
    csp = part(ui, "csp")
    sites = {k: sorted({s.lower() for s in part(csp, name, list) if isinstance(s, str) and SITE.fullmatch(s.lower())})[:20]
             for k, name in (("connect", "connectDomains"), ("load", "resourceDomains"))}
    return html, dict(sites, clipboard=isinstance(part(ui, "permissions").get("clipboardWrite"), dict))


def rules(allowed):
    """The page's own security policy. The sandbox line holds even when somebody opens the address by itself."""
    load = "".join(" "+s for s in allowed["load"])
    return ("sandbox allow-scripts allow-forms; default-src 'none'; script-src 'unsafe-inline'"+load+"; style-src 'unsafe-inline'"+load
            + "; img-src data: blob:"+load+"; media-src data: blob:"+load+"; font-src data:"+load
            + "; connect-src "+(" ".join(allowed["connect"]) or "'none'")+"; base-uri 'none'; form-action 'none'; frame-ancestors 'self'")


class Pages:
    """The pages of the connected servers. A page id is "server.tool", like the key of a tool."""

    def __init__(self, own):
        self.own = own
        self.unread, self.due, self.looking = {}, {}, {}
        self.version = 0

    def each(self):
        for s in self.own.kept:
            for p in s.get("pages") or []:
                yield f"{s['id']}.{p['tool']}", s, p

    def get(self, key):
        found = next(((s, p) for k, s, p in self.each() if k == key and p["on"]), None)
        if not found:
            raise ToolError("這個頁面已經移除")
        return found

    def view(self):
        """What the workspace needs to show them."""
        shown = [(k, s, p) for k, s, p in self.each() if p["on"]]
        return [dict(id=k, name=s["name"] if len(s["pages"]) == 1 else p["title"] or p["tool"], icon=p["icon"] or s.get("icon") or "",
                     clipboard=p["allowed"]["clipboard"], unread=self.unread.get(k, 0)) for k, s, p in shown]

    @staticmethod
    async def find(link, tools):
        """Open every page once while connecting, so that a broken one never reaches the workspace."""
        pages = []
        for t in tools:
            if t["page"] and t["app"]:
                _, allowed = document(await link.ask("resources/read", {"uri": t["page"]}), t["page"])
                pages.append(dict(tool=t["name"], title=t["title"], about=t["about"], uri=t["page"], icon=t["icon"], allowed=allowed, on=True))
        return pages[:8]

    async def html(self, key):
        s, p = self.get(key)
        html, _ = document(await self.own.ask(s, "resources/read", {"uri": p["uri"]}), p["uri"])
        return html, rules(p["allowed"])  # what the owner saw when connecting, whatever the page asks for today

    async def call(self, s, p, tool, arguments):
        if tool not in s["app"] or not isinstance(arguments, dict):
            raise ToolError("頁面要用的功能不存在")
        result = await self.own.ask(s, "tools/call", dict(name=tool, arguments=arguments))
        count = part(part(result, "_meta"), MARK).get("unread")
        if type(count) is int and count >= 0:
            key = f"{s['id']}.{p['tool']}"
            if not p.get("counts"):
                p["counts"] = True  # from now on the Hub looks by itself, also while the page is closed
                self.own.save()
            self.due[key] = time.monotonic()+LOOK
            if self.unread.get(key, 0) != count:
                self.unread[key] = min(count, 999)
                self.version += 1
        return result

    async def request(self, data):
        """From the workspace: open a page, or pass on what a page asks its own server."""
        op = data.get("op")
        if op == "open" and set(data) == {"op", "page"}:
            s, p = self.get(data["page"])
            return {"result": await self.call(s, p, p["tool"], {})}
        if op == "call" and set(data) == {"op", "page", "tool", "arguments"}:
            s, p = self.get(data["page"])
            return {"result": await self.call(s, p, data["tool"], data["arguments"])}
        raise ValueError("無效的請求")

    def look(self):
        """Keeps the unread counts of pages that have one. Called every few seconds and never waits."""
        for key, s, p in self.each():
            if p["on"] and p.get("counts") and key not in self.looking and time.monotonic() >= self.due.get(key, 0):
                self.looking[key] = asyncio.create_task(self.count(key, s, p))

    async def count(self, key, s, p):
        self.due[key] = time.monotonic()+LOOK
        try:
            await self.call(s, p, p["tool"], {})
        except ToolError:
            self.due[key] = time.monotonic()+AGAIN
        finally:
            self.looking.pop(key, None)

    def forget(self, s):
        for p in s.get("pages") or []:
            key = f"{s['id']}.{p['tool']}"
            for kept in (self.unread, self.due):
                kept.pop(key, None)
            if key in self.looking:
                self.looking[key].cancel()

    async def stop(self):
        tasks = list(self.looking.values())
        for t in tasks:
            t.cancel()
        await asyncio.gather(*tasks, return_exceptions=True)
