"""Temporary databases and synthetic page events only."""
import asyncio
import re

import testweb as httpx
import pytest
from hub import Hub, uid
from channels import READERS
from rooms import Rooms
from server import web_app
from test_native_history import configured, turn, item, sha

RESEARCH="channel-research"
def extra(h):h.channels._create(RESEARCH,"研究頻道","")


def change(h,rid,mode,members=READERS,archived=False):
    last=h.db.execute("SELECT coalesce(max(seq),0) FROM messages WHERE room=?",(rid,)).fetchone()[0]
    return h.channels.owner(dict(action="update",room=rid,name=h.room(rid)["name"],members=list(members),
                       lastSeq=last,participation=mode,archived=archived))


def test_modes_and_no_replay(tmp_path):
    h=ready(tmp_path)
    c=h.channels
    assert not c.available()  # nothing is there until the owner makes one
    extra(h)
    try:
        assert c.resolve(RESEARCH)["participation"]=="passive"
        assert not c.post("me",RESEARCH,"@Dot 只存")["notified"]
        rid=c.owner(dict(action="create",name="box",participation="free"))["id"]
        change(h,RESEARCH,"mention")
        assert not c.post("me",RESEARCH,"name@dot.com")["notified"]
        assert c.post("me",RESEARCH,"@dOT ＠Dot @Duet")["notified"]==["dot","duet"]
        assert c.post("me",RESEARCH,"＠ALL 都來")["notified"]==list(READERS)
        with pytest.raises(ValueError):change(h,rid,"infinite")
        with pytest.raises(ValueError):c.post("me",rid,"@dot2 拼錯")
        assert c.post("me",rid,"@Muse hello")["notified"]==["muse"]
        data=dict(action="post",room=rid,id=uid(),text="意見",participation="free",members=list(READERS))
        first=c.owner(data)
        assert first["notified"]==list(READERS)
        assert c.owner(data)["duplicate"]
        with pytest.raises(ValueError):c.owner(dict(data,text="change"))
        with pytest.raises(ValueError):c.owner(dict(data,id=uid(),participation="passive"))
        change(h,rid,"all")
        assert c.owner(data)["duplicate"]
        assert c.post("me",rid,"@Dot 一起討論")["notified"]==list(READERS)
        count=h.db.execute("SELECT count(*) FROM deliveries").fetchone()[0]
        assert count==12
        assert not h.db.execute("SELECT 1 FROM messages WHERE body LIKE '%拼錯%'").fetchone()
        h.close()
        h=Hub(tmp_path)
        assert h.channels.resolve(RESEARCH)["participation"]=="mention"
        assert h.channels.resolve(rid)["participation"]=="all"
        assert h.db.execute("SELECT count(*) FROM deliveries").fetchone()[0]==count
    finally:h.close()


def ready(tmp_path):
    """All three private chats connected, on synthetic pages."""
    from test_dot_direct import setup
    from test_native_companion import enable
    h,d,base=setup(tmp_path)
    d.step(dict(base,op="poll",state="ready",last=sha("start")))
    for c in h.companions.values():enable(c)
    return h


def test_one_question_reaches_everyone_once(tmp_path):
    async def run():
        h=ready(tmp_path)
        r=Rooms(h)
        async with httpx.AsyncClient(transport=httpx.ASGITransport(app=web_app(h,classroom=r)),
                base_url="http://127.0.0.1:8780",headers={"X-Agent-Hub":"1"}) as host:
            async def post(**data):
                res=await host.post("/hub/channels",json=data)
                assert res.status_code==200,res.text
                return res.json()
            rid=(await post(action="create",name="測試",participation="free"))["id"]
            data=dict(action="post",room=rid,id=uid(),text="能分享嗎？",participation="free",members=list(READERS))
            mid=(await post(**data))["post_id"]
            assert (await post(**data))["duplicate"]
            assert dict(h.db.execute("SELECT agent,state FROM deliveries"))==dict(dot="dot_queue",duet="native_queue",muse="native_queue")
            for a in READERS:
                payload=h.db.execute("SELECT payload FROM deliveries WHERE agent=?",(a,)).fetchone()[0]
                assert payload.endswith(data["text"])
                skip=re.search(r"HUB_SKIP_[a-f0-9]{24}",payload)[0]
                with h.db:
                    if a!="duet":assert h.channels.skip(mid,a,[{"text":skip}])
                    else:
                        h.insert(uid(),rid,a,"@all @Muse @Dot 這不是新一輪","channel",mid)
                        h.db.execute("UPDATE deliveries SET state='native_replied' WHERE agent='duet'")
            for _ in range(3):await h.sync()
            s=(await host.get("/hub/state?room="+rid)).json()
            assert next(x for x in s["rooms"] if x["id"]==rid)["participation"]=="free"
            q,answer=s["messages"]
            assert q["body"]==data["text"] and answer["parent"]==mid and answer["author"]=="duet"
            assert q["status"]==dict(dot="channel_pass",muse="channel_pass",duet="native_replied")
            assert h.db.execute("SELECT count(*) FROM deliveries").fetchone()[0]==3
            change(h,rid,"free",["dot"])
            with pytest.raises(ValueError):h.channels.post("me",rid,"@Muse 你好")
            change(h,rid,"free",["dot"],True)
            last=h.db.execute("SELECT max(seq) FROM messages WHERE room=?",(rid,)).fetchone()[0]
            await post(action="remove",room=rid,lastSeq=last,confirm="測試")
            assert not h.db.execute("PRAGMA foreign_key_check").fetchall()
        await r.close()
        h.close()
    asyncio.run(run())


def test_native_skip_and_no_dm_reimport(tmp_path):
    h,pin=configured(tmp_path,"duet")
    try:
        rid=h.channels.owner(dict(action="create",name="topic",participation="free"))["id"]
        change(h,rid,"free",["duet"])
        mid=h.channels.post("me",rid,"新問題")["post_id"]
        c=h.companions["duet"]
        row=c.next()
        assert c.valid(row)
        payload=row["payload"]
        skip=re.search(r"HUB_SKIP_[a-f0-9]{24}",payload)[0]
        with h.db:
            assert not h.channels.skip(mid,"duet",[{"text":"HUB_SKIP_"+"0"*24}])
            assert not h.channels.native_answers(row,"duet",sha("q"),[dict(id=sha("a"),text=skip)])
        assert c.state(mid)=="channel_pass"
        raw=dict(finger=pin,rows=[item("q",payload,"me"),item("a",skip)])
        h.mirror.merge("duet",raw)
        assert not h.state("duet")["messages"]
        assert len(h.state(rid)["messages"])==1
        change(h,rid,"free",["duet"],True)
        h.channels.owner(dict(action="remove",room=rid,lastSeq=row["seq"],confirm="topic"))
        h.mirror.merge("duet",raw)
        assert not h.state("duet")["messages"]
    finally:h.close()


def test_duet_delayed_article_and_next_private_turn(tmp_path):
    h,pin=configured(tmp_path,"duet")
    try:
        group=turn(h,"duet",pin,"lounge")
        extra=[dict(item("more1","@all 第一段"),continues=sha("answer")),
               dict(item("more2","@Muse 第二段"),continues=sha("more1"))]
        raw=dict(finger=pin,rows=[*group,*extra,item("private","另一個私人問題","me"),item("private-r","私人回答")])
        for _ in range(2):assert h.mirror.merge("duet",raw)=="partial"
        msgs=h.state("lounge")["messages"]
        assert [m["body"] for m in msgs[2:]]==["@all 第一段","@Muse 第二段"]
        assert all(m["parent"]==msgs[0]["id"] for m in msgs[1:])
        assert [m["body"] for m in h.state("duet")["messages"]]==["另一個私人問題","私人回答"]
        assert h.db.execute("SELECT count(*) FROM deliveries").fetchone()[0]==1
    finally:h.close()


def test_missing_muse_echo_does_not_resend(tmp_path,monkeypatch):
    async def run():
        h,pin=configured(tmp_path,"muse")
        c=h.companions["muse"]
        rid=h.channels.owner(dict(action="create",name="topic",participation="mention"))["id"]
        mid=h.channels.post("me",rid,"@Muse 一次")["post_id"]
        row=c.next()
        sent=[]
        async def exchange(job):
            assert job["text"]==row["payload"]
            sent.append(job["op"])
            return [{"prepared":True},{"clicked":True},{"echo":sha("gone")},{"error":"echo_missing"}][len(sent)-1]
        c.exchange=exchange
        try:
            await c.deliver(row,dict(page="p",last=sha("before")))
            assert sent==["prepare","click","read","read"]
            assert c.state(mid)=="native_unconfirmed" and not c.next()
            c.recover()
            assert not c.next()
            msg=dict(finger=pin,rows=[item("gone",row["payload"],"me",1700000000000),
                item("maybe","延遲",ts=1700000000010),item("real","另一則","me",1700000010000)])
            h.mirror.merge("muse",msg)
            assert [m["body"] for m in h.state("muse")["messages"]]==["另一則"]
        finally:h.close()
    asyncio.run(run())


def test_offline_member_and_removed_member(tmp_path):
    h,pin=configured(tmp_path,"duet")
    try:
        h.companions["duet"].set_phase("fault");extra(h)
        change(h,RESEARCH,"free",["duet","muse"])
        p=h.channels.post("me",RESEARCH,"new")
        assert not p["notified"]
        assert dict(h.db.execute("SELECT agent,state FROM deliveries"))==dict(duet="channel_unavailable",muse="channel_unavailable")
        change(h,RESEARCH,"free",[])
        change(h,RESEARCH,"passive",["duet","muse"])
        assert not h.channels.post("me",RESEARCH,"@all no more")["notified"]
    finally:h.close()


def test_only_expired_unstarted_delivery_can_resume(tmp_path):
    h,pin=configured(tmp_path,"muse")
    try:
        c=h.companions["muse"];extra(h)
        change(h,RESEARCH,"free",["dot","muse"])
        mid=h.channels.post("me",RESEARCH,"once only")["post_id"]
        with h.db:
            h.db.execute("UPDATE messages SET ts=1 WHERE id=?",(mid,))
        assert c.expired(c.next())
        c.recover()
        assert c.state(mid)=="native_expired"
        c.owner({"resumeUnsent":mid})
        assert not c.expired(c.next()) and h.message(mid)["ts"]==1
        with pytest.raises(ValueError):c.owner({"resumeUnsent":mid})
        assert h.db.execute("SELECT state FROM deliveries WHERE mid=? AND agent='dot'",(mid,)).fetchone()[0]=="channel_unavailable"
        with h.db:
            c.mark(mid,"native_queue","native_expired")
            h.db.execute("INSERT INTO native_turns VALUES(?,?,?,?,NULL)",(mid,"muse",pin,sha("before")))
        with pytest.raises(ValueError):c.owner({"resumeUnsent":mid})
        with h.db:c.mark(mid,"native_expired","native_uncertain")
        with pytest.raises(ValueError):c.owner({"resumeUnsent":mid})
        assert not c.next()
    finally:h.close()
