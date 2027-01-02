"""Doors on this computer only. Each one can be opened and closed while the service runs."""
import asyncio
import contextlib
import socket

import uvicorn
from starlette.middleware.base import BaseHTTPMiddleware
from starlette.responses import JSONResponse

from settings import GUEST_PORT


class Listener(uvicorn.Server):
    # Signal handling belongs to the service as a whole.
    @contextlib.contextmanager
    def capture_signals(self):
        yield


class Port:
    def __init__(self, app, port, lifespan="off"):
        self.sock = socket.socket()
        try:
            # Windows would let a second program share the port. This one must be the only listener.
            self.sock.setsockopt(socket.SOL_SOCKET, socket.SO_EXCLUSIVEADDRUSE, 1)
            self.sock.bind(("127.0.0.1", port))
        except OSError:
            self.sock.close()
            raise
        self.server = Listener(uvicorn.Config(app, host="127.0.0.1", port=port, proxy_headers=False, access_log=False,
            log_level="warning", log_config=None, timeout_graceful_shutdown=2, lifespan=lifespan))
        self.task = asyncio.create_task(self.server.serve(sockets=[self.sock]))

    async def close(self):
        self.server.should_exit = True
        try:
            await self.task
        finally:
            self.sock.close()


def local_guard(app,port,public_origin=None):
    async def local_only(req, next_call):
        host=req.headers.get("host","")
        remote=port==GUEST_PORT and public_origin and "https://"+host==public_origin
        valid = bool(remote) or host in (f"127.0.0.1:{port}",f"localhost:{port}")
        origin=public_origin if remote else f"http://{host}"
        if remote and req.method in ("GET","HEAD"):
            valid &= req.url.path in ("/","/orbit.svg") or req.url.path.startswith("/assets/")
        else:
            valid &= req.headers.get("origin","" if remote else origin)==origin
            valid &= req.headers.get("sec-fetch-site","none") in ("same-origin","none")
        if req.url.path.startswith("/hub/"):
            valid &= req.headers.get("x-agent-hub")=="1"
        if not valid:
            return JSONResponse({"error":"此入口不接受這個請求"},403)
        try:
            res=await next_call(req)
        except ValueError as exc:
            return JSONResponse({"error":str(exc)},400)
        picture=req.url.path.startswith("/face/") and res.status_code==200  # its address changes with every new picture
        res.headers.update({"Cache-Control":"private, max-age=31536000, immutable" if picture else "no-store","X-Content-Type-Options":"nosniff",
             "Referrer-Policy":"no-referrer","Cross-Origin-Resource-Policy":"same-origin"})
        res.headers.setdefault("Content-Security-Policy",
             "default-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data: blob:; media-src 'self' blob:; frame-ancestors 'none'; object-src 'none'; base-uri 'none'; form-action 'self'")  # an added page brings its own
        return res
    app.add_middleware(BaseHTTPMiddleware,dispatch=local_only)
    return app
