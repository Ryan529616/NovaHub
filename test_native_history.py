"""Isolated only. No real account login, messages, or network navigation."""
import asyncio
import os

import pytest
import dot_background
import native_history as nh
from hub import uid
from test_dot_direct import setup, sha
from test_native_companion import enable


def configured(path,a):
    h,d,base=setup(path)
    if a=="dot":
        h.db.execute("INSERT INTO dot_direct_config VALUES(1,1)")
        d.background.enabled=True
        pin=d.pin
    else:pin=enable(h.companions[a])["finger"]
    return h,pin


def unseen(h):
    return sum(r["unread"] for r in h.state("lounge")["rooms"] if r["kind"]!="demo" and not r["archived"])


def item(key,body,role="agent",ts=None):
    return dict(key=sha(key),role=role,body=body,ts=ts)


def turn(h,a,finger,room):
    mid=uid()
    body="private synthetic marker with sufficient context"
    h.insert(mid,room,"me",body,"dm" if a==room else "group",None)
    if a=="dot":
        h.db.execute("INSERT INTO dot_direct_turns VALUES(?,?,?,?,?,?,?)",
            (mid,uid(),uid(),sha("before"),sha("question"),0,0))
    else:
        h.db.execute("INSERT INTO native_turns VALUES(?,?,?,?,?)",(mid,a,finger,sha("before"),sha("question")))
    h.insert(uid(),room,a,"answer","dm" if a==room else "group",mid,source=a+"-web:"+sha("answer"))
    h.db.execute("INSERT INTO deliveries VALUES(?,?,?,NULL,?)",(mid,a,body,"native_replied"))
    h.db.commit()
    return [item("question",body,"me"),item("answer","answer")]


@pytest.mark.parametrize("a",nh.AGENTS)
def test_group_origin_replay_and_fresh_notifications(tmp_path,a):
    h,pin=configured(tmp_path,a)
    try:
        m=h.mirror
        group=turn(h,a,pin,"lounge")
        before=unseen(h)
        raw=dict(finger=pin,rows=[item("before","historical",ts=1700000000000),*group])
        assert m.merge(a,raw)=="partial"
        assert m.status[a]["added"]==1 and unseen(h)==before
        assert [r["body"] for r in h.state(a)["messages"]]==["historical"]
        assert m.merge(a,raw)=="partial" and m.status[a]["added"]==0
        # Equal text with different real IDs is a legitimate second message.
        raw["rows"].append(item("new","historical",ts=nh.millis()+1000))
        assert m.merge(a,raw)=="partial" and m.status[a]["added"]==1
        assert m.merge(a,raw)=="partial" and m.status[a]["added"]==0
        assert unseen(h)==before+1
        assert len(h.state("lounge")["messages"])==2
        assert h.db.execute("SELECT count(*) FROM deliveries").fetchone()[0]==1
        assert all(x.get("nativeOrigin") and not x["status"] for x in h.state(a)["messages"])
    finally:h.close()


@pytest.mark.parametrize("a",nh.AGENTS)
def test_screen_requires_full_pair_and_avoids_web_duplicate(tmp_path,a):
    h,pin=configured(tmp_path,a)
    try:
        m=h.mirror
        pair=turn(h,a,pin,a)
        raw=dict(rows=[item("first","older"),*pair])
        assert m.merge(a,dict(rows=raw["rows"][:2]),True)=="unverified"
        assert m.merge(a,raw,True)=="partial" and m.status[a]["added"]==1
        assert m.merge(a,raw,True)=="partial" and m.status[a]["added"]==0
        real=[item("before","older"),item("question",pair[0]["body"],"me"),item("answer","answer")]
        assert m.merge(a,dict(finger=pin,rows=real))=="partial" and m.status[a]["added"]==0
        assert len(h.state(a)["messages"])==3
    finally:h.close()


def test_history_cursor_no_unread_and_rejection(tmp_path):
    h,pin=configured(tmp_path,"muse")
    try:
        m=h.mirror
        h.insert(uid(),"muse","muse","newer unread","dm",None)
        raw=dict(finger=pin,rows=[item("before","anchor",ts=1699999999000)]+
            [item(str(i),"old "+str(i),ts=1700000000000+i) for i in range(211)])
        assert m.merge("muse",dict(raw,finger=sha("no")))=="unpaired"
        assert m.merge("muse",dict(raw,rows=raw["rows"][1:]))=="unverified"
        with pytest.raises(ValueError):m.merge("muse",dict(raw,rows=raw["rows"]*2))
        before=unseen(h)
        assert m.merge("muse",raw)=="partial"
        assert unseen(h)==before
        view=h.state("muse")
        room=next(r for r in view["rooms"] if r["id"]=="muse")
        assert room["unread"]==1 and room["last"]["body"]=="newer unread"
        rows=view["messages"]
        while view["more"]:
            view=h.state("muse",rows[0]["seq"])
            rows=view["messages"]+rows
        assert len({r["id"] for r in rows})==len(rows)==213
        assert rows==sorted(rows,key=lambda r:(r["ts"],r["seq"]))
        h.db.execute("UPDATE rooms SET archived=1 WHERE id='muse'")
        assert m.merge("muse",raw)=="paused"
    finally:h.close()


def test_periodic_and_manual(tmp_path,monkeypatch):
    h,_=configured(tmp_path,"muse")
    async def run():
        m=h.mirror
        seen=[]
        async def fake(a):
            seen.append(a)
            return "no_view"
        monkeypatch.setattr(m,"check",fake)
        monkeypatch.setattr(nh,"INTERVAL",.1)
        task=asyncio.create_task(m.run())
        try:
            async with asyncio.timeout(2):
                while len(seen)<3:await asyncio.sleep(.01)
                assert set(seen)==set(nh.AGENTS)
                m.request("muse")
                m.request("outsider")
                await asyncio.sleep(.02)
                assert len(seen)==3
                m.due.clear()
                m.request("dot")
                while len(seen)<4:await asyncio.sleep(.01)
                assert seen[3]=="dot"
                m.due.clear()
                while len(seen)<7:await asyncio.sleep(.01)
                assert set(seen[4:])==set(nh.AGENTS)
        finally:
            task.cancel()
            await asyncio.gather(task,return_exceptions=True)
    try:asyncio.run(run())
    finally:h.close()


@pytest.mark.parametrize("a",nh.AGENTS)
def test_desktop_suffix_after_web_history_and_replay(tmp_path,a):
    h,pin=configured(tmp_path,a)
    try:
        m=h.mirror
        rows=[item("before","original format",ts=1700000000000),
              item("q","unique question to demonstrate this paired screen","me",1700000000001),
              item("a","pinned answer",ts=1700000000002)]
        assert m.merge(a,dict(finger=pin,rows=rows))=="partial"
        newer=[item("request","another question","me"),item("answer","new answer")]
        screen=dict(rows=[item("formatted","original format with controls"),*(dict(r) for r in rows[1:]),*newer])
        assert m.merge(a,screen,True)=="partial" and m.status[a]["added"]==2
        assert m.merge(a,screen,True)=="partial" and m.status[a]["added"]==0
        assert m.merge(a,dict(rows=screen["rows"][:-1]),True)=="unverified"
        # An independently identified web copy must not cause a second notification.
        actual=rows+[item("native-q","another question","me"),item("native-a","new answer")]
        assert m.merge(a,dict(finger=pin,rows=actual))=="partial" and m.status[a]["added"]==0
        assert unseen(h)==1
        state=h.state(a)
        assert len(state['messages'])==5 and state['messages'][-1]['estimatedTime']
        assert next(r for r in state['rooms'] if r['id']==a)['last']['ts'] is None
    finally:h.close()


@pytest.mark.parametrize("a",("muse","duet"))
def test_desktop_view_changes_and_cross_source_replay(tmp_path,monkeypatch,a):
    h,pin=configured(tmp_path,a)
    monkeypatch.setattr(nh,"SCREEN_SETTLE",0)
    try:
        m=h.mirror
        original=[item("before","question from the paired conversation","me",1700000000000),
                  item("last","original answer",ts=1700000000001)]
        m.merge(a,dict(finger=pin,rows=original))
        view=dict(state="screen",view="one",data=dict(rows=original+[item("extra","next post")]))
        calls=[]
        async def reader(agent,*,desktop=False,snapshot=False):
            if snapshot:return dict(state="absent")
            assert desktop and agent==a
            calls.append(1)
            return dict(view,view="other") if len(calls)==2 else view
        monkeypatch.setattr(m,"read",reader)
        assert asyncio.run(m.check(a))=="changing"
        assert len(h.state(a)["messages"])==2
        assert asyncio.run(m.check(a))=="partial" and m.status[a]["added"]==1
        assert asyncio.run(m.check(a))=="partial" and m.status[a]["added"]==0
        assert unseen(h)==1 and m.status[a]["source"]=="desktop"
        assert len(h.state(a)["messages"])==3
    finally:h.close()


def test_muse_snapshot_identity_timestamp_and_fallback(tmp_path,monkeypatch):
    h,pin=configured(tmp_path,"muse")
    try:
        m=h.mirror
        initial=[item("before","cached answer",ts=1700000000000)]
        packet=dict(state="snapshot",data=dict(rows=initial,cachedAt=nh.millis(),finger=sha("other")))
        ops=[]
        async def read(agent,*,snapshot=False,desktop=False):
            assert agent=="muse"
            if snapshot:
                ops.append("file")
                return packet
            if desktop:
                ops.append("desktop")
                return dict(state="minimized")
            ops.append("offline")
            return dict(state="offline",served=1,hidden=True,data=dict(finger=pin,rows=initial))
        monkeypatch.setattr(m,"read",read)
        def run():return asyncio.run(m.check("muse"))
        assert run()=="unpaired"
        packet["data"].update(finger=pin,rows=[item("unknown","wrong profile",ts=1700000000000)])
        assert run()=="unverified" and ops==["file","file"] and not h.state("muse")["messages"]
        packet["data"]["rows"]=initial
        assert run()=="partial" and unseen(h)==0
        packet["data"]["rows"]=initial+[item("new","new answer",ts=nh.millis()+1)]
        assert run()=="partial" and m.status["muse"]["added"]==1
        assert run()=="partial" and m.status["muse"]["added"]==0
        assert m.status["muse"]["source"]=="muse_app" and ops[-1]=="desktop"
        packet["state"]="absent"
        assert run()=="partial" and ops[-1]=="offline" and m.status["muse"]["state"]=="cache"
        assert unseen(h)==1 and len(h.state("muse")["messages"])==2
        assert h.db.execute("SELECT count(*) FROM deliveries").fetchone()[0]==0
    finally:h.close()


@pytest.mark.skipif(os.getenv("HUB_NATIVE_FIXTURE")!="1",reason="local hidden WebView fixtures only")
@pytest.mark.parametrize("a",nh.AGENTS)
def test_pinned_readonly_probe(a):
    async def run():
        pipe=dot_background.WebViewPipe()
        await pipe.open(dot_background.EXE.with_name(("" if a=="dot" else a.title())+"Fixture.exe"))
        try:
            async with asyncio.timeout(25):
                while True:
                    p=await pipe.exchange(dict(op="probe"))
                    if p.get("state")=="ready":break
                    await asyncio.sleep(.25)
                assert "history" not in p
                assert "history" not in await pipe.exchange(dict(op="probe",history=sha("wrong")))
                got=await pipe.exchange(dict(op="probe",history=p["finger"]))
                again=await pipe.exchange(dict(op="probe",history=p["finger"]))
                rows=got["history"]["rows"]
                assert rows and rows[-1]["key"]==p["last"] and got["history"]==again["history"]
                assert p["last"]==again["last"] and p["page"]==again["page"]
        finally:await pipe.close()
    asyncio.run(run())

