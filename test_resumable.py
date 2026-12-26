"""In-process guest and owner routes. No live contacts, tickets or network calls."""
import asyncio
from unittest.mock import patch

import testweb as httpx

from hub import Hub, ROOT, uid
from rooms import Rooms, guest_app, GUEST_PORT
from server import local_guard, web_app
from test_rooms import Engine
from uploads import MIN, MAX, sha
import attachments

ORIGIN="https://fixture.example.org"
PATH="/hub/uploads"


def meta(raw,name="test.txt"):
    return dict(name=name,size=len(raw),sha256=sha(raw))


def chunk(batch,raw,offset=0,idx=0,checksum=None):
    return dict(content=raw,headers={"content-type":"application/octet-stream","x-upload-id":batch,
                "x-file-index":str(idx),"x-file-offset":str(offset),"x-chunk-sha256":checksum or sha(raw)})


def browser(app,base,token=None):
    headers={"origin":base,"x-agent-hub":"1"}
    if token:headers["authorization"]="Bearer "+token
    return httpx.AsyncClient(transport=httpx.ASGITransport(app=app),base_url=base,headers=headers)


def test_uploads(tmp_path):
    asyncio.run(guest_flow(tmp_path))


async def guest_flow(tmp):
    h=Hub(tmp)
    rooms=Rooms(h,Engine)
    rooms.public_origin=ORIGIN
    r=await rooms.edit(dict(name="test",policy={"codex":[]},capacity=2))
    rid=r["id"]
    async def join(room,name):
        return (await rooms.join(room["links"][0]["link"].split("#")[1],name))["ticket"]
    first=await join(r,"First")
    second=await join(r,"Second")
    other=await join(await rooms.edit(dict(name="other",policy={},capacity=1)),"Other")
    await rooms.action(dict(action="visitorSettings",room=rid,rev=rooms.config(rid)["rev"],id=rooms.auth(first)["id"],grants={"codex":"ask"}))
    mid=uid()
    f=b"a"*MIN+b"b"*(MIN+5)
    g="筆記".encode()
    init=dict(op="begin",id=mid,files=[meta(f),meta(g,"第二份.txt")])
    gate=local_guard(guest_app(rooms,ROOT),GUEST_PORT,ORIGIN)
    async with browser(gate,ORIGIN,first) as a, browser(gate,ORIGIN,second) as b, browser(gate,ORIGIN,other) as c, browser(gate,ORIGIN) as anon:
        assert (await anon.post(PATH,json=init)).status_code==403
        assert (await a.post(PATH,json={**init,"room":rid})).status_code==400
        assert (await a.post(PATH,json=init,headers={"Origin":"https://unauthorized.invalid"})).status_code==403
        info=(await a.post(PATH,json=init)).json()
        batch=info["batch"]
        assert info["offsets"]==[0,0]
        for stranger in (b,c):
            assert (await stranger.post(PATH,**chunk(batch,f[:MIN]))).status_code==404
            assert (await stranger.post(PATH,json=dict(op="cancel",batch=batch))).status_code==404
            assert (await stranger.post("/hub/class",json=dict(action="send",id=mid,upload=batch,body="",
                 rev=rooms.config(rooms.auth(first if stranger is b else other)["room"])["rev"]))).status_code==404
        assert (await a.post(PATH,**chunk(batch,f[MIN:],MIN))).json()["offset"]==0
        assert (await a.post(PATH,**chunk(batch,f[:MIN],checksum="0"*64))).status_code==400
        assert (await a.post(PATH,**chunk(batch,b"a"*(MAX+1)))).status_code==400
        for _ in range(2):
            assert (await a.post(PATH,**chunk(batch,f[:MIN]))).json()=={"offset":MIN}
        assert (await a.post(PATH,**chunk(batch,b"z"*MIN))).status_code==400
        assert (await a.post(PATH,json=dict(init,files=[meta(g)]))).status_code==400
        assert (await a.post(PATH,**chunk(batch,g,idx=1))).json()["offset"]==len(g)
        send=dict(action="send",rev=rooms.config(rid)["rev"],id=mid,body="@Codex 讀一下",upload=batch)
        assert (await a.post("/hub/class",json=send)).status_code==400
        assert not h.db.execute("SELECT 1 FROM messages").fetchone()
        assert not h.db.execute("SELECT 1 FROM deliveries").fetchone()
    await rooms.close()
    h.close()
    # Persisted chunk offsets must survive a server restart.
    h=Hub(tmp); rooms=Rooms(h,Engine);rooms.public_origin=ORIGIN
    gate=local_guard(guest_app(rooms,ROOT),GUEST_PORT,ORIGIN)
    async with browser(gate,ORIGIN,first) as a, browser(gate,ORIGIN,second) as b, browser(gate,ORIGIN,other) as c:
        resumed=(await a.post(PATH,json=init)).json()
        assert resumed["offsets"]==[MIN,len(g)] and resumed["batch"]==batch
        assert (await a.post(PATH,**chunk(batch,f[MIN:],MIN))).json()["offset"]==len(f)
        assert (await a.post("/hub/class",json=dict(send,files=[]))).status_code==400
        assert (await a.post("/hub/class",json=dict(send,id=uid()))).status_code==400
        assert (await a.post("/hub/class",json=dict(send,rev=-1))).status_code==400
        assert not h.db.execute("SELECT 1 FROM messages").fetchone()
        complete=await a.post("/hub/class",json=send)
        assert complete.status_code==200,complete.text
        entry=complete.json()["messages"][-1]
        assert entry["pending"]==["Codex"] and len(entry["files"])==2
        assert not h.uploads.db.execute("select 1 from parts").fetchone()
        assert (await a.post(PATH,json=init)).json()=={"posted":True}
        assert (await a.post("/hub/class",json=send)).status_code==404
        assert (await a.post(PATH,**chunk(batch,g,idx=1))).status_code==404
        assert h.db.execute("select count(*) from messages").fetchone()[0]==1
        assert h.db.execute("select count(*) from deliveries").fetchone()[0]==1
        for i,bytes_ in enumerate((f,g)):
            data={"action":"file","id":entry["files"][i]["id"]}
            assert (await b.post("/hub/class",json=data)).content==bytes_
            assert (await c.post("/hub/class",json=data)).status_code==403
        # Revoked visitors cannot resume even with an existing batch capability.
        fresh=(await a.post(PATH,json=dict(init,id=uid()))).json()["batch"]
        with h.db:h.db.execute("update visitors set phase='removed' where id=?",(rooms.auth(first)["id"],))
        assert (await a.post(PATH,**chunk(fresh,f[:MIN]))).status_code==403
    await rooms.close();h.close()


def test_owner_integrity_cancel_and_expiry(tmp_path):
    asyncio.run(owner_flow(tmp_path))


async def owner_flow(tmp):
    h=Hub(tmp);h.channels._create("channel-research","研究頻道","")
    r=Rooms(h,Engine)
    host=web_app(h,classroom=r)
    async with browser(host,"http://127.0.0.1:8780") as c:
        c.headers["X-Upload-Room"]="sandbox"
        src=b"hello world"
        first=dict(op="begin",files=[meta(src)],id=uid())
        for files in [[],[meta(b"")],[meta(src,"../test.txt")],[meta(src,"file.exe")],
                      [meta(src)]*4,[dict(meta(src),size=6000000)]*2]:
            assert (await c.post(PATH,json=dict(first,files=files))).status_code==400
        assert (await c.post(PATH,json=first,headers={"X-Upload-Room":"channel-research"})).status_code==400
        b=(await c.post(PATH,json=first)).json()["batch"]
        assert (await c.post(PATH,**chunk(b,b"X"*len(src)))).status_code==200
        msg=dict(room="sandbox",body="note",id=first["id"],upload=b)
        assert (await c.post("/hub/send",json=msg)).status_code==400
        assert (await c.post(PATH,json=first)).json()["offsets"]==[0]
        assert (await c.post(PATH,**chunk(b,src))).status_code==200
        assert (await c.post("/hub/send",json=dict(msg,room="dot"))).status_code==404
        assert (await c.post(PATH,json={"op":"cancel","batch":b})).status_code==200
        assert (await c.post("/hub/send",json=msg)).status_code==404
        b2=(await c.post(PATH,json=first)).json()["batch"]
        assert b!=b2
        assert (await c.post(PATH,**chunk(b,src))).status_code==404
        await c.post(PATH,**chunk(b2,src))
        h.uploads.db.execute("update batches set expires=0");h.uploads.db.commit()
        h.uploads.next_gc=0
        h.uploads.expire()
        assert not h.uploads.db.execute("select 1 from parts").fetchone()
        assert not h.db.execute("select 1 from messages").fetchone()
        b3=(await c.post(PATH,json=first)).json()["batch"]
        await c.post(PATH,**chunk(b3,src))
        async def stop_mid_parse(*a,**kw):
            h.uploads.drop(b3)
        with patch.object(attachments,'prepare',stop_mid_parse):
            assert (await c.post("/hub/send",json=dict(msg,upload=b3))).status_code==404
        assert not h.db.execute("select 1 from messages").fetchone()
        b4=(await c.post(PATH,json=first)).json()["batch"]
        await c.post(PATH,**chunk(b4,src))
        with patch.object(h,"sync",return_value=None):
            assert (await c.post("/hub/send",json=dict(msg,upload=b4))).status_code==200
        assert (await c.post(PATH,json=first)).json()=={"posted":True}
        assert h.db.execute("select content from attachments").fetchone()[0]==src
        assert not h.uploads.db.execute("select 1 from batches").fetchone()
    await r.close();h.close()


def test_private_staging_limits(tmp_path):
    h=Hub(tmp_path)
    store=h.uploads
    try:
        spec=[meta(b"x")]
        for _ in range(6):
            store.begin("lounge","me",uid(),spec)
        try:
            store.begin("lounge","me",uid(),spec)
        except ValueError:
            pass
        else:
            raise AssertionError("per-actor cap")
        with patch("uploads.CAP",6):
            try:
                store.begin("lounge","guest2",uid(),spec)
            except ValueError:
                pass
            else:
                raise AssertionError("global cap")
        assert not h.db.execute("select 1 from attachments").fetchone()
        assert not h.db.execute("select 1 from deliveries").fetchone()
    finally:
        h.close()
