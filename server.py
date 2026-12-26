"""The local web service. It listens on this computer only."""
import asyncio
import contextlib
import json
import logging
import socket
import sys
import threading

import attachments
import faces
from uploads import MissingUpload

import uvicorn
from starlette.applications import Starlette
from starlette.middleware.base import BaseHTTPMiddleware
from starlette.responses import JSONResponse, Response, StreamingResponse
from starlette.routing import Route, Mount
from starlette.staticfiles import StaticFiles
from hub import AGENTS, Hub, check
from rooms import guest_app, Rooms
from settings import DATA, GUEST_PORT, HOME, PORT, ROOT
from setup import Setup

VERSION = "0.1.0"

def web_app(hub, port=PORT, classroom=None):
    setup=Setup(hub)
    # Only the owner on this computer may enter Community as the desktop operator.
    # The guest application deliberately omits this route.
    from community.desktop import CommunityOwner
    installed=hub.folder==DATA and port==PORT
    community=CommunityOwner((hub.folder.parent if installed else hub.folder)/'community',native=installed,name=lambda:hub.settings.data.get("name"))
    async def get_state(req):
        room = req.query_params.get("room","lounge")
        before = int(req.query_params.get("before",0))
        check(0<=before<2**63,"無效的訊息位置")
        state=hub.state(room, before)
        if isinstance(classroom,Rooms): classroom.decorate(state,room)
        # Older desktop tabs used nativeOrigin to add a badge to every imported
        # bubble. Keep provenance available only to the message details panel.
        for item in state["messages"]:
            if item.pop("nativeOrigin",False):item["localCopy"]=True
        return JSONResponse(state)

    async def search(req):
        return JSONResponse(hub.search(req.query_params.get("q","")))

    async def change(req):
        check(req.headers.get("content-type","").split(";")[0]=="application/json","需要 JSON")
        content = bytearray()
        async for chunk in req.stream():
            content += chunk
            check(len(content)<=(attachments.WIRE if req.path_params["action"]=="send" else 64000),"附件或訊息過長")
        data = json.loads(content)
        check(isinstance(data,dict) and all(isinstance(data.get(k), (str,type(None)))
              for k in ("id","room","parent","mode")), "無效的請求")
        action = req.path_params["action"]
        if action=="native-history":
            agent=data.get("agent")
            check(agent is None or isinstance(agent,str) and agent in AGENTS,"無效的 Agent")
            if hub.folder==DATA and port==PORT:hub.mirror.request(agent)
            return JSONResponse({"ok":True})
        if action=="channels":
            return JSONResponse(hub.channels.owner(data))
        if action in ("native","dot-native") and (data.get("enabled") is True or data.get("background") is True):
            check(hub.settings.agreed("direct"),"請先看過直接對話的說明並同意，再連接")
        if action=="native":
            agent=data.pop("agent",None)
            check(isinstance(agent,str) and agent in hub.companions,"無效的 Agent")
            return JSONResponse(hub.companions[agent].owner(data))
        if action=="dot-native":return JSONResponse(hub.direct.owner(data))
        if action=="setup":return JSONResponse(await setup.action(data))
        if isinstance(classroom,Rooms):
            if action=="codex-models":return JSONResponse(await classroom.catalog_models())
            if action=="claude-models":return JSONResponse(await classroom.catalog_claude())
            check(action!="room","請重新載入 Hub，使用新版房間設定")
            if action=="send":
                check(hub.room(data.get("room"))["kind"]!="group","請重新載入 Hub，使用新版聊天室")
        if action=="file":
            room=hub.room(data.get("room"))
            check(not hub.db.execute("SELECT 1 FROM room_trash WHERE room=?",(room["id"],)).fetchone(),"請先還原聊天室")
            return attachments.download(hub.db,room["id"],data.get("id"))
        if action=="send":
            check(hub.room(data.get("room"))["kind"]!="channel","共享頻道只接受貼文")
            try:
                batch=await hub.uploads.prepare(data,data["room"],"me")
                if batch: hub.uploads.lookup(data["room"],"me",batch)
            except BlockingIOError:
                return JSONResponse({"error":"正在處理同一則附件，請稍後再試"},409)
            except MissingUpload:
                return JSONResponse({"error":"上傳已取消或過期，請重新上傳"},404)
        if action=="seen":
            room = hub.room(data.get("room"))
            seq = data.get("seq")
            check(isinstance(seq,int) and 0<=seq<2**63,"無效的已讀位置")
            with hub.db:
                hub.db.execute("UPDATE rooms SET seen=? WHERE id=? AND seen<?",(seq,room["id"],seq))
            return JSONResponse({"ok":True})
        call = {"send":hub.post, "room":hub.edit, "reveal":hub.reveal}.get(action)
        check(call is not None, "未知操作")
        result = call(data)
        if action=="send":
            if batch: hub.uploads.drop(batch)
            await hub.sync()
        return JSONResponse(result)

    async def face(req):
        look=req.path_params.get("look")
        path=hub.faces.look(look) if look else hub.faces.path(req.path_params["who"])[0]
        if not path:return Response(status_code=404)
        data=path.read_bytes()
        return Response(data,media_type=faces.kind(data))

    async def events(req):
        async def notices():
            version = -1
            while True:
                current=(hub.db.total_changes,hub.settings.version,setup.version,hub.direct.version,hub.mirror.version,
                         tuple(c.version for c in hub.companions.values()),
                         classroom.presence.version if isinstance(classroom,Rooms) else 0)
                if version!=current:
                    version = current
                    yield f"data: {hub.db.total_changes}\n\n"
                await asyncio.sleep(0.7)
        return StreamingResponse(notices(),media_type="text/event-stream")

    async def tick():
        while True:
            try:
                hub.direct.tick()
                hub.uploads.expire()
                if isinstance(classroom,Rooms):
                    classroom.presence.expire()
                    await classroom.expire()
                await hub.sync()
            except Exception:
                logging.exception("Hub upkeep failed")
            await asyncio.sleep(2)

    @contextlib.asynccontextmanager
    async def lifespan(app):
        hub.direct.recover()
        for c in hub.companions.values():c.recover()
        if hub.settings.agreed("direct"):setup.official()
        natives=[asyncio.create_task(c.run()) for c in hub.companions.values()]
        if hub.folder==DATA and port==PORT:natives.append(asyncio.create_task(hub.mirror.run()))
        background=asyncio.create_task(hub.direct.background.run())
        task=asyncio.create_task(tick())
        try:
            yield
        finally:
            setup.stop()
            for job in (task,background,*natives):job.cancel()
            await asyncio.gather(task,background,*natives,return_exceptions=True)

    app = Starlette(routes=[
        Route("/health", lambda r: JSONResponse({"service":"agent-hub","version":VERSION})),
        Route("/events",events), Route("/face/{who}",face), Route("/face/dot/{look}",face),
        Route("/hub/community",community.__call__,methods=["POST"]),
        Route("/hub/state",get_state), Route("/hub/find",search),
        *([Route("/hub/class",classroom.endpoint,methods=["POST"])] if classroom else []),
        Route("/hub/uploads",hub.uploads.endpoint,methods=["POST"]),
        Route("/hub/{action}",change,methods=["POST"]),
        Mount("/", StaticFiles(directory=ROOT/"dist",html=True,check_dir=False))], lifespan=lifespan)

    return local_guard(app,port)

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
             "Referrer-Policy":"no-referrer","Cross-Origin-Resource-Policy":"same-origin",
             "Content-Security-Policy":"default-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data: blob:; media-src 'self' blob:; frame-ancestors 'none'; object-src 'none'; base-uri 'none'; form-action 'self'"})
        return res
    app.add_middleware(BaseHTTPMiddleware,dispatch=local_only)
    return app


class Listener(uvicorn.Server):
    # Signal handling belongs to the group of loopback listeners.
    @contextlib.contextmanager
    def capture_signals(self):
        yield


async def closing():
    """The desktop app starts this service and holds its input open. When the app ends, so does the service."""
    if "--child" not in sys.argv:
        await asyncio.Event().wait()
    loop,ended=asyncio.get_running_loop(),asyncio.Event()
    def watch():
        while sys.stdin.buffer.read(1):pass
        with contextlib.suppress(RuntimeError):loop.call_soon_threadsafe(ended.set)
    threading.Thread(target=watch,daemon=True).start()
    await ended.wait()


async def serve():
    DATA.mkdir(parents=True,exist_ok=True)
    hub=Hub(DATA)
    if not hub.settings.agreed("direct"):Setup(hub).all_off()
    classroom=Rooms(hub)
    apps={PORT:web_app(hub,classroom=classroom)}
    if classroom.public_origin:
        apps[GUEST_PORT]=local_guard(guest_app(classroom,ROOT),GUEST_PORT,classroom.public_origin)
    servers,sockets=[],[]
    try:
        for port,app in apps.items():
            sock=socket.socket()
            sockets.append(sock)
            # Windows would let a second program share the port. This one must be the only listener.
            sock.setsockopt(socket.SOL_SOCKET,socket.SO_EXCLUSIVEADDRUSE,1)
            sock.bind(("127.0.0.1",port))
            servers.append(Listener(uvicorn.Config(app,host="127.0.0.1",port=port,proxy_headers=False,
                access_log=False,log_level="warning",log_config=None,timeout_graceful_shutdown=2)))
        jobs=[asyncio.create_task(s.serve(sockets=[sock])) for s,sock in zip(servers,sockets)]
        requested=asyncio.create_task(closing())
        done,_=await asyncio.wait([*jobs,requested],return_when=asyncio.FIRST_COMPLETED)
        for s in servers:s.should_exit=True
        await asyncio.gather(*jobs)
        if requested not in done:raise RuntimeError("An Agent Hub listener stopped unexpectedly")
    finally:
        await classroom.close()
        hub.close()
        for sock in sockets:sock.close()


if __name__=="__main__":
    HOME.mkdir(parents=True,exist_ok=True)
    logging.basicConfig(level=logging.WARNING,format="%(asctime)s %(levelname)s %(name)s %(message)s",
        **({"filename":HOME/"service.log","encoding":"utf-8"} if "--child" in sys.argv else {}))
    with contextlib.suppress(KeyboardInterrupt):asyncio.run(serve())
