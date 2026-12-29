"""The local web service. It listens on this computer only."""
import asyncio
import contextlib
import json
import logging
import sys
import threading

import attachments
import faces
from uploads import MissingUpload

from starlette.applications import Starlette
from starlette.responses import JSONResponse, Response, StreamingResponse
from starlette.routing import Route, Mount
from starlette.staticfiles import StaticFiles
from hub import AGENTS, Hub, check
from listening import Port, local_guard
from outside import Outside
from phone import SETUP
from rooms import Rooms
from settings import DATA, HOME, PORT, ROOT
from setup import Setup
from update_gate import UpdateGate

VERSION = "0.7.0"

def web_app(hub, port=PORT, classroom=None, outside=None, updates=None):
    from extension_host import ExtensionHost
    extensions=ExtensionHost(hub.folder)
    setup=Setup(hub,classroom,outside)
    if updates:updates.setup=setup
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
        state["outside"]=outside.states() if outside else {}
        # Older desktop tabs used nativeOrigin to add a badge to every imported
        # bubble. Keep provenance available only to the message details panel.
        for item in state["messages"]:
            if item.pop("nativeOrigin",False):item["localCopy"]=True
        return JSONResponse(state)

    async def search(req):
        return JSONResponse(hub.search(req.query_params.get("q","")))

    async def change(req):
        if req.path_params["action"] == "personal-import":
            import personal_history
            check(not req.scope.get("phone") and req.headers.get("origin") == "http://"+req.headers.get("host",""), "Desktop only")
            check(req.headers.get("content-type") == "application/octet-stream", "Invalid file")
            raw = bytearray()
            async for part in req.stream():
                check(len(raw)+len(part) <= personal_history.LIMIT, "單檔上限 32 MiB / Export too large")
                raw.extend(part)
            from urllib.parse import unquote
            return JSONResponse(await extensions.request(dict(op="previewHistory", site=req.headers.get("x-site"),
                label=unquote(req.headers.get("x-account-label", "")), _raw=bytes(raw))))
        check(req.headers.get("content-type","").split(";")[0]=="application/json","需要 JSON")
        extended = req.path_params["action"]=="extensions" and req.headers.get("x-desk-write")=="1"
        if extended:
            check(not req.scope.get("phone") and req.headers.get("origin")=="http://"+req.headers.get("host",""),"Desktop only")
        content = bytearray()
        async for chunk in req.stream():
            content += chunk
            check(len(content)<=(attachments.WIRE if req.path_params["action"]=="send" else 12000000 if extended else 420000 if req.path_params["action"]=="extensions" else 64000),"附件或訊息過長")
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
        if action=="setup":
            check(not req.scope.get("phone") or data.get("op") in SETUP,"這項設定請在電腦上改")
            return JSONResponse(await setup.action(data))
        if action=="extensions":
            check(not extended or data.get("op")=="saveDesk","Invalid desk action")
            check(not req.scope.get("phone") and req.headers.get("origin")=="http://"+req.headers.get("host",""),"Desktop only")
            return JSONResponse(await extensions.request(data))
        if action=="pages":return JSONResponse(await hub.own.pages.request(data))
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

    async def page(req):
        html,rules=await hub.own.pages.html(req.path_params["key"])
        return Response(html,media_type="text/html",headers={"Content-Security-Policy":rules})

    async def events(req):
        async def notices():
            version = -1
            while True:
                current=(hub.db.total_changes,hub.settings.version,setup.version,hub.own.pages.version,hub.direct.version,hub.mirror.version,
                         tuple(c.version for c in hub.companions.values()),
                         classroom.presence.version if isinstance(classroom,Rooms) else 0,outside.version if outside else 0)
                if version!=current:
                    version = current
                    yield f"data: {hub.db.total_changes}\n\n"
                await asyncio.sleep(0.7)
        return StreamingResponse(notices(),media_type="text/event-stream")

    async def tick():
        while True:
            try:
                if updates:
                    updates.observe()
                    if updates.held:
                        await asyncio.sleep(1)
                        continue
                hub.direct.tick()
                hub.uploads.expire()
                await hub.own.rest()
                hub.own.pages.look()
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
            await hub.own.stop()

    app = Starlette(routes=[
        Route("/health", lambda r: JSONResponse({"service":"agent-hub","version":VERSION})),
        Route("/events",events), Route("/face/{who}",face), Route("/face/dot/{look}",face), Route("/page/{key}",page),
        Route("/hub/community",community.__call__,methods=["POST"]),
        Route("/hub/state",get_state), Route("/hub/find",search),
        *([Route("/hub/class",classroom.endpoint,methods=["POST"])] if classroom else []),
        Route("/hub/uploads",hub.uploads.endpoint,methods=["POST"]),
        Route("/hub/{action}",change,methods=["POST"]),
        Mount("/", StaticFiles(directory=ROOT/"dist",html=True,check_dir=False))], lifespan=lifespan)

    guarded=local_guard(app,port)
    return updates.wrap(guarded) if updates else guarded

async def closing(updates=None):
    """The desktop app starts this service and holds its input open. When the app ends, so does the service."""
    if "--child" not in sys.argv:
        await asyncio.Event().wait()
    loop,ended=asyncio.get_running_loop(),asyncio.Event()
    def watch():
        try:
            while line:=sys.stdin.buffer.readline(96):
                if updates:
                    loop.call_soon_threadsafe(updates.control,line.strip().decode("ascii","replace"))
        finally:
            with contextlib.suppress(RuntimeError):loop.call_soon_threadsafe(ended.set)
    threading.Thread(target=watch,daemon=True).start()
    await ended.wait()


async def serve():
    DATA.mkdir(parents=True,exist_ok=True)
    hub=Hub(DATA)
    if not hub.settings.agreed("direct"):Setup(hub).all_off()
    classroom=Rooms(hub)
    outside=Outside(hub,classroom)
    updates=UpdateGate(hub,classroom,outside) if "--child" in sys.argv else None
    outside.update_gate=updates
    outside.app=web_app(hub,classroom=classroom,outside=outside,updates=updates)
    door=None
    try:
        door=Port(outside.app,PORT,"auto")
        opening=asyncio.create_task(outside.start())
        requested=asyncio.create_task(closing(updates))
        done,_=await asyncio.wait([door.task,requested],return_when=asyncio.FIRST_COMPLETED)
        opening.cancel()
        await asyncio.gather(opening,return_exceptions=True)
        if requested not in done:raise RuntimeError("The NovaHub listener stopped unexpectedly")
    finally:
        await outside.stop()
        if door:await door.close()
        await classroom.close()
        hub.close()


if __name__=="__main__":
    HOME.mkdir(parents=True,exist_ok=True)
    logging.basicConfig(level=logging.WARNING,format="%(asctime)s %(levelname)s %(name)s %(message)s",
        **({"filename":HOME/"service.log","encoding":"utf-8"} if "--child" in sys.argv else {}))
    with contextlib.suppress(KeyboardInterrupt):asyncio.run(serve())
