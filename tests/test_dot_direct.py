"""Isolated only. Synthetic page events, no real network, windows or conversations."""
from uuid import uuid4
import asyncio
import hashlib

import testweb as httpx
import pytest

from hub import Hub, uid
from rooms import Rooms
from server import web_app

def sha(s):
    return hashlib.sha256(s.encode()).hexdigest()

def setup(path):
    (path/"dot-conversation.sha256").write_text(sha("one"))
    h=Hub(path)
    return h,h.direct,dict(page=str(uuid4()),finger=sha('one'))

def test_direct(tmp_path):
    h,d,base=setup(tmp_path)
    def poll(state="ready",**extra):
        return d.step({**base,'op':'poll','last':sha('before'),'state':state,**extra})
    assert poll(finger=sha("wrong"))==dict(state="wrong")
    assert not d.enabled and poll()==dict(state="idle") and d.enabled
    def post(body,**options):
        q=dict(room="dot",body=body,id=uid(),**options)
        h.post(q);h.post(q)
        return q["id"]
    mid=post("同一句\n同一句")
    assert d.state(mid)=="dot_queue"
    assert poll("busy")==poll("draft")==poll("visible")=={"state":"wait"}
    assert "text" not in poll(page=str(uuid4()))
    cancelled=post("cancel")
    d.owner({"cancel":cancelled})
    assert d.state(cancelled)=="dot_cancelled"
    job=poll()
    assert job["text"]=="同一句\n同一句" and job["op"]=="prepare" and "text" not in poll()
    def event(op,**data):return d.step(dict(base,op=op,ticket=job["ticket"],**data))
    with pytest.raises(ValueError):event("result",result=dict(echo=sha("x")))
    event("arm")
    with pytest.raises(ValueError):event("arm")
    assert poll()["op"]=="read"
    with pytest.raises(ValueError):d.owner({"enabled":False})
    with pytest.raises(ValueError):d.owner({"cancel":mid})
    event("result",result=dict(echo=sha("q")))
    assert d.state(mid)=="dot_waiting"
    a=[dict(id=sha("a"),text=("教學\n\n第二段"*800)),dict(id=sha("b"),text="🐳｜799")]
    with pytest.raises(ValueError):event("result",result=dict(echo=sha("q"),answers=[a[0],a[0]]))
    with pytest.raises(ValueError):event("result",result=dict(echo=sha("wrong"),answers=a))
    assert not h.db.execute("SELECT 1 FROM messages WHERE parent=?",(mid,)).fetchone()
    event("result",result=dict(echo=sha("q"),answers=a))
    assert d.state(mid)=="dot_replied"
    assert [m[0] for m in h.db.execute("SELECT body FROM messages WHERE parent=? ORDER BY seq",(mid,))]==[x["text"] for x in a]
    with pytest.raises(ValueError):event("result",result=dict(echo=sha("q"),answers=a))
    m2=post("同一句\n同一句")
    job=poll()
    event("arm")
    d.recover()
    assert d.state(m2)=="dot_uncertain" and poll()=={"state":"idle"}
    d.owner({"readPair":m2})
    job=poll()
    assert job["op"]=="read" and job["manual"]
    with pytest.raises(ValueError):event("arm")
    with pytest.raises(ValueError):event("result",result=dict(echo=sha("q"),answers=a))
    event("result",result=dict(echo=sha("second"),answers=[dict(id=sha("c"),text="第二次")]))
    assert d.state(m2)=="dot_replied"
    with pytest.raises(ValueError):post("quote",parent=mid)
    assert not d.routes(["dot"],"blind",[],None,"hi")
    with pytest.raises(ValueError):d.routes(["dot"],"dm",[1],None,"hi")
    m3=post("timeout")
    with h.db:h.db.execute("UPDATE messages SET ts=0 WHERE id=?",(m3,))
    assert poll()=={"state":"idle"} and d.state(m3)=="dot_expired"
    d.owner({"enabled":False})
    assert poll()=={"state":"off"}
    with pytest.raises(ValueError,match="還沒連接"):post("back")
    h.close()

def test_first_sign_in_pins_one_conversation(tmp_path):
    h=Hub(tmp_path);d=h.direct
    base=dict(page=str(uuid4()),op="poll",last=sha("before"))
    # Without the owner's go-ahead a page can neither pin itself nor receive anything.
    assert d.step(dict(base,finger=sha("mine"),state="ready"))=={"state":"wrong"} and not d.pin
    d.pairing=True
    assert d.step(dict(base,finger=sha("mine"),state="login"))["state"]!="idle" and not d.pin
    d.step(dict(base,finger=sha("mine"),state="ready"))
    assert d.pin==sha("mine") and not d.pairing
    assert d.step(dict(base,finger=sha("other"),state="ready"))=={"state":"wrong"}
    h.close()
    h=Hub(tmp_path)
    assert h.direct.pin==sha("mine")
    h.direct.forget()
    assert not h.direct.pin and not (tmp_path/"dot-conversation.sha256").exists()
    h.close()

def test_restart_does_not_look_like_a_cancellation(tmp_path):
    h,d,base=setup(tmp_path)
    d.step({**base,'op':'poll','last':sha('before'),'state':'ready'})
    def post(body):
        mid=uid()
        h.post(dict(id=mid,room="dot",body=body))
        return mid
    lost,taken=post("queued"),post("changed my mind")
    d.owner({"cancel":taken})
    d.recover()
    assert d.state(lost)=="dot_expired" and d.state(taken)=="dot_cancelled"
    h.close()

def test_boundary(tmp_path):
    asyncio.run(boundary(tmp_path))

async def boundary(path):
    h,d,base=setup(path)
    r=Rooms(h)
    async with httpx.AsyncClient(transport=httpx.ASGITransport(app=web_app(h,classroom=r)),
        base_url="http://127.0.0.1:8780",headers={"X-Agent-Hub":"1"}) as c:
        poll=dict(base,op="poll",state="ready",last=sha("before"))
        for foreign in ["https://chatgpt.com","null","chrome-extension://other"]:
            assert (await c.post("/hub/dot-native",json={"enabled":True},
                headers={"origin":foreign,"sec-fetch-site":"cross-site"})).status_code==403
        assert (await c.post("/hub/dot-bridge",json=poll)).status_code>=400
        assert d.step(poll)=={"state":"idle"}
        cfg=r.config((await r.edit(dict(name="isolated",policy={"dot":[]})))["id"])
        mid=uid()
        q=dict(body="@Dot 保留 @ 與原文",room=cfg["room"],id=mid)
        r.post(q,cfg);r.post(q,cfg)
        assert not r.jobs and d.state(mid)=="dot_queue"
        assert h.db.execute("SELECT remote FROM deliveries WHERE mid=?",(mid,)).fetchone()[0] is None
        j=d.step(poll)
        assert j["text"]==q["body"]
        d.step(dict(base,op="arm",ticket=j["ticket"]))
        d.step(dict(base,op="result",ticket=j["ticket"],result=dict(echo=sha("q"),answers=[dict(id=sha("a"),text="answer")])))
        answer=h.db.execute("SELECT id,room FROM messages WHERE parent=?",(mid,)).fetchone()
        assert answer[1]==cfg["room"] and not r.scopes(answer[0])
        assert d.state(mid)=="dot_replied" and not h.db.execute("SELECT 1 FROM messages WHERE room='dot'").fetchone()
        q["id"]=uid()
        r.post(q,cfg)
        with h.db:r.invalidate(cfg["room"])
        assert d.state(q["id"])=="declined"
    await r.close()
    h.close()

def test_busy_to_idle_without_typing(tmp_path):
    h,d,b=setup(tmp_path)
    def poll(state,last):
        return d.step(dict(b,op="poll",state=state,last=sha(last)))
    def event(op="result",**result):
        return d.step(dict(b,op=op,ticket=job["ticket"],result=result))
    poll("ready","before")
    for i in range(2):
        mid=uid()
        h.post(dict(id=mid,room="dot",body="fast"))
        job=poll("ready","before")
        event("arm")
        event(clicked=True)
        assert poll("busy","pending")["op"]=="read"
        q=sha(str(i))
        event(echo=q)
        for _ in range(4):
            poll("ready","end")
            event(echo=q)
        d.sample["stable"]-=15
        job=poll("ready","end")
        assert job["manual"] and job["op"]=="read"
        if i:
            assert "ticket" not in poll("ready","different")
            assert d.state(mid)=="dot_uncertain"
        else:
            event(echo=q,answers=[dict(id=sha("end"),text="Done")])
            assert d.state(mid)=="dot_replied"
    h.close()

def test_group_long_automatic_and_disconnect(tmp_path):
    asyncio.run(delayed_group(tmp_path))

async def delayed_group(path):
    h,d,b=setup(path)
    rooms=Rooms(h)
    cfg=rooms.config((await rooms.edit(dict(name="private",policy={"dot":[]})))["id"])
    def poll(last):
        return d.step(dict(b,op="poll",state="ready",last=sha(last)))
    def report(**result):return d.step(dict(b,op="result",ticket=job["ticket"],result=result))
    poll("start")
    for i in range(2):
        mid=uid()
        rooms.post(dict(room=cfg["room"],id=mid,body="@Dot 有空嗎"),cfg)
        job=poll("start")
        assert job["op"]=="prepare"
        d.step(dict(b,op="arm",ticket=job["ticket"]))
        report(clicked=True)
        q=sha("echo"+str(i))
        report(echo=q)
        poll("echo"+str(i))
        if i:
            d.last_seen-=40;d.tick()
            assert d.state(mid)=="dot_uncertain"
            assert poll("end")=={"state":"idle"}
            continue
        d.sample["clicked"]-=150
        for n in range(4):
            poll("end")
            report(echo=q)
        d.sample["stable"]-=15
        job=poll("end")
        assert job["op"]=="read" and job["manual"]
        report(echo=q,answers=[dict(id=sha("end"),text="first\n\nsecond\n\nlast")])
        assert d.state(mid)=="dot_replied"
        a=h.db.execute("SELECT id,room,body FROM messages WHERE parent=?",(mid,)).fetchall()
        assert len(a)==1 and a[0][1:]==(cfg["room"],"first\n\nsecond\n\nlast") and not rooms.scopes(a[0][0])
    await rooms.close()
    h.close()
