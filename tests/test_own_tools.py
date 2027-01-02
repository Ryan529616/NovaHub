"""The owner's own MCP servers: a small one on this computer and a small one behind an address. No external traffic."""
import asyncio
import http.server
import json
import sys
import threading
import time
from pathlib import Path

import pytest

import own_tools
import testweb as httpx
from hub import Hub, uid
from own_tools import Address, OwnTools, Program, ToolError, found, guess, read_spec, seal, shown, spec_of, unseal
from rooms import Rooms
from server import web_app
from settings import Settings
from test_rooms import Engine, finish

SERVER = r'''
import json, os, subprocess, sys, time
mode = sys.argv[1] if len(sys.argv) > 1 else ""
if mode == "broken":
    print("Error: NOTES_KEY is missing", file=sys.stderr); sys.exit(1)
if mode == "family":
    child = subprocess.Popen([sys.executable, "-c", "import time; time.sleep(60)"], stdin=subprocess.DEVNULL)
    open(sys.argv[2], "w").write(str(child.pid))
print("Welcome to the notes server")
def tool(name, **more):
    return dict(name=name, description=name+" description", inputSchema=dict(type="object", properties=dict(
        query=dict(type="string", description="words to look for"), top=dict(type="integer")), required=["query"]), **more)
TOOLS = [tool("search", title="Search notes", annotations=dict(readOnlyHint=True)), tool("read"),
         tool("write", annotations=dict(readOnlyHint=False)), tool("slow", annotations=dict(readOnlyHint=True)), tool("bad name!")]
calls = 0
def say(m): sys.stdout.write(json.dumps(m)+"\n"); sys.stdout.flush()
for line in sys.stdin:
    m = json.loads(line)
    if "id" not in m or "method" not in m: continue
    if m["method"] == "initialize": r = dict(protocolVersion="2025-06-18", capabilities={}, serverInfo=dict(name="notes", version="1"))
    elif m["method"] == "tools/list":
        say(dict(jsonrpc="2.0", id="a", method="ping")); assert json.loads(sys.stdin.readline())["result"] == {}
        say(dict(jsonrpc="2.0", id="b", method="roots/list")); assert json.loads(sys.stdin.readline())["error"]
        r = dict(tools=TOOLS[2:]) if m["params"].get("cursor") else dict(tools=TOOLS[:2], nextCursor="2")
    else:
        calls += 1
        name, args = m["params"]["name"], m["params"]["arguments"]
        if name == "slow": time.sleep(60)
        if args.get("query") == "crash": sys.exit(3)
        if args.get("query") == "refuse": say(dict(jsonrpc="2.0", id=m["id"], error=dict(code=-1, message="no such note"))); continue
        text = json.dumps(dict(tool=name, args=args, calls=calls, key=os.getenv("NOTES_KEY"), leaked=os.getenv("OTHER_SECRET")))
        r = dict(content=[dict(type="text", text="x"*20000 if args.get("query") == "long" else text), dict(type="image", data="", mimeType="image/png")],
                 isError=args.get("query") == "wrong")
    say(dict(jsonrpc="2.0", method="notifications/progress", params={}))
    say(dict(jsonrpc="2.0", id=m["id"], result=r))
'''


@pytest.fixture
def notes(tmp_path):
    path = tmp_path/"notes server.py"
    path.write_text(SERVER, encoding="utf-8")
    return lambda *args, **env: json.dumps({"mcpServers": {"筆記 Notes": dict(command=sys.executable, args=[str(path), *args], env=env)}})


@pytest.fixture
def web():
    """Answers as JSON or as an event stream, and can forget its session."""
    seen = dict(kind="json", sessions=[], headers=[], status=0)

    class Handler(http.server.BaseHTTPRequestHandler):
        def log_message(self, *_): pass

        def do_POST(self):
            m = json.loads(self.rfile.read(int(self.headers["Content-Length"])))
            seen["headers"].append(dict(self.headers))
            if seen["status"]:
                self.send_response(seen["status"]); self.send_header("Location", "https://example.org/"); self.end_headers(); return
            sid = self.headers.get("Mcp-Session-Id")
            if m["method"] != "initialize" and sid not in seen["sessions"]:
                self.send_response(404); self.end_headers(); return
            if "id" not in m:
                self.send_response(202); self.end_headers(); return
            if m["method"] == "initialize":
                sid = uid(); seen["sessions"].append(sid)
            r = dict(tools=[dict(name="find", description="d", inputSchema={}, annotations=dict(readOnlyHint=True))]) if m["method"] == "tools/list" \
                else dict(content=[dict(type="text", text=json.dumps(m["params"]))]) if m["method"] == "tools/call" else {}
            reply = json.dumps(dict(jsonrpc="2.0", id=m["id"], result=r))
            stream = seen["kind"] == "stream"
            body = (": hi\n\nevent: message\ndata: "+json.dumps(dict(jsonrpc="2.0", method="notifications/x"))+"\n\ndata: "+reply+"\n\n" if stream else reply).encode()
            self.send_response(200); self.send_header("Content-Type", "text/event-stream" if stream else "application/json")
            self.send_header("Mcp-Session-Id", sid); self.send_header("Content-Length", str(len(body))); self.end_headers(); self.wfile.write(body)

    server = http.server.ThreadingHTTPServer(("127.0.0.1", 0), Handler)
    threading.Thread(target=server.serve_forever, daemon=True).start()
    seen["url"] = f"http://127.0.0.1:{server.server_port}/mcp"
    yield seen
    server.shutdown(); server.server_close()


def test_what_people_paste():
    one = lambda text: read_spec(text)[0]
    assert one("https://mcp.example.com/mcp") == dict(name="example.com", spec=dict(url="https://mcp.example.com/mcp", headers={}))
    x = one(r'npx -y @notes/mcp-server@latest "C:\My Notes"')
    assert x["spec"] == dict(command="npx", args=["-y", "@notes/mcp-server@latest", r"C:\My Notes"], env={}) and x["name"] == "mcp-server"
    assert one('"notes": {"command": "uvx", "args": ["notes-mcp"]},')["name"] == "notes"
    assert one('{"command": "C:\\\\tools\\\\find.exe"}')["name"] == "find"
    assert [x["name"] for x in read_spec('{"servers": {"a": {"url": "https://a.org/x"}, "b": {"command": "b"}}}')] == ["a", "b"]
    assert guess(spec_of(dict(command="node", args=["--no-warnings", "D:/x/server.mjs"]))) == "server"
    for wrong in ("", "http://example.org/mcp", "https://me:pw@example.org", "{broken", '{"a": 1}', "node\nrm", 'node "x', '{"url": "https://a.org", "type": "sse"}',
                  '{"command": "x", "args": "y"}', '{"command": "x", "env": {"A B": "1"}}', None, 5):
        with pytest.raises(ToolError):
            read_spec(wrong)


def test_the_owner_sees_everything_that_runs(monkeypatch):
    monkeypatch.setenv("NOTES_HOME", r"C:\My Notes")
    spec = spec_of(dict(command="node", args=["${NOTES_HOME}", "${PORT_X:-80}"], env=dict(API_KEY="very-secret")))
    assert shown(spec) == dict(run=r'node "C:\My Notes" 80', keys=["API_KEY"])
    with pytest.raises(ToolError, match="NOT_SET_ANYWHERE"):
        shown(spec_of(dict(command="node", args=["${NOT_SET_ANYWHERE}"])))


def test_descriptions_stay_short():
    t = found(dict(name="a", description="word "*2000, inputSchema=dict(properties={f"p{i}": dict(type="string", enum=list(range(50)), description="d "*500)
                                                                                for i in range(40)}, required=["p39"])))
    assert len(json.dumps(t)) < 9000 and len(t["form"]) == 12 and "必填" in t["form"]["p39"] and not t["reads"] and not t["writes"]
    assert found(dict(name="no spaces please")) is None and found("x") is None


def test_a_program_on_this_computer(tmp_path, notes, monkeypatch):
    monkeypatch.setenv("OTHER_SECRET", "must stay here")
    monkeypatch.setattr(own_tools, "CALL", 3)

    async def run():
        own = OwnTools(Settings(tmp_path))
        assert own.preview(notes(NOTES_KEY="k-123"))[0]["keys"] == ["NOTES_KEY"] and not own.links
        assert await own.add(notes(NOTES_KEY="k-123"), ["筆記 Notes"]) == [dict(name="筆記 Notes", problem=None)]
        assert own.keys() == ("notes.search", "notes.read", "notes.slow") and own.asking() == ("notes.read",)
        assert own.titles()["notes.search"] == "筆記 Notes · Search notes"
        first = await own.use("notes.search", dict(query="a", top=2))
        assert json.loads(first["result"]) == dict(tool="search", args=dict(query="a", top=2), calls=1, key="k-123", leaked=None) and "圖片" in first["notice"]
        assert json.loads((await own.use("notes.read", dict(query="b")))["result"])["calls"] == 2, "the program stays open between questions"
        assert "no such note" in (await own.use("notes.search", dict(query="refuse")))["error"]
        assert json.loads((await own.use("notes.search", dict(query="c")))["result"])["calls"] == 4
        long = await own.use("notes.search", dict(query="long"))
        assert len(long["result"]) == own_tools.RESULT and "太長" in long["notice"]
        assert "error" in await own.use("notes.search", dict(query="wrong"))
        assert "error" in await own.use("notes.search", dict(query="crash")) and own.view()[0]["problem"]
        assert json.loads((await own.use("notes.search", dict(query="d")))["result"])["calls"] == 1 and not own.view()[0]["problem"]
        started = time.monotonic()
        assert "太久" in (await own.use("notes.slow", dict(query="x")))["error"] and time.monotonic()-started < 15
        assert json.loads((await own.use("notes.search", dict(query="e")))["result"])["calls"] == 1
        with pytest.raises(ToolError):
            await own.use("notes.write", {})
        link = own.links["notes"]
        monkeypatch.setattr(own_tools, "IDLE", -1)
        await own.rest()
        assert link.p is None
        await own.stop()
        kept = (tmp_path/"settings.json").read_text(encoding="utf-8")
        assert "k-123" not in kept and "k-123" not in json.dumps(own.view())
        again = OwnTools(Settings(tmp_path))
        assert again.keys() == own.keys() and json.loads((await again.use("notes.search", dict(query="f")))["result"])["key"] == "k-123"
        assert await again.remove("notes") == ["notes.search", "notes.read", "notes.write", "notes.slow"] and not again.keys()
        assert not OwnTools(Settings(tmp_path)).kept
    asyncio.run(run())


def test_what_goes_wrong_is_said(tmp_path, notes):
    async def run():
        own = OwnTools(Settings(tmp_path))
        assert "NOTES_KEY is missing" in (await own.add(notes("broken"), ["a"]))[0]["problem"]
        assert "找不到" in (await own.add("no-such-program-here --x", ["b"]))[0]["problem"]
        assert not own.kept and not own.links
        for names in ([], ["a", "b"], [""], [5], "x"):
            with pytest.raises(ToolError):
                await own.add(notes(), names)
        await own.add(notes(), ["a"])
        with pytest.raises(ToolError, match="重複"):
            await own.add(notes(), ["A"])
        await own.stop()
    asyncio.run(run())


def alive(pid):
    import subprocess
    return str(pid) in subprocess.run(["tasklist", "/FI", f"PID eq {pid}", "/NH"], capture_output=True, text=True).stdout


def test_nothing_is_left_running(tmp_path, notes):
    """A launcher keeps the real program as a child. Both have to go."""
    async def run():
        own = OwnTools(Settings(tmp_path))
        launcher = tmp_path/"start notes.cmd"
        launcher.write_text(f'@echo off\r\n"{sys.executable}" %*\r\n', encoding="ascii")
        spec = json.loads(notes("family", str(tmp_path/"child.txt")))["mcpServers"]["筆記 Notes"]
        assert not (await own.add(json.dumps(dict(command=str(launcher), args=spec["args"])), ["n"]))[0]["problem"]
        child = int((tmp_path/"child.txt").read_text())
        assert alive(child)
        # The child holds nothing of ours, so only a server that will not end by itself is ended with its family.
        link = own.links["n"]
        await asyncio.to_thread(own_tools.subprocess.run, ["taskkill", "/PID", str(link.p.pid), "/T", "/F"], capture_output=True)
        await link.p.wait()
        assert not alive(child)
        await own.stop()
    asyncio.run(run())


@pytest.mark.parametrize("kind", ["json", "stream"])
def test_a_web_address(tmp_path, web, kind):
    web["kind"] = kind

    async def run():
        own = OwnTools(Settings(tmp_path))
        assert not (await own.add(json.dumps(dict(url=web["url"], headers=dict(Authorization="Bearer abc"))), ["Docs"]))[0]["problem"]
        assert own.keys() == ("docs.find",) and not own.catalog()["docs.find"]["external"]
        assert json.loads((await own.use("docs.find", {"q": "x"}))["result"]) == dict(name="find", arguments={"q": "x"})
        assert web["headers"][-1]["Authorization"] == "Bearer abc" and len(web["sessions"]) == 1
        web["sessions"].clear()
        assert "result" in await own.use("docs.find", {"q": "y"}) and len(web["sessions"]) == 1
        for status, words in ((401, "金鑰"), (302, "轉到"), (500, "500")):
            web["status"] = status
            assert words in (await own.use("docs.find", {}))["error"]
    asyncio.run(run())
    assert OwnTools.remote(dict(url="https://a.org/")) and not OwnTools.remote(dict(command="x"))


def test_switches(tmp_path, notes, monkeypatch):
    async def run():
        own = OwnTools(Settings(tmp_path))
        await own.add(notes(), ["n"])
        own.switch("n", "write", "on", True)
        assert "n.write" in own.asking()
        own.switch("n", "read", "asks", False)
        await own.again("n")
        assert own.asking() == ("n.write",) and "n.write" in own.keys()
        own.switch("n", "read", "note", "  讀一則\n筆記 ")
        assert "讀一則 筆記" in own.text(own.keys()) and "read description" not in own.text(own.keys())
        await own.again("n")
        assert own.catalog()["n.read"]["description"] == "讀一則 筆記"
        own.switch("n", "read", "note", "")
        assert "read description" in own.text(own.keys())
        for wrong in (("n", "nope", "on", True), ("n", "read", "name", True), ("n", "read", "on", 1), ("x", "read", "on", True), ("n", "read", "note", True)):
            with pytest.raises(ToolError):
                own.switch(*wrong)
        own.switch("n", "slow", "on", False)
        monkeypatch.setattr(own_tools, "OFFERED", 3)
        with pytest.raises(ToolError, match="太多"):
            own.switch("n", "slow", "on", True)
        assert "n.slow" not in own.keys()
        await own.stop()
    asyncio.run(run())


class Asks(Engine):
    """Uses the tool named in the question, then answers with what came back."""
    told = []

    def __init__(self, instruction):
        super().__init__(instruction)
        Asks.told.append(instruction)

    async def ask(self, q, images=()):
        if "Hub 已處理本題" in q and not getattr(self, "stubborn", False):
            return dict(body="got "+q.split("\n", 1)[1])
        self.stubborn = getattr(self, "stubborn", False) or q.startswith("notes.forever")
        tool, word = ("notes.forever", "x") if self.stubborn else q.split()[:2]
        return dict(body=json.dumps(dict(hub_tool=tool, arguments=dict(query=word))))


def test_rooms_decide_who_may_use_them(tmp_path, notes):
    async def run():
        h = Hub(tmp_path)
        r = Rooms(h, Asks, Asks, Asks)
        r.public_origin = "https://demo.example.org"
        await h.own.add(notes(), ["Notes"])
        h.own.switch("notes", "write", "on", True)
        room = await r.edit(dict(name="A", policy={"codex": [], "dot": []}, capacity=2))
        rid = room["id"]
        guest = r.auth((await r.join(room["links"][0]["link"].split("#")[1], "訪客"))["ticket"])
        packet = lambda action, **kw: dict(action=action, room=rid, rev=r.config(rid)["rev"], **kw)

        async def post(text, who=None, **kw):
            mid = uid()
            p = packet("send", id=mid, body="@codex "+text, **kw)
            if who:
                p.pop("room")
            seen = await r.action(p, who)
            return seen["messages"][-1]["id"] if who else mid  # a guest's own number is never used

        async def waiting(mid):
            async with asyncio.timeout(5):
                while not r.center.for_owner(mid):
                    await asyncio.sleep(.01)
            return r.center.for_owner(mid)[0]

        async def decide(item, how="review"):
            await r.action(packet("toolDecision", agent="codex", id=item["mid"], ticket=item["ticket"], decision=how))
            await finish(r)
        last = lambda: h.db.execute("SELECT author,body FROM messages ORDER BY seq DESC").fetchone()

        # Off by default: the owner is asked, and sees which server gets which words.
        item = await waiting(await post("notes.search hello"))
        assert item["own"] == "Notes" and not item["writes"] and not item["external"] and item["arguments"] == dict(query="hello")
        assert "notes.search" in Asks.told[-1] and "words to look for" in Asks.told[-1]
        state = h.state(rid); r.decorate(state, rid)
        assert state["tools"]["notes.search"] == "Notes · Search notes" and state["capabilities"]["notes.write"]["asks"]
        assert "notes.search" in state["catalog"]["codex"]["allowed"] and not state["catalog"]["dot"]["allowed"]
        await decide(item)
        assert last()["author"] == "codex" and '"tool\\": \\"search' in last()["body"]
        # Allowed in this room, so it answers by itself.
        await r.action(packet("capability", agent="codex", cap="notes.search", setting="auto"))
        await post("notes.search again"); await finish(r)
        assert "again" in last()["body"] and not r.center.pending
        # One that changes things asks every time, and no room can turn that off.
        with pytest.raises(ValueError):
            await r.action(packet("capability", agent="codex", cap="notes.write", setting="auto"))
        with pytest.raises(ValueError):
            await r.action(packet("capability", agent="dot", cap="notes.search", setting="ask"))
        item = await waiting(await post("notes.write now", requests={"codex": {"notes.write": True}}))
        assert item["writes"]
        await decide(item, "deny")
        # A guest never reaches the owner's own sources without the owner, and never learns their names.
        with pytest.raises(ValueError):
            await post("notes.search mine", guest, requests={"codex": {"notes.search": True}})
        item = await waiting(await post("notes.search mine", guest))
        view = r.guest_view(guest)
        assert view["messages"][-1]["toolPending"] == [dict(agent="Codex", name="房主的工具")] and "notes" not in json.dumps([view["agents"], view["tools"]])
        await decide(item, "deny")
        # An agent that forgets the server is understood, and one that asks for a missing tool can still answer.
        await post("search short"); await finish(r)
        assert "short" in last()["body"]
        await post("notes.gone x"); await finish(r)
        assert last()["author"] == "codex" and "沒有這個工具" in last()["body"]
        # One that never stops asking for it is ended.
        await post("notes.forever x"); await finish(r)
        assert last()["author"] == "system"
        # One decision for the whole server. The tool that asks every time stays that way.
        await r.action(packet("capability", agent="codex", caps=["notes.search", "notes.slow", "notes.write"], setting="auto"))
        assert r.config(rid)["policy"]["codex"] == ["notes.search", "notes.slow"]
        for caps in ([], "notes.search", ["notes.search", "nope"], [5]):
            with pytest.raises(ValueError):
                await r.action(packet("capability", agent="codex", caps=caps, setting="ask"))
        await r.action(packet("capability", agent="codex", caps=["notes.slow"], setting="ask"))
        # Blocked, switched off and removed.
        await r.action(packet("capability", agent="codex", cap="notes.search", setting="deny"))
        await post("notes.search blocked"); await finish(r)
        assert "沒有這個工具" in last()["body"] and "notes.search" not in Asks.told[-1] and "notes.search" not in last()["body"].partition("可用的是")[2]
        await r.action(packet("capability", agent="codex", cap="notes.search", setting="auto"))
        h.own.switch("notes", "search", "on", False)
        assert r.config(rid)["policy"]["codex"] == []
        h.own.switch("notes", "search", "on", True)
        assert r.config(rid)["policy"]["codex"] == ["notes.search"]
        await r.action(packet("capability", agent="codex", cap="notes.read", setting="deny"))
        await r.forget_tools(await h.own.remove("notes"))
        assert r.config(rid)["policy"]["codex"] == [] and not r.center.blocks(rid)
        # A saved template may still name a tool that is gone.
        old = await r.edit(dict(name="B", policy={"codex": ["calc", "notes.search"]}, initialBlocks={"codex": ["notes.read"]}))
        assert r.config(old["id"])["policy"]["codex"] == ["calc"] and not r.center.blocks(old["id"])
        await r.close(); await h.own.stop(); h.close()
    asyncio.run(run())


def test_words_for_a_web_address_come_from_the_question(tmp_path, monkeypatch):
    """An agent may put anything into its request. What is not in the question waits for the owner."""
    async def run():
        h = Hub(tmp_path)
        r = Rooms(h, Asks, Asks, Asks)
        t = dict(name="find", title="", about="", form={}, reads=True, writes=False, on=True, asks=False)
        h.own.kept.append(dict(id="docs", name="Docs", url="https://docs.example.org/mcp", tools=[t]))
        sent = []

        async def use(key, args):
            sent.append(args)
            return dict(result="ok")
        monkeypatch.setattr(h.own, "use", use)
        rid = (await r.edit(dict(name="A", policy={"codex": ["docs.find"]})))["id"]

        async def post(text):
            mid = uid()
            await r.action(dict(action="send", room=rid, rev=r.config(rid)["rev"], id=mid, body="@codex "+text))
            return mid
        await post("docs.find streaming"); await finish(r)
        assert sent == [dict(query="streaming")]
        monkeypatch.setattr(Asks, "ask", lambda self, q, images=(): asyncio.sleep(0, dict(body="done" if "Hub 已處理本題" in q else json.dumps(
            dict(hub_tool="docs.find", arguments=dict(query="something else"))))))
        mid = await post("docs.find streaming")
        async with asyncio.timeout(5):
            while not r.center.for_owner(mid):
                await asyncio.sleep(.01)
        item = r.center.for_owner(mid)[0]
        assert item["external"] and item["verifyInput"] and len(sent) == 1
        await r.close(); h.close()
    asyncio.run(run())


def test_the_page(tmp_path, notes):
    async def run():
        h = Hub(tmp_path)
        r = Rooms(h, Asks, Asks, Asks)
        async with httpx.AsyncClient(transport=httpx.ASGITransport(app=web_app(h, classroom=r)), base_url="http://127.0.0.1:8780",
                                     headers={"x-agent-hub": "1"}) as me:
            async def call(op, code=200, **data):
                res = await me.post("/hub/setup", json=dict(op="tools-"+op, **data))
                assert res.status_code == code, res.text
                return res.json()
            assert await call("list") == {"servers": []}
            text = notes(NOTES_KEY="k-9")
            seen = (await call("read", text=text))["found"]
            assert seen[0]["name"] == "筆記 Notes" and sys.executable in seen[0]["run"].replace('"', "") and not h.own.links
            made = await call("add", text=text, names=["Notes"])
            assert made["added"] == [dict(name="Notes", problem=None)] and "k-9" not in json.dumps(made)
            assert (await call("switch", server="notes", tool="read", key="asks", value=False))["servers"][0]["tools"][1]["asks"] is False
            await call("again", server="notes")
            for wrong in (dict(op="tools-nope"), dict(op="tools-add", text=text), dict(op="tools-list", x=1), dict(op=5)):
                assert (await me.post("/hub/setup", json=wrong)).status_code == 400
            assert "tools" not in (await me.post("/hub/setup", json=dict(op="view"))).json()["settings"]
            assert await call("remove", server="notes") == {"servers": []}
        await h.own.stop(); h.close()
    asyncio.run(run())


def test_keys_are_sealed_for_this_account():
    assert unseal(seal(dict(A="値"))) == dict(A="値") and "my-secret-key" not in seal(dict(A="my-secret-key"))
    with pytest.raises(ToolError):
        unseal("AAAA")
