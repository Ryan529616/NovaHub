"""The two ways in from outside this computer: the owner's own phone, and friends who were invited to a room.

Both are off until the owner switches them on, and off means that nothing listens for them.
"""
import asyncio
import logging
import re

import tailnet
from listening import Port, local_guard
from phone import Gate, account
from settings import GUEST_PORT, PHONE_PORT, PORT, ROOT

KINDS = ("phone", "guests")
LOCAL = {"phone": PHONE_PORT, "guests": GUEST_PORT}


def clean_address(value):
    text = value.strip().lower().rstrip("/") if isinstance(value, str) else ""
    host = re.fullmatch(r"https://([a-z0-9](?:[a-z0-9-]*[a-z0-9])?(?:\.[a-z0-9](?:[a-z0-9-]*[a-z0-9])?)+)(?::(\d{1,5}))?", text)
    if not host or len(text) > 200 or re.fullmatch(r"[\d.]+", host[1]) or not 0 < int(host[2] or 443) < 65536:
        raise ValueError("請填 https:// 開頭的網址，後面不用加路徑")
    return text.removesuffix(":443")


def url_of(host, port):
    return "https://"+host+("" if port == 443 else f":{port}")


class Outside:
    def __init__(self, hub, rooms, open_port=Port):
        self.hub, self.rooms, self.open_port = hub, rooms, open_port
        self.app = None        # the owner's own pages, set by the service
        self.update_gate = None
        self.listening, self.doors, self.notes = {}, {}, {}
        self.lock = asyncio.Lock()
        self.version = 0

    def changed(self):
        self.version += 1

    def last(self, kind):
        """What was chosen the last time, also while it is off."""
        value = self.hub.settings.data.get(kind)
        return value if isinstance(value, dict) else {}

    def config(self, kind):
        return self.last(kind) if self.last(kind).get("on") else None

    async def start(self):
        async with self.lock:
            for kind in KINDS:
                if self.config(kind):
                    await self.open(kind)

    async def stop(self):
        async with self.lock:
            await asyncio.gather(*(self.shut(kind) for kind in KINDS))

    async def open(self, kind):
        """Open what the settings say. A door that cannot open says why and leaves the rest of the Hub alone."""
        await self.shut(kind)
        cfg = self.config(kind)
        try:
            if kind == "phone":
                app = self.gate = Gate(self.app, PORT, lambda: self.config("phone"))
            else:
                from rooms import guest_app
                app = local_guard(guest_app(self.rooms, ROOT), GUEST_PORT, cfg["address"])
                if self.update_gate:
                    app = self.update_gate.wrap(app, guest=True)
            self.listening[kind] = self.open_port(app, LOCAL[kind])
        except OSError:
            logging.warning("Port %s is taken", LOCAL[kind])
            self.notes[kind] = f"這台電腦的連接埠 {LOCAL[kind]} 被另一個程式用掉了，關閉那個程式後再開啟一次。"
        else:
            if cfg.get("port"):
                self.doors[kind] = tailnet.Door("serve" if kind == "phone" else "funnel", cfg["port"], LOCAL[kind], self.changed)
            if kind == "guests":
                self.rooms.public_origin = cfg["address"]
        self.changed()

    async def shut(self, kind):
        if kind == "guests":
            self.rooms.public_origin = None
        self.notes.pop(kind, None)
        if kind == "phone" and kind in self.listening:
            self.gate.ending.set()
        for held in (self.doors.pop(kind, None), self.listening.pop(kind, None)):
            if held:
                await held.close()
        self.changed()

    def door(self, kind):
        if kind in self.notes:
            return dict(state="problem", link="", note=self.notes[kind])
        if kind in self.doors:
            return self.doors[kind].view()
        return dict(state="open" if kind in self.listening else "", link="", note="")

    def states(self):
        """For the menu: \"\" is off, everything else is on in some way."""
        return {kind: (self.door(kind)["state"] or "opening") if self.config(kind) else "" for kind in KINDS}

    # What the settings page shows and changes ------------------------------------------------------------------------

    async def tailscale(self):
        if tailnet.program() is None:
            return dict(state="missing", note=""), None
        try:
            state = await tailnet.ask("status", "--json")
            tailnet.me(state)
            return dict(state="ok", note=""), state
        except tailnet.TailnetError as exc:
            return dict(state="off", note=str(exc)), None

    async def view(self, kind):
        cfg, last = self.config(kind), self.last(kind)
        shown = dict(on=bool(cfg), door=self.door(kind), address=last.get("address", ""))
        shown["tailscale"], state = await self.tailscale()
        if state and cfg and cfg.get("port") and not self.same(cfg, tailnet.me(state)):
            shown["door"] = dict(state="problem", link="", note="Tailscale 換了帳號或電腦名稱，請先關閉再開啟一次。")
        if kind == "phone":
            found = tailnet.phones(state) if state else []
            shown["devices"] = [{k: p[k] for k in ("id", "name", "os", "online")} for p in found]
            known = {p["id"] for p in found}
            shown["picked"] = [d["id"] for d in last.get("devices", []) if d["id"] in known or not state]
            shown["gone"] = [d["name"] for d in last.get("devices", []) if state and d["id"] not in known] if cfg else []
        else:
            shown.update(by=last.get("by", "tailscale"), local=f"http://127.0.0.1:{GUEST_PORT}", **self.rooms.outsiders())
            if state and not (cfg and cfg["by"] == "tailscale"):
                used = await tailnet.ports()
                shown["ports"] = [dict(port=p, target=used.get(p) or "", free=p not in used) for p in tailnet.FUNNEL]
        return shown

    @staticmethod
    def same(cfg, own):
        return cfg["computer"] == own["id"] and cfg["account"] == account(own["login"]) and cfg["address"] == url_of(own["host"], cfg["port"])

    async def free(self, kind, wanted, none):
        """The port used last time if it is still free, or the first free one."""
        before, ours = self.last(kind).get("port"), f"http://127.0.0.1:{LOCAL[kind]}"
        for _ in range(8):
            used = await tailnet.ports()
            if before not in used or used[before] != ours:
                break
            await asyncio.sleep(.25)  # Tailscale is still closing the address we had a moment ago
        port = before if before in wanted and before not in used else next((p for p in wanted if p not in used), None)
        if port is None:
            raise tailnet.TailnetError(none)
        return port

    async def choose_phone(self, devices):
        if not isinstance(devices, list) or not 1 <= len(devices) <= 10 or not all(isinstance(d, str) for d in devices):
            raise ValueError("請先選擇手機")
        state = await tailnet.ask("status", "--json")
        own, found = tailnet.me(state), {p["id"]: p for p in tailnet.phones(state)}
        if not set(devices) <= set(found):
            raise ValueError("有一支手機已經不在你的 Tailscale 裡，請重新選擇")
        cfg = self.config("phone")
        port = cfg["port"] if cfg and self.same(cfg, own) and "phone" in self.doors else None
        if port is None:
            await self.shut("phone")
            port = await self.free("phone", tailnet.PRIVATE, "找不到空的連接埠，請先清掉幾個 Tailscale 的設定")
        return dict(port=port, address=url_of(own["host"], port), computer=own["id"], account=account(own["login"]),
                    devices=[dict(id=d, name=found[d]["name"]) for d in dict.fromkeys(devices)])

    async def choose_guests(self, by, address=None):
        if by == "own":
            return dict(by=by, address=clean_address(address))
        if by != "tailscale" or address is not None:
            raise ValueError("無效的設定")
        own = tailnet.me(await tailnet.ask("status", "--json"))
        await self.shut("guests")
        port = await self.free("guests", tailnet.FUNNEL, "Tailscale 能對外的三個連接埠都有人用了。先空出一個，或改用自己的網址。")
        return dict(by=by, port=port, address=url_of(own["host"], port), computer=own["id"], account=account(own["login"]))

    async def action(self, op, data):
        kind, _, op = op.partition("-")
        async with self.lock:
            if op == "on" and set(data) <= ({"devices"} if kind == "phone" else {"by", "address"}) and data:
                before = self.config(kind)
                try:
                    cfg = dict(await (self.choose_phone if kind == "phone" else self.choose_guests)(**data), on=True)
                except ValueError:
                    if before and kind not in self.listening:
                        await self.open(kind)  # as it was
                    raise
                self.hub.settings.keep(kind, cfg)
                # Another phone is let in without closing the door for the one that is using it.
                if not before or kind not in self.listening or any(before.get(k) != cfg.get(k) for k in ("port", "address")):
                    await self.open(kind)
            elif op == "off" and not data:
                await self.shut(kind)
                self.hub.settings.keep(kind, {**self.last(kind), "on": False})
                if kind == "guests":
                    await self.rooms.close_guests()
            elif op != "view" or data:
                raise ValueError("無效的設定")
            return await self.view(kind)
