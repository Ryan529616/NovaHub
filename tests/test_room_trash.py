"""Only disposable Hub databases, no production messages or external services."""
import asyncio
import pytest
from hub import Hub,uid,ROOT
from rooms import Rooms,guest_app,GUEST_PORT
from server import web_app,local_guard
from test_resumable import browser,ORIGIN,meta
from test_uploads import item
from test_rooms import Engine,finish
from uploads import sha
from room_trash import listings

def build(folder):
    h=Hub(folder)
    r=Rooms(h,Engine);r.public_origin=ORIGIN
    return h,r

def target(r,rid):
    return {"id":rid,"rev":r.config(rid)["rev"]}

def packet(r,op,*ids):
    result={"action":op,"rooms":[target(r,rid) for rid in ids]}
    if op=="trashRooms":
        for row in result['rooms']:
            row["lastSeq"],row["messageCount"],row["fileCount"]=r.db.execute("SELECT coalesce(max(seq),0),count(*),(SELECT count(*) FROM attachments WHERE scope=?) FROM messages WHERE room=?",(row["id"],row["id"])).fetchone()
    if op=="purgeRoom":
        entry=next(t for t in listings(r.db) if t["id"]==ids[0])
        result["confirm"]={k:entry[k] for k in ("id","name","deletedAt","lastSeq")}
    return result

async def setup(r):
    a,b=[await r.edit(dict(name="同名課堂",policy={"codex":[],"dot":[]},capacity=3)) for i in range(2)]
    return a["id"],b["id"],a["links"][0]["link"].split("#")[1]

def test_owner_only_and_restore(tmp_path):
    async def run():
        h,r=build(tmp_path)
        a,b,token=await setup(r)
        ticket=(await r.join(token,"person"))["ticket"]
        visitor=local_guard(guest_app(r,ROOT),GUEST_PORT,ORIGIN)
        async with browser(web_app(h,classroom=r),"http://127.0.0.1:8780") as owner,browser(visitor,ORIGIN,ticket) as guest:
            async def request(c,data,status=200):
                res=await c.post("/hub/class",json=data)
                assert res.status_code==status,res.text[:150]
                return res.json()
            mid=uid()
            await request(owner,dict(action="send",room=a,id=mid,rev=r.config(a)["rev"],body="retained-keyword",
                                     files=[item("tiny.txt",b"retained bytes")]))
            fid=r.db.execute("select id from attachments where ref=?",(mid,)).fetchone()[0]
            await request(guest,dict(action="send",body="@Codex pending",requests={"codex":{"calc":True}},id=uid(),rev=r.config(a)["rev"]))
            for op in ("trashRooms","restoreRooms","purgeRoom"):
                await request(guest,dict(action=op,rooms=[target(r,a)]),403)
            req=packet(r,"trashRooms",a)
            await request(owner,req)
            assert h.state(a)["messages"]==[] and not h.search("retained-keyword")
            st=(await owner.get("/hub/state",params={"room":a})).json()
            assert [t["id"] for t in st["trash"]]==[a] and not any(x["id"]==a for x in st["rooms"])
            assert st["trash"][0]["fileCount"]==1 and st["trash"][0]["messageCount"]==2
            assert h.room(b)["archived"]==0
            assert (await owner.post("/hub/file",json=dict(room=a,id=fid))).status_code==400
            assert not r.active(a) and not r.links(a)
            await request(guest,{"action":"state"},403)
            await request(owner,req,400)
            await request(owner,dict(action="edit",room=a,name="cannot",rev=r.config(a)["rev"],policy={}),400)
            await request(owner,dict(action="send",room=a,rev=r.config(a)["rev"],id=uid(),body="no"),400)
            await request(owner,packet(r,"restoreRooms",a))
            assert r.config(a)["policy"]=={"codex":[],"dot":[]} and h.search("retained-keyword")[0]["id"]==mid
            assert (await owner.post("/hub/file",json=dict(room=a,id=fid))).content==b"retained bytes"
            assert r.db.execute("select state from deliveries where agent='codex'").fetchone()[0]=="declined"
            with pytest.raises(PermissionError):r.auth(ticket)
            with pytest.raises(PermissionError):await r.join(token,"again")
            assert not r.jobs
        await r.close();h.close()
    asyncio.run(run())

def test_stale_or_busy_batch_all_or_nothing(tmp_path):
    async def run():
        h,r=build(tmp_path)
        a,b,_=await setup(r);h.channels._create("channel-research","研究頻道","")
        for bad in ("dot","muse","duet","sandbox","channel-research","no-room"):
            with pytest.raises(ValueError):
                await r.action(dict(action="trashRooms",rooms=[target(r,a),dict(id=bad,rev=1)]))
        bad=packet(r,"trashRooms",a,b);bad["rooms"][1]["rev"]+=1
        for job in [bad,packet(r,"trashRooms",a,a),dict(action="trashRooms",rooms=[]),
                    packet(r,"restoreRooms",a),dict(action="purgeRoom",rooms=[target(r,a)],confirm={})]:
            with pytest.raises(ValueError):await r.action(job)
        r.jobs[b,"fake","codex"]=asyncio.current_task()
        with pytest.raises(ValueError):await r.action(packet(r,"trashRooms",a,b))
        r.jobs.clear()
        assert not listings(r.db) and not h.room(a)["archived"]
        await r.edit(dict(name="同名課堂",room=b,rev=r.config(b)["rev"],policy={"codex":[],"dot":[]},archived=True))
        await r.action(packet(r,"trashRooms",a,b))
        assert len(listings(r.db))==2
        await r.close();h.close()
        h,r=build(tmp_path)
        assert len(listings(r.db))==2
        await r.action(packet(r,"restoreRooms",a,b))
        assert not h.room(a)["archived"] and h.room(b)["archived"] and not listings(r.db)
        await r.close();h.close()
    asyncio.run(run())

def test_hard_delete_scoped_and_confirmed(tmp_path):
    async def run():
        h,r=build(tmp_path)
        a,b,token=await setup(r)
        guest=r.auth((await r.join(token,"person"))["ticket"])
        await r.action(dict(action="visitorSettings",room=a,rev=r.config(a)["rev"],id=guest["id"],grants={"codex":"ask"}))
        await r.action(dict(action="capability",room=a,rev=r.config(a)["rev"],agent="codex",cap="calc",setting="deny"))
        for rid in (a,b):
            mid=uid()
            await r.action(dict(action="send",room=rid,id=mid,rev=r.config(rid)["rev"],body="@Codex test"))
            await finish(r)
            raw=b"pending"
            batch=h.uploads.begin(rid,"me",uid(),[meta(raw)])["batch"]
            h.uploads.append(rid,"me",batch,0,0,sha(raw),raw)
            with r.db:
                r.db.execute("INSERT INTO attachments VALUES(?,?,?,?,?,?,?,?,?)",(uid(),rid,mid,"a.txt","text/plain",3,sha(b"abc"),"abc",b"abc"))
                if rid==a:
                    r.db.execute("INSERT INTO room_reads VALUES(?,?,1)",(mid,guest["id"]))
                    r.db.execute("INSERT INTO dot_direct_turns VALUES(?,?,?, ?,NULL,?,0)",(mid,uid(),uid(),"a",0))
                    r.db.execute("INSERT INTO turn_requests VALUES(?,?,?,?,NULL)",(mid,"codex","{}","review"))
        await r.action(packet(r,"trashRooms",a,b))
        req=packet(r,"purgeRoom",a)
        for d in (dict(req,confirm={}),dict(req,confirm=dict(req["confirm"],name="錯誤")),packet(r,"purgeRoom",a,b)):
            with pytest.raises(ValueError):await r.action(d)
        with r.db:h.insert(uid(),a,"dot","late","group")
        with pytest.raises(ValueError):await r.action(req)
        req=packet(r,"purgeRoom",a)
        # Force a final step failure and verify both databases roll back.
        r.db.execute("CREATE TRIGGER fail BEFORE DELETE ON rooms BEGIN SELECT RAISE(ABORT,'stop'); END")
        with pytest.raises(ValueError):await r.action(req)
        assert h.uploads.db.execute("select count(*) from parts").fetchone()[0]==2
        assert len(listings(r.db))==2
        r.db.execute("DROP TRIGGER fail")
        await r.action(req)
        with pytest.raises(ValueError):await r.action(req)
        assert [x["id"] for x in listings(r.db)]==[b]
        assert not r.db.execute("PRAGMA foreign_key_check").fetchall()
        assert r.db.execute("select count(*) from messages where room=?",(b,)).fetchone()[0]==2
        assert not r.db.execute("select 1 from rooms where id=?",(a,)).fetchone()
        assert not r.db.execute("select 1 from attachments where scope=?",(a,)).fetchone()
        assert r.db.execute("select count(*) from attachments where scope=?",(b,)).fetchone()[0]==1
        assert [row[0] for row in h.uploads.db.execute("select room from batches")]==[b]
        assert h.uploads.db.execute("select count(*) from parts").fetchone()[0]==1
        await r.close();h.close()
    asyncio.run(run())

def test_default_room_does_not_reappear(tmp_path):
    async def run():
        h,r=build(tmp_path)
        await r.action(packet(r,"trashRooms","lounge"))
        await r.action(packet(r,"purgeRoom","lounge"))
        await r.close();h.close()
        h,r=build(tmp_path)
        assert "lounge" not in [x["id"] for x in h.state("lounge")["rooms"]]
        assert h.state("lounge")["messages"]==[]
        assert h.room("sandbox")["kind"]=="demo"
        await r.close();h.close()
    asyncio.run(run())
