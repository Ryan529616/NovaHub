"""A short, fail-closed update reservation on the Hub event loop.

Only the desktop process can request one through its child's existing stdin.
No HTTP endpoint can shut down the app or request an installation.
"""
import re
import sqlite3
import time

from starlette.responses import JSONResponse

PENDING = ("working", "desktop_waiting", "approval", "preparing", "tool_approval",
           "dot_queue", "dot_preparing", "dot_sending", "dot_waiting", "dot_read",
           "native_queue", "native_preparing", "native_sending", "native_waiting", "native_read")


class UpdateGate:
    def __init__(self, hub, rooms, outside):
        self.hub, self.rooms, self.outside = hub, rooms, outside
        self.setup = None
        self.active = self.clients = 0
        self.until = 0
        self.ticket = None
        self.last_busy = time.monotonic()

    @property
    def held(self):
        return time.monotonic() < self.until

    def wrap(self, app, guest=False):
        async def guarded(scope, receive, send):
            if scope["type"] != "http":
                return await app(scope, receive, send)
            remote = guest or scope.get("phone")
            stream = not remote and scope["path"] == "/events"
            changing = remote or scope["method"] not in ("GET", "HEAD") or scope["path"].startswith("/page/")
            if self.held and (changing or stream):
                return await JSONResponse({"error": "Hub 正在更新，請稍後重試。"}, 503)(scope, receive, send)
            if stream:
                self.clients += 1
            if changing:
                self.active += 1
            try:
                await app(scope, receive, send)
            finally:
                if stream:
                    self.clients -= 1
                if changing:
                    self.active -= 1
        return guarded

    def busy(self):
        hub, rooms, setup = self.hub, self.rooms, self.setup
        if (not setup or self.active or self.clients != 1 or self.outside.lock.locked()
                or hub.lock.locked() or rooms.lock.locked() or hub.uploads.active
                or setup.windows or setup.lock.locked() or setup.looking and not setup.looking.done()
                or any(not job.done() for job in rooms.jobs.values())
                or any(not f.done() for _, f in rooms.center.pending.values())
                or any(link.lock.locked() for link in hub.own.links.values())
                or any(not job.done() for job in hub.own.pages.looking.values())):
            return True
        if hub.uploads.db.execute("SELECT 1 FROM batches WHERE expires>? LIMIT 1", (int(time.time()),)).fetchone():
            return True
        if hub.db.execute("SELECT 1 FROM channel_rounds WHERE state='open' LIMIT 1").fetchone():
            return True
        marks = ",".join("?" for _ in PENDING)
        return bool(hub.db.execute(f"""SELECT 1 FROM deliveries d
            WHERE d.state IN ({marks}) OR (d.state='sent' AND EXISTS (
            SELECT 1 FROM messages m WHERE m.id=d.mid AND m.ts>=?)) LIMIT 1""",
            (*PENDING, int(time.time()*1000)-86400000)).fetchone())

    def observe(self):
        # Even if a task finishes between desktop probes, require quiet time.
        if not self.held:
            try:
                if not self.busy():
                    return
            except (sqlite3.Error, AttributeError, RuntimeError):
                pass
            self.last_busy = time.monotonic()

    def control(self, line):
        if not re.fullmatch(r"(reserve|now|cancel):[0-9a-f]{32}", line):
            return
        verb, key = line.split(":")
        if verb == "cancel":
            if self.ticket == key:
                self.until, self.ticket = 0, None
            return
        granted = False
        try:
            # No await between checking work and closing admission to new requests.
            # An update the owner asked for does not wait for a quiet minute, only for work to end.
            if not self.held and not self.busy() and (verb == "now" or time.monotonic()-self.last_busy >= 60):
                self.ticket, self.until = key, time.monotonic()+25
                granted = True
        except Exception:
            # An unavailable or unfamiliar store is never evidence of idleness.
            self.last_busy = time.monotonic()
        print(("reserved:" if granted else "busy:")+key, flush=True)
