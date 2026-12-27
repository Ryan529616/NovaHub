"""Pages of the owner's own: a folder with a manifest, a small MCP Apps server, and what its page may do."""
import asyncio
import functools
import json
import sys
from pathlib import Path

import pytest

import own_pages
import testweb as httpx
from hub import Hub
from own_pages import MARK, MIME, ToolError, document, folder, manifest, rules, screen
from own_tools import OwnTools
from rooms import Rooms
from server import web_app
from settings import Settings

SERVER = r'''
import json, os, sys
MARK = "io.github.ryan529616.agent-hub"
unread, log = 3, open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "calls.log"), "a", encoding="utf-8")
def tool(name, page=None, visibility=None, required=(), **more):
    ui = {k: v for k, v in dict(resourceUri=page, visibility=visibility).items() if v}
    return dict(name=name, description=name+" things", inputSchema=dict(type="object", properties={}, required=list(required)), _meta=dict(ui=ui), **more)
TOOLS = [tool("board", "ui://board/main.html", ["app"], title="看板"), tool("save", visibility=["app"]), tool("ask", visibility=["model"]),
         tool("chart", "ui://board/chart.html", required=["points"])]
if "bare" in sys.argv: TOOLS = [tool("save", visibility=["app"])]
HTML = "<!doctype html><title>board</title><p>"+os.getenv("GREETING", "hello")
def say(m): sys.stdout.write(json.dumps(m)+"\n"); sys.stdout.flush()
for line in sys.stdin:
    m = json.loads(line)
    if "id" not in m: continue
    p = m.get("params") or {}
    if m["method"] == "initialize":
        assert p["capabilities"]["extensions"]["io.modelcontextprotocol/ui"]["mimeTypes"] == ["text/html;profile=mcp-app"]
        r = dict(protocolVersion="2025-06-18", capabilities={}, serverInfo=dict(name="board", version="1"))
    elif m["method"] == "tools/list": r = dict(tools=TOOLS)
    elif m["method"] == "resources/read":
        kind = "text/plain" if "plain" in sys.argv else "text/html; profile=mcp-app"
        csp = dict(connectDomains=["https://api.example.com", "http://127.0.0.1:8780", "https://x; script-src *"], resourceDomains=["https://*.example.org"], frameDomains=["https://example.net"])
        r = dict(contents=[dict(uri=p["uri"], mimeType=kind, text=HTML, _meta=dict(ui=dict(csp=csp, permissions=dict(clipboardWrite={}, camera={}))))])
    else:
        log.write(p["name"]+"\n"); log.flush()
        if p["name"] == "save": unread = p["arguments"].get("unread", unread)
        r = dict(content=[], structuredContent=dict(args=p["arguments"]), _meta={MARK: dict(unread=unread)})
    say(dict(jsonrpc="2.0", id=m["id"], result=r))
'''


def waits(test):
    return functools.wraps(test)(lambda *args, **more: asyncio.run(test(*args, **more)))


class Folder(Path):
    """An add-on folder. The name has spaces and a quote mark, like real folders do."""

    def write(self, *args, **more):
        data = dict(manifest_version="0.3", name="board", display_name="看板", version="1.0.0", description="測試用的看板", icon="icon.svg",
                    server=dict(type="python", mcp_config=dict(command="nothing", args=["${__dirname}${/}server.py", *args], env=dict(GREETING="嗨"),
                                platform_overrides=dict(win32=dict(command=sys.executable)))),
                    _meta={MARK: dict(reads=["D:\\Notes 的筆記"], changes=["不改動檔案"])}) | more
        (self/"manifest.json").write_text(json.dumps(data, ensure_ascii=False), encoding="utf-8")


@pytest.fixture
def board(tmp_path):
    path = Folder(tmp_path/"my board's page")
    path.mkdir()
    (path/"server.py").write_text(SERVER, encoding="utf-8")
    (path/"icon.svg").write_text("<svg/>", encoding="utf-8")
    path.write()
    return path


def test_a_folder_says_what_it_will_run(board, tmp_path):
    own = OwnTools(Settings(tmp_path))
    for text in (str(board), f'"{board}"', str(board/"manifest.json")):
        seen, = own.preview(text)
        assert seen["name"] == "看板" and seen["about"] == "測試用的看板" and seen["reads"] == ["D:\\Notes 的筆記"] and seen["keys"] == ["GREETING"]
        assert sys.executable in seen["run"] and str(board/"server.py") in seen["run"]
    assert not (board/"calls.log").exists() and own.view() == []  # nothing ran
    assert manifest(board)["icon"].startswith("data:image/svg+xml;base64,")
    for name in ("..\\outside.svg", "https://example.com/i.png", "server.py"):
        (tmp_path/"outside.svg").write_text("<svg/>")
        board.write(icon=name)
        assert manifest(board)["icon"] == ""
    assert folder("https://example.com") is None and folder(sys.executable) is None and folder("npx -y thing") is None
    board.write(server=dict(mcp_config=dict(command="x", args=["${user_config.key}"])))
    with pytest.raises(ToolError, match="要先填設定"):
        manifest(board)
    with pytest.raises(ToolError, match="沒有 manifest"):
        own.preview(str(tmp_path))
    (board/"manifest.json").write_text("[]")
    with pytest.raises(ToolError, match="看不懂"):
        own.preview(str(board))


@waits
async def test_only_what_was_shown_is_started(board, tmp_path):
    own = OwnTools(Settings(tmp_path))
    with pytest.raises(ToolError, match="重新讀取"):
        await own.add(str(board), ["看板"])
    own.preview(str(board))
    board.write("bare")  # changed after the owner looked
    assert await own.add(str(board), ["看板"]) == [dict(name="看板", problem=None)]
    s, = own.view()
    assert "bare" not in s["run"]
    await own.stop()


@waits
async def test_a_page_and_the_tools_of_the_agents_stay_apart(board, tmp_path):
    settings = Settings(tmp_path)
    own = OwnTools(settings)
    own.preview(str(board))
    await own.add(str(board), ["看板"])
    s, = own.view()
    assert [t["name"] for t in s["tools"]] == ["ask", "chart"]  # a tool that needs arguments is no page
    assert s["pages"] == [dict(tool="board", title="看板", about="board things", on=True, sites=["https://*.example.org", "https://api.example.com"])]
    page, = own.pages.view()
    key = page["id"]
    assert page["name"] == "看板" and page["icon"] and page["clipboard"] and page["unread"] == 0
    assert not any("save" in k or "board.board" in k for k in own.keys())
    assert (await own.pages.request(dict(op="open", page=key)))["result"]["structuredContent"] == {"args": {}}
    assert own.pages.view()[0]["unread"] == 3
    done = await own.pages.request(dict(op="call", page=key, tool="save", arguments=dict(unread=1, text="第一行\n第二行")))
    assert done["result"]["structuredContent"]["args"]["text"] == "第一行\n第二行" and own.pages.view()[0]["unread"] == 1
    for tool in ("ask", "nothing"):
        with pytest.raises(ToolError, match="不存在"):
            await own.pages.request(dict(op="call", page=key, tool=tool, arguments={}))
    for bad in (dict(op="open"), dict(op="call", page=key, tool="save"), dict(op="other", page=key)):
        with pytest.raises(ValueError):
            await own.pages.request(bad)

    # Known again after a restart, and put away or taken out by the owner.
    await own.stop()
    again = OwnTools(Settings(tmp_path))
    assert again.pages.view()[0]["id"] == key
    again.show(s["id"], "board", False)
    assert again.pages.view() == []
    with pytest.raises(ToolError, match="已經移除"):
        await again.pages.request(dict(op="open", page=key))
    await again.again(s["id"])
    assert again.view()[0]["pages"][0]["on"] is False and settings.path.exists()
    await again.remove(s["id"])
    assert again.view() == [] and "看板" not in settings.path.read_text(encoding="utf-8")


@waits
async def test_unread_counts_are_looked_up_without_the_page(board, tmp_path, monkeypatch):
    own = OwnTools(Settings(tmp_path))
    own.preview(str(board))
    await own.add(str(board), ["看板"])
    calls = lambda: (board/"calls.log").read_text().split().count("board") if (board/"calls.log").exists() else 0
    own.pages.look()
    assert not own.pages.looking and calls() == 0  # a page that never gave a count is left alone
    key = own.pages.view()[0]["id"]
    await own.pages.request(dict(op="open", page=key))
    own.pages.look()
    assert not own.pages.looking and calls() == 1  # just seen
    monkeypatch.setattr(own_pages, "LOOK", 0)
    own.pages.due.clear()
    before = own.pages.version
    own.pages.unread.clear()
    own.pages.look()
    own.pages.look()
    await asyncio.gather(*own.pages.looking.values())
    assert calls() == 2 and own.pages.view()[0]["unread"] == 3 and own.pages.version == before+1
    own.kept[0]["command"] = "no-such-program-here"
    await own.link(own.kept[0]).end()
    own.links.clear()
    own.pages.due.clear()
    own.pages.look()
    await asyncio.gather(*own.pages.looking.values())
    assert "找不到" in own.view()[0]["problem"] and own.pages.due[key] > own_pages.time.monotonic()+own_pages.AGAIN-9
    await own.stop()


@waits
async def test_servers_without_a_usable_page_say_so(board, tmp_path):
    for mode, why in (("plain", "格式不是 MCP Apps"), ("bare", "沒有提供工具或頁面")):
        own = OwnTools(Settings(tmp_path/mode))
        board.write(mode)
        own.preview(str(board))
        assert why in (await own.add(str(board), ["看板"]))[0]["problem"]
        assert own.view() == [] and own.links == {}


def test_what_counts_as_a_page():
    assert screen({}) == dict(page="", icon="", model=True, app=True)
    assert screen(dict(_meta={"ui/resourceUri": "ui://a/b"}))["page"] == "ui://a/b"
    assert screen(dict(_meta=dict(ui=dict(resourceUri="https://example.com"))))["page"] == ""
    assert screen(dict(_meta="x", icons=[3, dict(src="https://e.com/a.png"), dict(src="data:image/png;base64,AA")]))["icon"].endswith("AA")
    with pytest.raises(ToolError, match="空的"):
        document(dict(contents=[dict(uri="ui://a", mimeType=MIME, blob="!!")]), "ui://a")
    line = rules(dict(connect=[], load=["https://*.example.org"]))
    assert "connect-src 'none'" in line and "allow-same-origin" not in line and line.startswith("sandbox ")


@waits
async def test_the_web_side(board, tmp_path):
    h = Hub(tmp_path)
    r = Rooms(h)
    app = web_app(h, 8780, r)
    try:
        async with httpx.AsyncClient(transport=httpx.ASGITransport(app=app), base_url="http://127.0.0.1:8780", headers={"X-Agent-Hub": "1"}) as c:
            seen = (await c.post("/hub/setup", json=dict(op="tools-read", text=str(board)))).json()["found"]
            assert seen[0]["changes"] == ["不改動檔案"]
            added = (await c.post("/hub/setup", json=dict(op="tools-add", text=str(board), names=["看板"]))).json()
            assert added["added"][0]["problem"] is None
            page, = (await c.get("/hub/state?room=lounge")).json()["pages"]
            assert (await c.post("/hub/pages", json=dict(op="open", page=page["id"]))).status_code == 200
            got = await c.get("/page/"+page["id"])
            policy = got.headers["content-security-policy"]
            assert "嗨" in got.text and policy.startswith("sandbox allow-scripts allow-forms;") and "frame-ancestors 'self'" in policy
            assert "connect-src https://api.example.com;" in policy and "127.0.0.1" not in policy and "script-src *" not in policy
            assert "sandbox" not in (await c.get("/hub/state?room=lounge")).headers["content-security-policy"]
            # Another website, and the page itself, are turned away.
            assert (await c.get("/page/"+page["id"], headers={"sec-fetch-site": "cross-site"})).status_code == 403
            assert (await c.post("/hub/pages", json=dict(op="open", page=page["id"]), headers={"origin": "null"})).status_code == 403
            assert (await c.get("/page/nothing.here")).status_code == 400
            assert (await c.post("/hub/setup", json=dict(op="tools-page", server=added["servers"][0]["id"], page="board", on=False))).status_code == 200
            assert (await c.get("/hub/state?room=lounge")).json()["pages"] == []
    finally:
        await h.own.stop()
        await r.close()
        h.close()
