"""First-run settings and the two switches that need the owner's agreement. No real program is started."""
import asyncio
import base64
import json
import sys

import pytest
import testweb as httpx

import dot_background
import faces
import setup as setups
from community.desktop import CommunityOwner
from faces import Faces
from hub import Hub, uid
from server import web_app
from settings import Settings


def test_settings_survive_and_refuse_nonsense(tmp_path):
    s = Settings(tmp_path)
    assert s.view() == dict(name="", ready=False, agreed=dict(direct=False, social=False)) and s.name == "我"
    s.change(dict(name=" 小明 ", ready=True, agree="social"))
    again = Settings(tmp_path)
    assert again.view() == dict(name="小明", ready=True, agreed=dict(direct=False, social=True))
    assert again.mentioned("嗨 @小明") and not again.mentioned("小明")
    for wrong in ({}, {"name": "a@b"}, {"name": "x"*25}, {"agree": "other"}, {"ready": False}, {"guestOrigin": "x"}):
        with pytest.raises(ValueError):
            again.change(wrong)
    again.change({"withdraw": "social"})
    assert not Settings(tmp_path).agreed("social")
    (tmp_path/"settings.json").write_text("{broken", encoding="utf-8")
    assert not Settings(tmp_path).view()["ready"]


def test_private_chats_wait_for_agreement(tmp_path, monkeypatch):
    monkeypatch.setattr(dot_background, "EXE", tmp_path/"DotBackground.exe")

    async def run():
        h = Hub(tmp_path)
        async with httpx.AsyncClient(transport=httpx.ASGITransport(app=web_app(h)), base_url="http://127.0.0.1:8780",
                                     headers={"x-agent-hub": "1"}) as me:
            async def call(path, code=200, **data):
                r = await me.post("/hub/"+path, json=data)
                assert r.status_code == code, r.text
                return r.json()
            assert "同意" in (await call("setup", 400, op="connect", agent="duet"))["error"]
            await call("native", 400, agent="duet", enabled=True)
            await call("dot-native", 400, background=True)
            await call("setup", 400, op="connect", agent="claude")
            await call("setup", 400, op="login", agent="dot")
            assert not any(c.enabled for c in h.companions.values()) and not h.direct.enabled
        h.close()
    asyncio.run(run())


@pytest.mark.parametrize("code", [0, 1])
def test_closing_the_sign_in_window_connects(tmp_path, monkeypatch, code):
    """The window program is replaced by a Python that ends at once."""
    monkeypatch.setattr(dot_background, "EXE", tmp_path/"DotBackground.exe")
    for a in ("Dot", "Duet", "Muse"):
        (tmp_path/(a+"Background.exe")).write_bytes(b"")
    started = []
    real = asyncio.create_subprocess_exec

    async def spawn(exe, *args, **kw):
        started.append((exe, args))
        return await real(sys.executable, "-c", f"raise SystemExit({code})", **kw)
    monkeypatch.setattr(asyncio, "create_subprocess_exec", spawn)

    async def run():
        h = Hub(tmp_path)
        s = setups.Setup(h)
        for c in h.companions.values():
            c.exe = tmp_path/"DuetBackground.exe"
        await s.action(dict(op="settings", agree="direct"))
        for agent in ("dot", "duet"):
            await s.action(dict(op="connect", agent=agent))
            with pytest.raises(ValueError, match="已經開著"):
                await s.action(dict(op="connect", agent=agent))
            await s.windows[agent]
            assert s.driver(agent).enabled == (code == 0)
        assert [a for _, a in started] == [(), ()] and h.direct.enabled == (code == 0)
        await asyncio.sleep(0)
        assert not s.windows
        await s.action(dict(op="settings", withdraw="direct"))
        assert not h.direct.enabled and not any(c.enabled for c in h.companions.values())
        assert not json.loads((tmp_path/"settings.json").read_text(encoding="utf-8"))["agreed"]
        h.close()
    asyncio.run(run())


def test_unfinished_message_keeps_the_switch(tmp_path):
    from test_channel_modes import ready
    h = ready(tmp_path)
    s = setups.Setup(h)

    async def run():
        await s.action(dict(op="settings", agree="direct"))
        h.post(dict(id=uid(), room="dot", body="還沒送出"))
        with pytest.raises(ValueError):
            await s.action(dict(op="settings", withdraw="direct"))
        assert h.settings.agreed("direct")
    asyncio.run(run())
    h.close()


def test_reconnecting_keeps_the_conversation(tmp_path, monkeypatch):
    """After 中斷連接 the page offers the last sign-in again. No window opens and the pairing stays."""
    monkeypatch.setattr(dot_background, "EXE", tmp_path/"DotBackground.exe")
    for a in ("Dot", "Duet"):
        (tmp_path/(a+"Background.exe")).write_bytes(b"")

    async def run():
        h = Hub(tmp_path)
        h.companions["duet"].exe = tmp_path/"DuetBackground.exe"
        async with httpx.AsyncClient(transport=httpx.ASGITransport(app=web_app(h)), base_url="http://127.0.0.1:8780",
                                     headers={"x-agent-hub": "1"}) as me:
            async def call(code=200, **data):
                r = await me.post("/hub/setup", json=data)
                assert r.status_code == code, r.text
                return r.json()
            await call(400, op="reconnect", agent="duet")
            await call(op="settings", agree="direct")
            for a in ("dot", "duet"):
                await call(op="reconnect", agent=a)
                on = h.direct if a == "dot" else h.companions[a]
                assert on.enabled, a
                await call(op="disconnect", agent=a)
                assert not on.enabled, a
                await call(op="reconnect", agent=a)
                assert on.enabled, a
            await call(400, op="reconnect", agent="claude")
        h.close()
    asyncio.run(run())


def test_community_uses_the_chosen_name(tmp_path):
    chosen = [""]
    owner = CommunityOwner(tmp_path/"community", name=lambda: chosen[0])

    def shown():
        def every(value):
            if isinstance(value, dict):
                yield from (v for k, v in value.items() if k == "name" and isinstance(v, str))
                value = value.values()
            if isinstance(value, (dict, list)) or hasattr(value, "__iter__") and not isinstance(value, str):
                for v in value:
                    yield from every(v)
        return set(every(owner.dispatch("window-000001", dict(op="sync"))))
    assert "我" in shown()
    chosen[0] = "小明"
    assert "小明" in shown() and "我" not in shown()
    owner.dispatch("window-000001", dict(op="rename", name="阿明"))
    chosen[0] = "大明"
    assert "阿明" in shown() and "大明" not in shown()


def png(side=256):
    import struct
    return (b"\x89PNG\r\n\x1a\n"+struct.pack(">I4sII", 13, b"IHDR", side, side)+b"\x08\x06\0\0\0"+b"\0"*4 +
            struct.pack(">I4s", 0, b"IEND")+b"\0"*4)


def test_pictures_prefer_the_owners_choice(tmp_path):
    f = Faces(tmp_path/"data", tmp_path)
    assert f.view() == {} and f.path("duet") == (None, False) and f.path("../settings.json") == (None, False)
    official = tmp_path/"agents/Duet/picture.png"
    official.parent.mkdir(parents=True)
    official.write_bytes(png(64))
    assert f.view()["duet"]["own"] is False and f.path("duet")[0] == official
    f.change("duet", base64.b64encode(png()).decode())
    f.change("me", base64.b64encode(png()).decode())
    assert {k: v["own"] for k, v in f.view().items()} == dict(me=True, duet=True)
    f.change("duet", None)
    f.change("duet", None)
    assert f.path("duet") == (official, False)
    huge, other = base64.b64encode(png(4000)).decode(), base64.b64encode(b"<svg onload=alert(1)>").decode()
    for who, data in (("dot", "%%"), ("dot", other), ("dot", huge), ("dot", ""), ("dot", 5), ("someone", None), ("../x", huge)):
        with pytest.raises(ValueError):
            f.change(who, data)
    assert not (tmp_path/"data/faces/dot").exists()


def test_dots_picture_comes_out_of_the_installed_app(tmp_path, monkeypatch):
    import struct
    white, yellow = png(), png(200)
    tree = json.dumps({"files": {"a.js": {"size": 3, "offset": "0"}, "webview": {"files": {
        "link": {"link": "a.js"}, "characters": {"files": {
            "alfred.png": {"size": len(yellow), "offset": str(3+len(white))}, "other.png": {"size": 3, "offset": "0"},
            "blossie.png": {"size": len(white), "offset": "3"}}}}}}}).encode()
    padded = tree+b"\0"*(-len(tree) % 4)
    archive = tmp_path/"webview.asar"
    archive.write_bytes(struct.pack("<4I", 4, len(padded)+8, len(padded)+4, len(tree))+padded+b"abc"+white+yellow)
    monkeypatch.setattr(faces, "chatgpt_app", lambda: iter([archive]))
    f = Faces(tmp_path/"data", tmp_path)
    assert f.looks() == [] and f.look("blossie") is None
    assert f.fetch_dot() is True and f.path("dot")[0].read_bytes() == white and f.view()["dot"]["own"] is False
    assert [x["id"] for x in f.looks()] == ["blossie", "alfred"]
    f.change("dot", look="alfred")
    assert f.path("dot")[0].read_bytes() == yellow and f.view()["dot"]["own"] is True
    for who, look in (("duet", "alfred"), ("dot", "other"), ("dot", "../picture"), ("dot", 5)):
        with pytest.raises(ValueError):
            f.change(who, look=look)
    f.change("dot", None)
    assert f.path("dot")[0].read_bytes() == white and f.fetch_dot() is False
    monkeypatch.setattr(faces, "chatgpt_app", lambda: iter([tmp_path/"gone.asar"]))
    assert Faces(tmp_path/"data", tmp_path/"other").fetch_dot() is False


def test_pictures_are_served_to_this_computer_only(tmp_path):
    async def run():
        h = Hub(tmp_path)
        async with httpx.AsyncClient(transport=httpx.ASGITransport(app=web_app(h)), base_url="http://127.0.0.1:8780") as me:
            assert (await me.get("/face/me")).status_code == 404
            sent = await me.post("/hub/setup", json=dict(op="picture", who="me", data=base64.b64encode(png()).decode()),
                                 headers={"x-agent-hub": "1"})
            assert sent.status_code == 200
            state = (await me.get("/hub/state", headers={"x-agent-hub": "1"})).json()
            assert state["pictures"]["me"]["own"] is True
            shown = await me.get("/face/me?v="+state["pictures"]["me"]["at"])
            assert shown.content == png() and shown.headers["content-type"] == "image/png"
            assert "immutable" in shown.headers["cache-control"] and shown.headers["x-content-type-options"] == "nosniff"
            assert (await me.get("/face/me", headers={"sec-fetch-site": "cross-site"})).status_code == 403
            assert (await me.get("/face/..%2Fsettings.json")).status_code == 404
        h.db.close()
    asyncio.run(run())
