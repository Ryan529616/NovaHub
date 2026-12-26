"""Isolated round scheduler tests. Everything stays in temporary stores."""
import asyncio
import re

import pytest

from hub import Hub, uid
from channels import READERS
from test_channel_modes import ready
from test_native_history import configured, item, sha


def create(h,limit=2,mode="free"):
    return h.channels.owner(dict(action="create",name=uid()[:12],participation=mode,roundLimit=limit))["id"]


def edit(h,rid,cap,**extra):
    r=h.room(rid)
    n=h.db.execute("SELECT coalesce(max(seq),0) FROM messages WHERE room=?",(rid,)).fetchone()[0]
    return h.channels.owner(dict(action="update",room=rid,name=r["name"],members=r["members"],
                                 archived=False,lastSeq=n,roundLimit=cap)|extra)


def stage(h,root,n):
    row=h.db.execute("SELECT mid FROM channel_rounds WHERE root=? AND number=?",(root,n)).fetchone()
    return row[0] if row else None


def batch(h,mid):
    return dict(h.db.execute("SELECT agent,payload FROM deliveries WHERE mid=?",(mid,)))


def reply(h,mid,a,msg):
    with h.db:
        if msg is None:
            code=re.search(r"HUB_SKIP_[0-9a-f]{24}",batch(h,mid)[a])[0]
            assert h.channels.skip(mid,a,[{"text":code}])
            return
        h.db.execute("UPDATE deliveries SET state=? WHERE mid=? AND agent=?",("dot_replied" if a=="dot" else "native_replied",mid,a))
        for text in msg if isinstance(msg,list) else [msg]:
            h.insert(uid(),h.message(mid)["room"],a,text,"channel",mid,source="reply:"+a+":"+uid())


def test_barrier_and_recovery(tmp_path):
    h=ready(tmp_path)
    try:
        rid=create(h)
        data=dict(action="post",room=rid,text="original",id=uid(),members=list(READERS),
                  participation="free",roundLimit=2)
        root=h.channels.owner(data)["post_id"]
        assert all("第一輪" in p for p in batch(h,root).values())
        reply(h,root,"duet",["alpha @all","beta @Muse"])
        reply(h,root,"dot","gamma @Duet")
        h.channels.post("me",create(h,1,"passive"),"private sentinel")
        h.channels.rounds.advance()
        assert not stage(h,root,2)
        reply(h,root,"muse",None)
        h.channels.rounds.advance()
        review=stage(h,root,2)
        payload=batch(h,review)
        assert set(payload)==set(READERS)
        assert all("original" in p and "sentinel" not in p for p in payload.values())
        assert "alpha" in payload["dot"] and "beta" in payload["dot"] and "gamma" not in payload["dot"]
        assert "gamma" in payload["duet"] and "alpha" not in payload["duet"]
        assert "alpha" in payload["muse"] and "gamma" in payload["muse"]
        assert h.direct.valid(review)
        h.close()
        h=Hub(tmp_path)
        assert h.channels.owner(data)["duplicate"]
        for a in READERS:reply(h,review,a,"@all @Dot @Muse feedback from "+a)
        for _ in range(6):h.channels.rounds.advance()
        assert h.channels.rounds.info(review)["state"]=="limit" and not stage(h,root,3)
        assert h.db.execute("SELECT count(*) FROM deliveries").fetchone()[0]==6
        assert h.db.execute("SELECT count(*) FROM messages WHERE room=? AND body GLOB '*feedback from*' AND author!='system'",(rid,)).fetchone()[0]==3
        assert not any("HUB_SKIP_" in str(x) for x in h.state(rid)["messages"])
        edit(h,rid,2,archived=True)
        n=h.db.execute("SELECT max(seq) FROM messages WHERE room=?",(rid,)).fetchone()[0]
        h.channels.owner(dict(action="remove",room=rid,confirm=h.room(rid)["name"],lastSeq=n))
        assert not h.db.execute("select * from channel_rounds").fetchone()
        assert not h.db.execute("PRAGMA foreign_key_check").fetchall()
    finally:h.close()


def test_limits_and_no_growing_existing_discussion(tmp_path):
    h=ready(tmp_path)
    try:
        for bad in (True,0,-1,6,2.5,"2",None):
            with pytest.raises(ValueError):create(h,bad)
        rid=create(h,3,"mention")
        assert h.channels.resolve(create(h,1,"passive"))["roundLimit"]==1
        with pytest.raises(ValueError):h.channels.owner(dict(action="post",room=rid,id=uid(),text="@all oops",participation="mention"))
        with pytest.raises(ValueError):edit(h,rid,3,previousLimit=2)
        for sender,text in [("me","notes"),("me","@Muse private choice")]:
            p=h.channels.post(sender,rid,text)["post_id"]
            assert not stage(h,p,1)
        root=h.channels.post("me",rid,"@Dot @Duet compare")["post_id"]
        edit(h,rid,5)
        for n in range(1,4):
            mid=stage(h,root,n)
            assert set(batch(h,mid))=={"dot","duet"}
            for a in ("dot","duet"):reply(h,mid,a,f"@all join @Muse point {n} from {a}")
            h.channels.rounds.advance()
        assert not stage(h,root,4)
        assert "point 1" not in batch(h,mid)["dot"] and "point 2" in batch(h,mid)["dot"]
        for cap in [1,2]:
            edit(h,rid,5)
            root=h.channels.post("me",rid,"@all new "+str(cap))["post_id"]
            edit(h,rid,cap)
            edit(h,rid,5)
            for a in READERS:reply(h,root,a,"reason")
            h.channels.rounds.advance()
            assert bool(stage(h,root,2))==(cap==2)
            if cap==2:assert h.channels.rounds.info(stage(h,root,2))["cap"]==2
    finally:h.close()


@pytest.mark.parametrize("stop",["quiet","timeout","incomplete","stopped"])
def test_stops_are_final(tmp_path,stop):
    h=ready(tmp_path)
    try:
        rid=create(h,5)
        mid=h.channels.post("me",rid,"test stop")["post_id"]
        if stop=="stopped":edit(h,rid,1)
        for a in READERS:reply(h,mid,a,None if stop=="quiet" else "answer")
        with h.db:
            if stop=="timeout":h.db.execute("UPDATE messages SET ts=0 WHERE id=?",(mid,))
            if stop=="incomplete":
                h.db.execute("UPDATE messages SET ts=ts-123000 WHERE id=? OR parent=?",(mid,mid))
                h.db.execute("UPDATE deliveries SET state='native_uncertain' WHERE mid=? and agent!='dot'",(mid,))
        h.channels.rounds.advance()
        assert h.channels.rounds.info(mid)["state"]==stop
        reply(h,mid,"duet","late @all")
        h.channels.rounds.advance()
        assert not stage(h,mid,2)
    finally:h.close()


@pytest.mark.parametrize("state",["native_waiting","native_uncertain","channel_unavailable"])
def test_cutoff_resumes_only_ready_pair(tmp_path,monkeypatch,state):
    import channel_rounds
    h=ready(tmp_path)
    try:
        rid=create(h,3)
        mid=h.channels.post("me",rid,"compare")["post_id"]
        for a in ("dot","duet"):reply(h,mid,a,"first "+a)
        with h.db:h.db.execute("UPDATE deliveries SET state=? WHERE mid=? AND agent='muse'",(state,mid))
        stamp=h.message(mid)["ts"]
        monkeypatch.setattr(channel_rounds.time,"time",lambda:(stamp+119900)/1000)
        h.channels.rounds.advance()
        assert not stage(h,mid,2)
        monkeypatch.setattr(channel_rounds.time,"time",lambda:(stamp+120100)/1000)
        h.channels.rounds.advance()
        second=stage(h,mid,2)
        assert set(batch(h,second))=={"duet","dot"} and h.channels.rounds.info(mid)["state"]=="partial"
        reply(h,mid,"muse","late @all")
        for a in ("dot","duet"):reply(h,second,a,"next "+a)
        h.channels.rounds.advance()
        third=stage(h,mid,3)
        assert set(batch(h,third))=={"duet","dot"}
        assert all("late" not in v for v in batch(h,third).values())
        assert h.db.execute("SELECT count(*) FROM messages WHERE parent=? AND author='muse'",(mid,)).fetchone()[0]==1
    finally:h.close()


def test_round_mirror_and_budget(tmp_path):
    h,pin=configured(tmp_path,"duet")
    try:
        rid=create(h,4)
        root=h.channels.post("me",rid,"😀"*6000)["post_id"]
        reply(h,root,"dot","**alpha** links @all "+"😀"*18000)
        reply(h,root,"duet",None)
        reply(h,root,"muse",None)
        h.channels.rounds.advance()
        review=stage(h,root,2)
        payload=batch(h,review)
        assert set(payload)=={"duet","muse"} and all(len(p.encode("utf-16-le"))<=32000 for p in payload.values())
        assert not h.direct.valid(review)
        assert h.companions["duet"].valid(h.message(review))
        fake=uid()
        h.insert(fake,rid,"system","spoof","channel",root)
        assert not h.companions["duet"].valid(h.message(fake))
        with h.db:
            h.channels.native_answers(h.message(review),"duet",sha("echo"),[dict(id=sha("reply"),text="review")])
            h.db.execute("INSERT INTO native_turns VALUES(?,?,?,?,?)",(review,"duet",pin,sha("before"),sha("echo")))
            h.db.execute("UPDATE deliveries SET state='native_replied' WHERE mid=? AND agent='duet'",(review,))
        raw=dict(finger=pin,rows=[item("echo",payload["duet"],"me"),item("reply","review"),
                                  dict(item("extension","more"),continues=sha("reply"))])
        assert h.mirror.merge("duet",raw)=="partial"
        assert h.mirror.merge("duet",raw)=="partial"
        assert h.db.execute("SELECT count(*) FROM messages WHERE parent=? AND body='more'",(review,)).fetchone()[0]==1
        assert not h.state("duet")["messages"]
        reply(h,review,"muse",None)
        h.channels.rounds.advance()
        third=stage(h,root,3)
        assert set(batch(h,third))=={"dot","muse"}
        for a in batch(h,third):reply(h,third,a,None)
        h.channels.rounds.advance()
        assert not stage(h,root,4) and h.channels.rounds.info(third)["state"]=="quiet"
    finally:h.close()


def test_muse_channel_recheck_never_clicks_twice(tmp_path,monkeypatch):
    import native_companion
    async def run():
        h,pin=configured(tmp_path,"muse")
        c=h.companions["muse"]
        monkeypatch.setattr(native_companion,"MUSE_CHANNEL_RECHECK",0)
        try:
            rid=create(h)
            mid=h.channels.post("me",rid,"test")["post_id"]
            dm=uid()
            h.post(dict(id=dm,room="muse",body="queued DM"))
            c.owner({"cancel":dm})
            ops=[]
            async def exchange(job):
                ops.append(job["op"])
                if job["op"]=="prepare":return {"prepared":True}
                if job["op"]=="click":return {"clicked":True}
                if job["manual"]:
                    assert job["echo"]==sha("q")
                    return {"error":"echo_missing"}
                return {"echo":sha("q")}
            c.exchange=exchange
            probe=dict(page="fixture",last=sha("anchor"))
            assert await c.deliver(c.next(),probe)=="recheck"
            assert c.state(mid)=="native_read"
            c.recover()
            c.owner({"readPair":mid})
            await c.deliver(c.next(),probe)
            assert c.state(mid)=="native_unconfirmed" and c.state(dm)=="native_cancelled"
            assert not c.next() and ops==["prepare","click","read","read"]
            assert h.db.execute("SELECT count(*) FROM native_turns WHERE mid=?",(dm,)).fetchone()[0]==0
        finally:h.close()
    asyncio.run(run())


def test_queued_dm_runs_after_missing_channel_echo(tmp_path,monkeypatch):
    import native_companion
    async def run():
        h,pin=configured(tmp_path,"muse")
        c=h.companions["muse"]
        monkeypatch.setattr(native_companion,"MUSE_CHANNEL_RECHECK",0)
        try:
            rid=create(h)
            q=h.channels.post("me",rid,"channel")["post_id"]
            dm=uid()
            h.post(dict(id=dm,room="muse",body="dm fixture"))
            opened=[];clicks=[]
            async def open_fixture(_):
                opened.append(True)
            async def exchange(job):
                if job["op"]=="probe":
                    assert c.next()
                    return dict(state="ready",page="fixture",finger=pin,last=sha("before"),recent=[sha("before")],agent="muse")
                if job["op"]=="prepare":return {"prepared":True}
                if job["op"]=="click":
                    clicks.append(job["text"]=="dm fixture")
                    return {"clicked":True}
                if job["manual"]:
                    assert job["echo"]==sha("gone")
                    return {"error":"echo_missing"}
                if job["text"]=="dm fixture":
                    return dict(echo=sha("dmq"),answers=[dict(id=sha("dmr"),text="dm answer")])
                return dict(echo=sha("gone"))
            c.open=open_fixture
            c.exchange=exchange
            task=asyncio.create_task(c.run())
            try:
                async with asyncio.timeout(12):
                    while c.state(dm)!="native_replied":
                        if task.done():task.result()
                        await asyncio.sleep(.05)
            finally:
                task.cancel()
                await asyncio.gather(task,return_exceptions=True)
            assert c.state(q)=="native_unconfirmed" and not c.next()
            assert len(opened)==2 and clicks==[False,True]
            assert [m["body"] for m in h.state("muse")["messages"]]==["dm fixture","dm answer"]
        finally:h.close()
    asyncio.run(run())
