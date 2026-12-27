"""The phone and the invitations, with a stand-in for Tailscale. Nothing here reaches a network."""
import asyncio
import contextlib
import json
import os
import subprocess
import sys
import time
from pathlib import Path

import pytest

import outside
import phone
import tailnet
import testweb as httpx
from hub import Hub, uid
from listening import Port
from outside import Outside, clean_address
from rooms import Rooms
from server import web_app
from settings import GUEST_PORT, PHONE_PORT, PORT
from setup import Setup
from test_rooms import Engine

HOST = "desktop.fixture.ts.net"
LOGIN = "owner@example.org"


def tailnet_of(**more):
    return dict(BackendState="Running", Self=dict(ID="desktop", UserID=10, DNSName=HOST+"."), User={"10": dict(LoginName=LOGIN)},
        Peer={"p": dict(ID="phone", UserID=10, OS="iOS", DNSName="iphone.fixture.ts.net.", TailscaleIPs=["100.91.2.3", "fd7a:115c:a1e0::1"], Online=True),
              "a": dict(ID="tablet", UserID=10, OS="android", DNSName="tablet.fixture.ts.net.", TailscaleIPs=["100.91.2.4"]),
              "m": dict(ID="mac", UserID=10, OS="macOS", DNSName="mac.fixture.ts.net.", TailscaleIPs=["100.91.2.5"]),
              "f": dict(ID="friend", UserID=11, OS="iOS", DNSName="other.fixture.ts.net.", TailscaleIPs=["100.91.2.6"])}, **more)


class Tailscale:
    def __init__(self, folder, monkeypatch):
        self.home = folder/"tailscale"
        self.home.mkdir()
        self.state = tailnet_of()
        self.config = {}
        self.save()
        monkeypatch.setenv("FAKE_TAILSCALE", str(self.home))
        monkeypatch.setattr(tailnet, "program", lambda: Path("tailscale.exe"))
        real = asyncio.create_subprocess_exec

        async def spawn(exe, *args, **kw):
            assert exe == "tailscale.exe" and kw["creationflags"]
            return await real(sys.executable, "-S", str(Path(__file__).with_name("testtailscale.py")), *args, **kw)
        monkeypatch.setattr(tailnet.asyncio, "create_subprocess_exec", spawn)

    def save(self):
        (self.home/"status.json").write_text(json.dumps(self.state), encoding="utf-8")
        (self.home/"config.json").write_text(json.dumps(self.config), encoding="utf-8")

    def taken(self, *ports):
        self.config = dict(TCP={str(p): {"HTTPS": True} for p in ports},
                           Web={f"{HOST}:{p}": {"Handlers": {"/": {"Proxy": "http://127.0.0.1:4011"}}} for p in ports})
        self.save()

    def open(self):
        return sorted(p.name for p in self.home.glob("*,*,*"))


@pytest.fixture
def ts(tmp_path, monkeypatch):
    async def programs(*_):
        return {}
    monkeypatch.setattr(Setup, "programs", programs)
    return Tailscale(tmp_path, monkeypatch)


async def until(check, seconds=8):
    end = time.monotonic()+seconds
    while not check():
        assert time.monotonic() < end, "took too long"
        await asyncio.sleep(.02)


@contextlib.asynccontextmanager
async def service(folder, ports=None):
    """The same parts the real service has. Without ports they are called directly and nothing listens."""
    (folder/"data").mkdir(exist_ok=True)
    h = Hub(folder/"data")
    r = Rooms(h, Engine, Engine)

    class Held:
        def __init__(self, app, port):
            self.app, self.port = app, port

        async def close(self):
            pass
    o = Outside(h, r, ports or Held)
    o.app = web_app(h, classroom=r, outside=o)
    try:
        yield h, r, o
    finally:
        await o.stop()
        await r.close()
        h.close()


def client(app, base, **headers):
    return httpx.AsyncClient(transport=httpx.ASGITransport(app=app), base_url=base, headers={"x-agent-hub": "1", **headers})


def from_phone(o, address, ip="100.91.2.3", **more):
    return client(o.listening["phone"].app, address, **{"tailscale-user-login": LOGIN, "x-forwarded-for": ip, "x-forwarded-proto": "https",
                  "origin": address, **more})


def test_everything_is_shut_until_the_owner_opens_it(tmp_path, ts):
    async def run():
        async with service(tmp_path) as (h, r, o), client(o.app, f"http://127.0.0.1:{PORT}") as me:
            await o.start()
            assert not o.listening and not o.doors and r.public_origin is None and o.states() == dict(phone="", guests="")
            assert not (ts.home/"calls.txt").exists()
            seen = (await me.post("/hub/setup", json=dict(op="phone-view"))).json()
            assert [(d["name"], d["os"], d["online"]) for d in seen["devices"]] == [("iphone", "iPhone 或 iPad", True), ("tablet", "Android", False)]
            assert not seen["on"] and "ips" not in seen["devices"][0]
            for wrong in (dict(op="phone-on"), dict(op="phone-on", devices=[]), dict(op="phone-on", devices=["friend"]), dict(op="phone-on", devices=["mac"]),
                          dict(op="phone-on", devices="phone"), dict(op="phone-off", x=1), dict(op="phone-x"), dict(op="guests-on"), dict(op="guests-on", by="x"),
                          dict(op="guests-on", by="own", address="http://example.org"), dict(op="guests-on", by="own"),
                          dict(op="guests-on", by="tailscale", address="https://example.org")):
                assert (await me.post("/hub/setup", json=wrong)).status_code == 400, wrong
            assert not o.listening and not ts.open()
    asyncio.run(run())


def test_the_phone_gets_in_and_nobody_else(tmp_path, ts):
    ts.taken(443, 9443, 9444)

    async def run():
        async with service(tmp_path) as (h, r, o), client(o.app, f"http://127.0.0.1:{PORT}") as me:
            on = (await me.post("/hub/setup", json=dict(op="phone-on", devices=["phone"]))).json()
            assert on["on"] and on["address"] == f"https://{HOST}:9445" and on["picked"] == ["phone"]
            await until(lambda: o.door("phone")["state"] == "open")
            assert ts.open() == [f"9445,serve,{PHONE_PORT}"]  # what was there before stays as it is
            address = on["address"]
            async with from_phone(o, address) as p:
                assert (await p.get("/hub/state?room=lounge")).status_code == 200
                sent = await p.post("/hub/class", json=dict(action="send", room="lounge", rev=r.config("lounge")["rev"], id=uid(), body="從手機"))
                assert sent.status_code == 200, sent.text
                assert (await p.post("/hub/setup", json=dict(op="view"))).status_code == 200
                # What starts programs or opens doors is for the computer only.
                for op in ("tools-read", "tools-add", "phone-view", "phone-on", "phone-off", "guests-on", "guests-off", "settings", "connect", "login", "picture"):
                    refused = await p.post("/hub/setup", json=dict(op=op))
                    assert refused.status_code == 400 and "電腦上" in refused.json()["error"], op
                for path in ("/hub/community", "/hub/room", "/hub/unknown", "/hub/state"):
                    assert (await p.post(path, json={})).status_code == 403, path
                for path in ("/health", "/hub/community", "/index.html", "/assets/../server.py", "/face/..%2Fx"):
                    assert (await p.get(path)).status_code in (403, 404), path
                bad = {"origin": "https://desktop.fixture.ts.net:443", "sec-fetch-site": "same-site", "host": "localhost:8782", "x-forwarded-host": "another",
                       "x-forwarded-proto": "http", "tailscale-funnel-request": "?1", "authorization": "Bearer x", "tailscale-user-login": "someone@example.org",
                       "x-agent-hub": "0", "x-forwarded-for": "100.91.2.4"}
                for key, value in bad.items():
                    assert (await p.get("/hub/state?room=lounge", headers={key: value})).status_code == 403, key
                for value in ("100.91.2.6", "100.91.2.5", "127.0.0.1", "100.91.2.3, 100.91.2.4", "x", ""):
                    assert (await p.get("/", headers={"x-forwarded-for": value})).status_code == 403, value
            for missing in ("tailscale-user-login", "x-forwarded-for", "x-forwarded-proto"):
                async with from_phone(o, address) as p:
                    p.headers.pop(missing)
                    assert (await p.get("/")).status_code == 403, missing
            # A second device joins without closing the door for the first.
            door = o.doors["phone"]
            await me.post("/hub/setup", json=dict(op="phone-on", devices=["phone", "tablet"]))
            assert o.doors["phone"] is door
            async with from_phone(o, address, "100.91.2.4") as p:
                assert (await p.get("/hub/state?room=lounge")).status_code == 200
            await me.post("/hub/setup", json=dict(op="phone-on", devices=["tablet"]))
            async with from_phone(o, address) as p:
                assert (await p.get("/hub/state?room=lounge")).status_code == 403
            gate = o.listening["phone"].app
            off = (await me.post("/hub/setup", json=dict(op="phone-off"))).json()
            assert not off["on"] and off["picked"] == ["tablet"] and not o.listening and not o.doors
            await until(lambda: not ts.open())
            o.listening["phone"] = type("Old", (), dict(app=gate, close=lambda self: asyncio.sleep(0)))()
            async with from_phone(o, address, "100.91.2.4") as p:
                assert (await p.get("/hub/state?room=lounge")).status_code == 403
            again = (await me.post("/hub/setup", json=dict(op="phone-on", devices=["phone"]))).json()
            assert again["address"] == address
    asyncio.run(run())


def test_a_phone_that_changed_has_to_be_picked_again(tmp_path, ts, monkeypatch):
    monkeypatch.setattr(phone, "CHECK_SECONDS", 0)

    async def run():
        async with service(tmp_path) as (h, r, o):
            on = await o.action("phone-on", dict(devices=["phone"]))

            async def code():
                ts.save()
                async with from_phone(o, on["address"]) as p:
                    return (await p.get("/")).status_code
            assert await code() in (200, 404)  # 404 while the pages are not built
            peer = ts.state["Peer"]["p"]
            for key, value in (("ID", "someone"), ("UserID", 11), ("Expired", True), ("Tags", ["tag:x"]), ("OS", "linux"), ("TailscaleIPs", ["100.91.9.9"])):
                old = peer.get(key)
                peer[key] = value
                assert await code() == 403, key
                peer[key] = old
            ts.state["Peer"]["a"]["TailscaleIPs"] = ["100.91.2.3"]
            assert await code() == 403
            ts.state = tailnet_of()
            ts.state["User"]["10"]["LoginName"] = "new@example.org"
            assert await code() == 403 and "換了帳號" in (await o.view("phone"))["door"]["note"]
            ts.state = {**tailnet_of(), "BackendState": "Stopped"}
            assert await code() == 403 and (await o.view("phone"))["tailscale"]["state"] == "off"
    asyncio.run(run())


def test_an_open_stream_ends_with_the_permission(tmp_path, ts, monkeypatch):
    monkeypatch.setattr(phone, "CHECK_SECONDS", .05)

    async def run():
        async with service(tmp_path) as (h, r, o):
            started, stopped = asyncio.Event(), asyncio.Event()

            async def events(scope, receive, send):
                assert scope["phone"] and not any(k.startswith((b"cookie", b"tailscale-", b"x-forwarded-")) for k, _ in scope["headers"])
                started.set()
                try:
                    await asyncio.Event().wait()
                finally:
                    stopped.set()
            o.app = events
            on = await o.action("phone-on", dict(devices=["phone"]))
            headers = {"host": on["address"][8:], "tailscale-user-login": LOGIN, "x-forwarded-for": "100.91.2.3", "x-forwarded-proto": "https", "cookie": "x"}
            scope = dict(type="http", method="GET", path="/events", client=("127.0.0.1", 0), headers=[(k.encode(), v.encode()) for k, v in headers.items()])
            open_ = asyncio.create_task(o.listening["phone"].app(scope, None, None))
            await asyncio.wait_for(started.wait(), 5)
            h.settings.keep("phone", {**h.settings.data["phone"], "on": False})
            await asyncio.wait_for(open_, 5)
            assert stopped.is_set()
    asyncio.run(run())


def test_friends_come_in_only_while_invitations_are_on(tmp_path, ts):
    ts.taken(443, 8443)

    async def run():
        async with service(tmp_path) as (h, r, o), client(o.app, f"http://127.0.0.1:{PORT}") as me:
            async def owner(code=200, path="class", **data):
                res = await me.post("/hub/"+path, json=data)
                assert res.status_code == code, res.text
                return res.json()
            room = await owner(action="edit", name="朋友", policy={"codex": []})
            invite = dict(action="invite", room=room["id"], capacity=2)
            assert "邀請" in (await owner(400, **invite, rev=1))["error"]
            free = (await owner(path="setup", op="guests-view"))["ports"]
            assert [(p["port"], p["free"]) for p in free] == [(443, False), (8443, False), (10000, True)] and free[0]["target"].endswith(":4011")
            on = await owner(path="setup", op="guests-on", by="tailscale")
            assert on["address"] == f"https://{HOST}:10000" == r.public_origin
            await until(lambda: o.door("guests")["state"] == "open")
            assert ts.open() == [f"10000,funnel,{GUEST_PORT}"] and o.states() == dict(phone="", guests="open")
            link = (await owner(**invite, rev=1))["link"]
            assert link.startswith(on["address"]+"/#room.")
            guest = client(o.listening["guests"].app, on["address"], origin=on["address"])
            async with guest:
                key = (await guest.post("/hub/class", json=dict(action="join", token=link.split("#")[1], name="小美"))).json()["ticket"]
                inside = dict(headers={"authorization": "Bearer "+key}, json=dict(action="state"))
                assert (await guest.post("/hub/class", **inside)).status_code == 200
                for path in ("/hub/state", "/events", "/hub/setup", "/face/me"):
                    assert (await guest.get(path)).status_code == 403, path
                assert (await guest.post("/hub/setup", json=dict(op="view"))).status_code in (404, 405)
                view = await owner(path="setup", op="guests-view")
                assert (view["joined"], view["invited"]) == (1, 1)
                # Closing Agent Hub is not switching invitations off: everybody is still in after the next start.
                await o.stop()
                assert r.public_origin is None and not o.listening
                await until(lambda: not ts.open())
                await o.start()
                async with client(o.listening["guests"].app, on["address"], origin=on["address"]) as later:
                    assert (await later.post("/hub/class", **inside)).status_code == 200
                await owner(path="setup", op="guests-off")
                assert r.public_origin is None and not o.listening
                await until(lambda: not ts.open())
                # Opening again does not bring anybody back.
                await owner(path="setup", op="guests-on", by="tailscale")
                assert (await guest.post("/hub/class", **inside)).status_code == 403
                assert (await guest.post("/hub/class", json=dict(action="join", token=link.split("#")[1], name="小明"))).status_code == 403
            # The three ports are taken by something else: say so and leave them alone.
            await owner(path="setup", op="guests-off")
            ts.taken(*tailnet.FUNNEL)
            await until(lambda: not ts.open())
            assert "三個連接埠" in (await owner(400, path="setup", op="guests-on", by="tailscale"))["error"]
            assert not o.listening and not o.states()["guests"]
            own = await owner(path="setup", op="guests-on", by="own", address="https://Hub.Example.org:443/")
            assert own["address"] == "https://hub.example.org" == r.public_origin and own["door"]["state"] == "open" and not o.doors
            assert not ts.open()
    asyncio.run(run())


def test_what_tailscale_says_reaches_the_owner(tmp_path, ts, monkeypatch):
    monkeypatch.setattr(tailnet, "RETRY", .1)

    async def run():
        async with service(tmp_path) as (h, r, o):
            (ts.home/"ask").touch()
            await o.action("phone-on", dict(devices=["phone"]))
            await until(lambda: o.door("phone")["state"] == "ask")
            assert o.door("phone")["link"] == "https://login.tailscale.com/f/serve?node=nTEST"
            (ts.home/"ask").unlink()
            await until(lambda: o.door("phone")["state"] == "open")
            assert not o.door("phone")["link"]
            await o.stop()
            await until(lambda: not ts.open())
            # The next start finds the port taken by something the owner set up meanwhile.
            port = h.settings.data["phone"]["port"]
            ts.taken(port)
            await o.start()
            await until(lambda: o.door("phone")["state"] == "problem")
            assert "連接埠" in o.door("phone")["note"]
            await o.action("phone-off", {})
            assert (await o.action("phone-on", dict(devices=["phone"])))["address"] == f"https://{HOST}:{port+1}"
        monkeypatch.setattr(tailnet, "program", lambda: None)
        async with service(tmp_path) as (h, r, o):
            await o.start()
            assert (await o.view("phone"))["tailscale"]["state"] == "missing"
            with pytest.raises(ValueError, match="還沒有 Tailscale"):
                await o.action("phone-on", dict(devices=["phone"]))
            assert o.config("phone") and "phone" in o.listening
    asyncio.run(run())


def test_the_doors_really_open_and_close(tmp_path, ts):
    """With real sockets on this computer. The test plays the part of Tailscale's proxy."""
    import http.client

    def get(port, **headers):
        c = http.client.HTTPConnection("127.0.0.1", port, timeout=5)
        try:
            c.request("GET", "/orbit.svg", headers=headers)
            return c.getresponse().status
        finally:
            c.close()

    async def run():
        import socket
        with socket.socket() as probe:
            probe.bind(("127.0.0.1", 0))
            spare = probe.getsockname()[1]
        async with service(tmp_path, lambda app, port: Port(app, spare)) as (h, r, o):
            on = await o.action("phone-on", dict(devices=["phone"]))
            good = {"Host": on["address"][8:], "Tailscale-User-Login": LOGIN, "X-Forwarded-For": "100.91.2.3", "X-Forwarded-Proto": "https"}
            await until(lambda: o.listening["phone"].server.started)
            assert await asyncio.to_thread(get, spare) == 403
            assert await asyncio.to_thread(lambda: get(spare, **good)) in (200, 404)
            with socket.socket() as second, pytest.raises(OSError):
                second.bind(("127.0.0.1", spare))
            with pytest.raises(OSError):
                Port(o.app, spare)
            # A phone that is looking at the page does not hold the door open.
            live = http.client.HTTPConnection("127.0.0.1", spare, timeout=5)
            await asyncio.to_thread(live.request, "GET", "/events", None, good)
            answer = await asyncio.to_thread(live.getresponse)
            assert answer.status == 200
            begun = time.monotonic()
            await o.action("phone-off", {})
            assert time.monotonic()-begun < 1.5
            live.close()
            with pytest.raises(OSError):
                await asyncio.to_thread(get, spare)
            # Taken by another program: the owner reads that, and everything else goes on.
            with socket.socket() as other:
                other.bind(("127.0.0.1", spare))
                other.listen()
                seen = await o.action("phone-on", dict(devices=["phone"]))
                assert seen["door"]["state"] == "problem" and str(PHONE_PORT) in seen["door"]["note"] and not o.doors
    asyncio.run(run())


def test_an_address_does_not_outlive_the_service(ts):
    """The service is ended the hard way. Windows takes the Tailscale program with it."""
    code = f"""
import asyncio, os, sys
sys.path[:0] = {sys.path!r}
import tailnet
from pathlib import Path
real = asyncio.create_subprocess_exec
async def spawn(exe, *args, **kw):
    return await real(sys.executable, "-S", {str(Path(__file__).with_name("testtailscale.py"))!r}, *args, **kw)
tailnet.asyncio.create_subprocess_exec, tailnet.program = spawn, lambda: Path("tailscale.exe")
async def main():
    door = tailnet.Door("funnel", 443, 5, lambda: None)
    while door.state != "open":
        await asyncio.sleep(.02)
    print("open", flush=True)
    await asyncio.sleep(60)
asyncio.run(main())
"""
    p = subprocess.Popen([sys.executable, "-c", code], stdout=subprocess.PIPE, env=dict(os.environ))
    try:
        assert p.stdout.readline().strip() == b"open" and ts.open() == ["443,funnel,5"]
        p.kill()
        p.wait()
        end = time.monotonic()+5
        while ts.open() and time.monotonic() < end:
            time.sleep(.02)
        assert not ts.open()
    finally:
        p.kill()
        p.stdout.close()


def test_addresses_of_the_owner():
    assert clean_address(" https://Hub.example.org/ ") == "https://hub.example.org"
    assert clean_address("https://hub.example.org:8443") == "https://hub.example.org:8443"
    for wrong in ("", None, "hub.example.org", "http://hub.example.org", "https://localhost", "https://10.0.0.1", "https://a.org/x", "https://a.org?x",
                  "https://u:p@a.org", "https://a.org:0", "https://a.org:99999", "https://-a.org", "https://a..org", "https://"+"a"*250+".org"):
        with pytest.raises(ValueError):
            clean_address(wrong)
