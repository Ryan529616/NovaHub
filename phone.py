"""The owner's phone. It arrives through Tailscale, and every request has to prove which device it is.

Only devices the owner picked on this computer get in, only over the private network, and never what changes this
computer itself: starting programs, connecting tools and opening doors stay with the page on the computer.
"""
import asyncio
import contextlib
import hashlib
import hmac
import ipaddress
import re
import time

from starlette.datastructures import Headers
from starlette.responses import PlainTextResponse

import tailnet

CHECK_SECONDS = 15
READ = {"state", "find"}
WRITE = {"class", "uploads", "channels", "send", "seen", "reveal", "file", "native-history", "native", "dot-native",
         "codex-models", "claude-models", "pages", "setup"}
SETUP = {"view", "reconnect", "disconnect"}  # the rest of the settings page works on the computer only
REFUSED = "這個入口只限主人選定的手機。請確認手機和電腦的 Tailscale 都已連線。"


def account(login):
    return hashlib.sha256(login.encode()).hexdigest()


def binding(state, cfg):
    """Who may come in right now. A device that signed in again or changed hands has to be picked again."""
    own = tailnet.me(state)
    if own["id"] != cfg["computer"] or account(own["login"]) != cfg["account"]:
        raise tailnet.TailnetError("Tailscale 換了帳號，請重新選擇手機")
    picked = {d["id"] for d in cfg["devices"]}
    ips = {}
    for p in tailnet.phones(state):
        if p["id"] in picked:
            ips |= {str(ipaddress.ip_address(a)): p["id"] for a in p["ips"]}
    others = {str(ipaddress.ip_address(a)) for p in (state.get("Peer") or {}).values() if p.get("ID") not in picked
              for a in p.get("TailscaleIPs") or []}
    return dict(authority=f"{own['host']}:{cfg['port']}", account=cfg["account"], ips=set(ips)-others)


def single(headers, name, default=None):
    values = headers.getlist(name)
    if len(values) > 1:
        raise ValueError("Duplicate header")
    return values[0] if values else default


def allowed(scope, live):
    h = Headers(scope=scope)
    if (not scope.get("client") or scope["client"][0] != "127.0.0.1"
            or single(h, "host") != live["authority"] or single(h, "x-forwarded-proto") != "https"
            or single(h, "x-forwarded-host", live["authority"]) != live["authority"]
            or any(k in h for k in ("tailscale-funnel-request", "authorization", "proxy-authorization", "forwarded"))):
        return False
    login = single(h, "tailscale-user-login", "")
    if not login or not hmac.compare_digest(account(login), live["account"]):
        return False
    source = single(h, "x-forwarded-for")
    if not source or str(ipaddress.ip_address(source)) not in live["ips"]:
        return False
    method, path = scope["method"], scope["path"]
    origin, site = single(h, "origin"), single(h, "sec-fetch-site", "none")
    if origin is not None and origin != "https://"+live["authority"]:
        return False
    # A link tapped in Mail or Messages may open the page. Only the page itself may read data or do something.
    if method in ("GET", "HEAD") and path == "/":
        return single(h, "sec-fetch-dest", "document") in ("document", "empty")
    if site not in ("same-origin", "none"):
        return False
    if path.startswith("/hub/"):
        action = path[5:]
        return single(h, "x-agent-hub") == "1" and (
            method == "GET" and action in READ or method == "POST" and bool(origin) and action in WRITE)
    return method in ("GET", "HEAD") and (path in ("/events", "/orbit.svg", "/unread.svg", "/owner.webmanifest")
        or re.fullmatch(r"/assets/[a-zA-Z0-9_.-]+|/face/(dot/)?[a-z]{1,20}|/page/[\w.-]{1,160}", path) is not None)


class Gate:
    """Stands in front of the normal service, which answers only after the device has been checked."""

    def __init__(self, app, local_port, config, lookup=None):
        self.app, self.config = app, config
        self.lookup = lookup or (lambda: tailnet.ask("status", "--json"))
        self.host = f"127.0.0.1:{local_port}".encode()
        self.lock = asyncio.Lock()
        self.of, self.live, self.until = None, None, 0
        self.ending = asyncio.Event()

    async def current(self):
        """The checked devices, or nothing. Asked again every few seconds."""
        async with self.lock:
            cfg = self.config()
            if not cfg:
                return None
            if self.of != cfg or time.monotonic() >= self.until:
                self.live = None
                self.live = binding(await self.lookup(), cfg)
                self.of, self.until = cfg, time.monotonic()+CHECK_SECONDS
            return self.live if self.config() == cfg else None

    async def passes(self, scope):
        try:
            live = await self.current()
            return bool(live) and allowed(scope, live)
        except (OSError, ValueError, KeyError, TypeError, AttributeError, UnicodeError):
            return False

    async def __call__(self, scope, receive, send):
        if scope["type"] != "http":
            if scope["type"] == "websocket":
                await send({"type": "websocket.close", "code": 1008})
            return
        if not await self.passes(scope):
            return await PlainTextResponse(REFUSED, 403, headers={"Cache-Control": "no-store",
                "Content-Security-Policy": "default-src 'none'"})(scope, receive, send)
        # The normal guard and every check behind it stay in place. Cookies of other ports and the proxy's own
        # headers are nobody's business there.
        headers = [(k, v) for k, v in scope["headers"] if k not in (b"host", b"origin", b"cookie", b"sec-fetch-site")
                   and not k.startswith((b"tailscale-", b"x-forwarded-"))]
        headers += [(b"host", self.host), (b"origin", b"http://"+self.host)]
        inner = dict(scope, headers=headers, phone=True)
        if scope["path"] != "/events":
            return await self.app(inner, receive, send)
        # An open stream of notices ends when the device is no longer allowed, also in a quiet room.
        stream, ending = asyncio.create_task(self.app(inner, receive, send)), asyncio.create_task(self.ending.wait())
        try:
            while True:
                done, _ = await asyncio.wait([stream, ending], timeout=CHECK_SECONDS, return_when=asyncio.FIRST_COMPLETED)
                if stream in done:
                    return stream.result()
                if done or not await self.passes(scope):
                    break
        finally:
            stream.cancel()
            ending.cancel()
            await asyncio.gather(stream, ending, return_exceptions=True)
        with contextlib.suppress(Exception):  # the phone may be gone already
            await send({"type": "http.response.body", "body": b""})
