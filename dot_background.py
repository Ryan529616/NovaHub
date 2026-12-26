"""One owner-selected, invisible Windows WebView2 over private stdio. No HTTP driver."""
import asyncio
import contextlib
import json
from pathlib import Path
import time

from cli import NO_WINDOW

EXE = Path(__file__).resolve().parent / "DotBackground" / "DotBackground.exe"
IDLE = 120
STARTUP = 35
PAUSED = {"wrong", "login", "verification", "occupied", "unsupported"}


class WebViewPipe:
    """Private one-child transport. Each provider owns its own process and profile."""
    def __init__(self):
        self.proc = None
        self.wake = asyncio.Event()
        self.profile_lock = asyncio.Lock()

    async def open(self, exe):
        async with self.profile_lock:
            self.proc = await asyncio.create_subprocess_exec(str(exe), "--worker",
                stdin=asyncio.subprocess.PIPE, stdout=asyncio.subprocess.PIPE,
                stderr=asyncio.subprocess.DEVNULL, limit=2**20, creationflags=NO_WINDOW)

    async def exchange(self, command):
        p = self.proc
        async with asyncio.timeout(15):
            p.stdin.write(json.dumps(command, ensure_ascii=False).encode() + b"\n")
            await p.stdin.drain()
            answer = json.loads(await p.stdout.readline())
        if not isinstance(answer, dict):
            raise ValueError("invalid WebView response")
        return answer

    async def close(self):
        p, self.proc = self.proc, None
        if p is None:
            return
        p.stdin.close()
        try:
            await asyncio.wait_for(p.wait(), 5)
        except TimeoutError:
            with contextlib.suppress(ProcessLookupError):
                p.kill()
            await p.wait()

    async def wait(self, seconds):
        with contextlib.suppress(TimeoutError):
            await asyncio.wait_for(self.wake.wait(), seconds)
        self.wake.clear()


class Background(WebViewPipe):
    def __init__(self, direct):
        super().__init__()
        self.d = direct
        db = direct.db
        db.execute("CREATE TABLE IF NOT EXISTS dot_background(id INTEGER PRIMARY KEY CHECK(id=1))")
        self.enabled = bool(db.execute("SELECT 1 FROM dot_background").fetchone())
        self.phase = "standby" if self.enabled and direct.pin else "starting" if self.enabled else "off"
        self.generation = 0
        direct.pairing = self.enabled and not direct.pin

    def phase_to(self, phase):
        if self.phase != phase:
            self.phase = phase
            self.d.version += 1

    def queued(self):
        return bool(self.d.db.execute("SELECT 1 FROM deliveries WHERE agent='dot' AND state='dot_queue'").fetchone())

    def select(self, enabled):
        if type(enabled) is not bool or self.d.active() or self.queued():
            raise ValueError("請等目前的 Dot 投遞結束再切換連接")
        if enabled and not EXE.is_file():
            raise ValueError("找不到 Dot 的背景程式，請重新安裝 Agent Hub")
        self.d.pairing = enabled and not self.d.pin
        if enabled:
            self.d.db.execute("INSERT OR IGNORE INTO dot_background VALUES(1)")
        else:
            self.d.db.execute("DELETE FROM dot_background")
        self.enabled = enabled
        self.generation += 1
        self.reset_page()
        self.phase_to("starting" if enabled else "off")
        self.wake.set()

    def reset_page(self):
        d = self.d
        d.last_state, d.last_seen, d.page = "offline", 0, None
        d.version += 1

    def needs_browser(self):
        return bool(self.d.active() or self.queued() or self.d.hub.mirror.listening("dot"))

    async def pulse(self, epoch):
        d = self.d
        probe = await self.exchange({"op":"probe","history":d.hub.mirror.want_probe("dot")})
        if epoch != self.generation:
            return "off"
        if not probe.get("finger"):
            return probe.get("state", "fault")
        base = {"page":probe["page"], "finger":probe["finger"]}
        job = d.step(dict(base, op="poll", last=probe["last"], state=probe["state"]))
        if job.get("state")=="wrong":
            return "wrong"
        if "ticket" not in job:
            if job.get("state")=="idle":d.hub.mirror.observe("dot",probe)
            return "connected"
        ticket = job["ticket"]
        reply = await self.exchange({**base, **job})
        if job["op"]=="prepare" and reply.get("prepared") is True:
            d.step(dict(base, op="arm", ticket=ticket))
            reply = await self.exchange(dict(base, op="click", ticket=ticket))
        if reply.get("wait") is not True:
            if reply.get("state") or reply.get("error"):
                reply = {"error":reply.get("error") or "changed"}
            d.step(dict(base, op="result", ticket=ticket, result=reply))
        return "connected"

    async def serve(self, epoch):
        await self.open(EXE)
        last_work = last_ok = time.monotonic()
        while self.enabled and epoch == self.generation:
            phase = await self.pulse(epoch)
            now = time.monotonic()
            if phase == "connected":
                self.phase_to(phase)
                last_ok = now
                if self.needs_browser() or self.d.last_state!="ready":
                    last_work = now
                elif now-last_work >= IDLE or not self.d.enabled:
                    return "standby"
            elif phase in ("occupied", "wrong", "fault", "off"):
                return phase
            elif now-last_ok >= STARTUP:
                return phase if phase in PAUSED else "unsupported" if phase=="offline" else "fault"
            await self.wait(1 if self.d.active() or phase!="connected" else 2.4)
        return "off"

    async def run(self):
        delay = 5
        while True:
            if not self.enabled or self.phase in PAUSED:
                await self.wake.wait()
                self.wake.clear()
                continue
            if self.phase=="standby" and not self.needs_browser():
                await self.wait(1)
                continue
            epoch = self.generation
            self.phase_to("starting")
            phase = "fault"
            try:
                phase = await self.serve(epoch)
            except (OSError, ValueError, KeyError, TimeoutError, TypeError):
                pass  # Never log prompts, URL paths, browser data or raw driver errors.
            finally:
                await self.close()
                if epoch == self.generation:
                    with self.d.db:
                        t = self.d.active()
                        if t:
                            self.d.mark(t["mid"], "dot_draft" if t["state"]=="dot_preparing" else "dot_uncertain")
                    self.reset_page()
                    self.phase_to(phase)
            if phase=="fault" and epoch == self.generation:
                await self.wait(delay)
                delay = min(300, delay*2)
            else:
                delay = 5
