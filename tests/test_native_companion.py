"""No real conversations. Use only temporary Hub stores and locally rendered fixture pages."""
import asyncio
import os
from pathlib import Path

import pytest
import testweb as httpx
import dot_background
import native_companion as native
import workspace
from hub import uid
from server import web_app
from rooms import Rooms
from test_dot_direct import setup, sha


def enable(c):
    c.exe=Path(__file__)
    c.owner({"enabled":True})
    probe=dict(page=uid(),agent=c.agent,finger=sha(c.agent),last=sha("before"),recent=[sha("before")])
    assert not c.accept(probe)
    probe["selection"]=probe["last"]
    assert c.accept(probe)
    c.set_phase("ready")
    return probe


def test_pinning_owner_scope_previous_modes(tmp_path):
    async def run():
        h,d,base=setup(tmp_path)
        r=Rooms(h);r.public_origin="https://demo.example.org"
        try:
            duet,muse=h.companions.values()
            p=enable(duet)
            enable(muse)
            assert not duet.accept(dict(p,agent="muse"))
            assert not duet.accept(dict(p,finger=sha("foreign")))
            assert not duet.accept(dict(p,last=sha("x"),recent=[sha("x")]))
            assert not duet.routes(["duet"],"blind",[],None,"blind")
            with pytest.raises(ValueError):muse.routes(["muse"],"dm",[1],None,"attachment")
            with pytest.raises(ValueError):duet.routes(["duet"],"group",[],uid(),"quote")
            async with httpx.AsyncClient(transport=httpx.ASGITransport(app=web_app(h,classroom=r)),
                    base_url="http://127.0.0.1:8780",headers={"x-agent-hub":"1"}) as client:
                assert (await client.post("/hub/native",json={"agent":"dot","enabled":True})).status_code==400
                assert (await client.post("/hub/native",json={"agent":"muse","enabled":False},
                      headers={"origin":"https://example.org"})).status_code==403
            mid=uid()
            q=dict(id=mid,room="duet",body="owner only")
            assert h.post(q)["duetNative"] and h.post(q)["duetNative"]
            assert duet.state(mid)=="native_queue"
            with pytest.raises(ValueError):duet.owner({"enabled":False})
            duet.owner({"cancel":mid})
            assert duet.state(mid)=="native_cancelled"
            item=await r.edit(dict(name="Guest",policy={"duet":[],"muse":[]},invite=["Visitor"]))
            cfg=r.config(item["id"])
            ticket=(await r.join(item["links"][0]["link"].split("#")[-1]))["ticket"]
            person=r.auth(ticket)
            with pytest.raises(ValueError):r.post(dict(id=uid(),room=item["id"],body="@Duet @Muse visitor"),cfg,person)
            assert not r.jobs and not h.db.execute("SELECT 1 FROM messages WHERE body LIKE '%visitor%'").fetchone()
            duet.owner({"enabled":False})
            with pytest.raises(ValueError,match="還沒連接"):h.post(dict(id=uid(),room="duet",body="offline"))
        finally:await r.close();h.close()
    asyncio.run(run())


def test_crash_after_click_does_not_replay(tmp_path):
    async def run():
        h,d,base=setup(tmp_path)
        try:
            c=h.companions["muse"]
            p=enable(c)
            mid=uid()
            h.post(dict(id=mid,room="muse",body="one click"))
            ops=[]
            async def interrupt(job):
                ops.append(job["op"])
                if job["op"]=="prepare":return {"prepared":True}
                assert c.state(mid)=="native_sending"
                raise BrokenPipeError()
            c.exchange=interrupt
            with pytest.raises(BrokenPipeError):await c.deliver(c.next(),p)
            c.recover()
            assert c.state(mid)=="native_uncertain" and not c.next() and ops==["prepare","click"]
            c.set_phase("wrong")
            with pytest.raises(ValueError):c.owner({"readPair":mid})
            c.set_phase("fault")
            c.owner({"readPair":mid})
            assert c.phase=="checking"
            async def readonly(job):
                assert job["op"]=="read" and job["manual"]
                return dict(echo=sha("q"),answers=[dict(id=sha("a"),text="ok")])
            c.exchange=readonly
            await c.deliver(c.next(),p)
            assert c.state(mid)=="native_replied"
            with pytest.raises(ValueError):c.owner({"readPair":mid})
        finally:h.close()
    asyncio.run(run())


def test_unsent_is_not_a_cancellation(tmp_path):
    """A question that never left the Hub is told apart from one the owner took back."""
    async def run():
        h,d,base=setup(tmp_path)
        r=Rooms(h)
        def post(agent,body):
            mid=uid()
            h.post(dict(id=mid,room=agent,body=body))
            return mid
        def waiting():return {(i["mid"],i["state"]) for i in workspace.queue(r)}
        try:
            muse,duet=h.companions["muse"],h.companions["duet"]
            probe=enable(muse)
            enable(duet)
            # The conversation is available again, but the question is older than three minutes.
            late=post("muse","too late")
            with h.db:h.db.execute("UPDATE messages SET ts=0 WHERE id=?",(late,))
            async def opened(exe):pass
            async def exchange(job):
                assert job["op"]=="probe"
                return dict(probe,state="ready")
            muse.open,muse.exchange=opened,exchange
            task=asyncio.create_task(muse.serve(muse.epoch))
            async with asyncio.timeout(5):
                while muse.state(late)=="native_queue":await asyncio.sleep(.01)
            task.cancel()
            await asyncio.gather(task,return_exceptions=True)
            assert muse.state(late)=="native_expired"
            # The native page never became usable. The worker gives up through recover().
            stuck=post("duet","never ready")
            taken=post("duet","changed my mind")
            duet.owner({"cancel":taken})
            old=post("duet","from an earlier version")
            with h.db:duet.mark(old,"native_queue","native_cancelled")
            duet.recover()
            assert duet.state(stuck)=="native_expired" and not duet.next()
            assert duet.state(taken)==duet.state(old)=="native_cancelled"
            assert waiting()=={(late,"native_expired"),(stuck,"native_expired")}
            await r.action(dict(action="dismiss",room="muse",id=late,agent="muse",state="native_expired"))
            assert waiting()=={(stuck,"native_expired")}
        finally:await r.close();h.close()
    asyncio.run(run())


@pytest.mark.skipif(os.environ.get("HUB_NATIVE_FIXTURE")!="1",reason="requires the three isolated WebView2 fixture builds")
def test_three_isolated_webviews(tmp_path,monkeypatch):
    async def run():
        h,d,base=setup(tmp_path)
        r=Rooms(h)
        tasks=[]
        try:
            folder=dot_background.EXE.parent
            monkeypatch.setattr(dot_background,"EXE",folder/"Fixture.exe")
            monkeypatch.setattr(dot_background,"IDLE",3)
            monkeypatch.setattr(native,"IDLE",3)
            d.pin=sha("/dots/ab12~cd34|"+"0"*32+"~"+"1"*32)
            d.owner({"background":True})
            drivers=[d.background,*h.companions.values()]
            for a,c in h.companions.items():
                c.exe=folder/(a.title()+"Fixture.exe")
                c.owner({"enabled":True})
                route="https://claude.ai/duet" if a=="duet" else "https://muse.ai/"
                label="Claude" if a=="duet" else "Muse"
                c.witness=sha('["'+a+'","'+route+'","agent","old-'+label+'"]')
            tasks=[asyncio.create_task(c.run()) for c in drivers]
            async def until(test):
                async with asyncio.timeout(48):
                    while not test():
                        for task in tasks:
                            if task.done():task.result()
                        assert not any(x.phase in native.PAUSED for x in drivers),[x.phase for x in drivers]
                        await asyncio.sleep(.25)
            await until(lambda:all(c.phase=="standby" for c in drivers))
            assert all(c.proc is None for c in drivers)
            item=await r.edit(dict(name="three",policy={"dot":[],"duet":[],"muse":[]}))
            cfg=r.config(item["id"])
            body='@Dot @Duet @Muse 原文 🐦 "引號" <script>'
            mid=uid()
            post=dict(room=item["id"],body=body,id=mid)
            assert r.post(post,cfg)["duetNative"] and r.post(post,cfg)["duetNative"]
            assert not r.jobs
            await until(lambda:d.state(mid)=="dot_replied" and all(c.state(mid)=="native_replied" for c in h.companions.values()))
            for a,first,second in (("dot","收到","原生第二段"),("duet","Claude","第二段"),("muse","Muse","第二段")):
                rows=h.db.execute("SELECT id,body FROM messages WHERE parent=? AND author=? ORDER BY seq",(mid,a)).fetchall()
                assert [m["body"] for m in rows]==[first+"｜"+body,second]
                assert all(not r.scopes(m["id"]) for m in rows)
            assert h.db.execute("SELECT count(*) FROM deliveries WHERE mid=? AND remote IS NULL",(mid,)).fetchone()[0]==3
            anchors=dict(h.db.execute("SELECT agent,anchor FROM native_turns WHERE mid=?",(mid,)))
            assert anchors["muse"]==sha('["muse","https://muse.ai/","agent","fresh-Muse"]')
            await until(lambda:all(c.phase=="standby" for c in drivers))
            assert all(c.proc is None for c in drivers)
            channel=h.channels.owner(dict(action="create",name="合成頻道",participation="free",roundLimit=2))["id"]
            # Each isolated document starts with the same fixed, synthetic history.
            for a,c in h.companions.items():c.witness=anchors[a]
            msg=h.channels.post("me",channel,"討論 @all",idempotency_key="fixture")
            assert set(msg["notified"])=={"dot","duet","muse"}
            mid=msg["post_id"]
            await until(lambda:d.state(mid)=="dot_replied" and all(c.state(mid)=="native_replied" for c in h.companions.values()))
            for a in ("dot","duet","muse"):
                payload=h.db.execute("SELECT payload FROM deliveries WHERE mid=? AND agent=?",(mid,a)).fetchone()[0]
                assert payload.endswith("討論 @all") and "HUB_SKIP" not in payload
                replies=h.db.execute("SELECT body FROM messages WHERE parent=? AND room=? AND author=? ORDER BY seq",(mid,channel,a)).fetchall()
                assert len(replies)==2 and replies[0][0].endswith(payload.split('以下是本題內容：',1)[-1])
                if a=="muse":
                    assert replies[1][0]=="1. **第二段**\n\n[連結](https://example.org/)\n\n~~~js\nx()\n~~~"
                assert h.db.execute("SELECT count(*) FROM messages WHERE room=?",(a,)).fetchone()[0]==0
            assert not h.db.execute("SELECT 1 FROM deliveries WHERE mid IN (SELECT id FROM messages WHERE parent=?)",(mid,)).fetchone()
            await until(lambda:all(c.phase=="standby" for c in drivers))
            for a,c in h.companions.items():c.witness=anchors[a]
            h.channels.rounds.advance()
            review=h.db.execute("SELECT mid FROM channel_rounds WHERE root=? AND number=2",(mid,)).fetchone()[0]
            await until(lambda:d.state(review)=="dot_replied" and all(c.state(review)=="native_replied" for c in h.companions.values()))
            for _ in range(3):h.channels.rounds.advance()
            assert h.channels.rounds.info(review)["state"]=="limit"
            assert h.db.execute("SELECT count(*) FROM deliveries WHERE mid IN (?,?)",(mid,review)).fetchone()[0]==6
            for a in ("dot","duet","muse"):
                assert len([x for x in h.state(channel)["messages"] if x["parent"]==review and x["author"]==a])==2
                assert not h.state(a)["messages"]
            await until(lambda:all(c.phase=="standby" for c in drivers))
        finally:
            for task in tasks:task.cancel()
            await asyncio.gather(*tasks,return_exceptions=True)
            await r.close()
            h.close()
    asyncio.run(run())


@pytest.mark.skipif(os.environ.get("HUB_NATIVE_FIXTURE")!="1",reason="requires a local Duet fixture build")
def test_duet_list_exact_recheck():
    async def run():
        pipe=dot_background.WebViewPipe()
        await pipe.open(dot_background.EXE.with_name("DuetFixture.exe"))
        try:
            async with asyncio.timeout(22):
                while True:
                    p=await pipe.exchange(dict(op="probe"))
                    if p.get("state")=="ready":break
                    await asyncio.sleep(.25)
                text="fixture ordered list\n1. first\n2. second"
                job=dict(ticket=uid(),page=p["page"],finger=p["finger"],anchor=p["last"],text=text)
                assert await pipe.exchange(dict(job,op="prepare"))=={"prepared":True}
                assert await pipe.exchange(dict(job,op="click"))=={"clicked":True}
                await asyncio.sleep(1.7)
                for wrong in (text.replace("2.","3."),text+"!"):
                    check=dict(job,op="read",ticket=uid(),manual=True,text=wrong)
                    assert await pipe.exchange(check)=={"error":"overlap"}
                check=dict(job,op="read",ticket=uid(),manual=True)
                result=await pipe.exchange(check)
                assert result.get("echo")
                await asyncio.sleep(10.3)
                pair=await pipe.exchange(check)
                assert pair["echo"]==result["echo"] and len(pair["answers"])==2
        finally:await pipe.close()
    asyncio.run(run())


@pytest.mark.skipif(os.environ.get("HUB_NATIVE_FIXTURE")!="1",reason="requires a local Duet fixture build")
def test_duet_suggested_replies_are_not_messages():
    async def run():
        pipe=dot_background.WebViewPipe()
        await pipe.open(dot_background.EXE.with_name("DuetFixture.exe"))
        try:
            async with asyncio.timeout(30):
                async def ready(**extra):
                    while True:
                        p=await pipe.exchange(dict(op="probe",**extra))
                        if p.get("state")=="ready":return p
                        await asyncio.sleep(.25)
                p=await ready()
                job=dict(ticket=uid(),page=p["page"],finger=p["finger"],anchor=p["last"],text="simulate suggested replies")
                assert await pipe.exchange(dict(job,op="prepare"))=={"prepared":True}
                assert await pipe.exchange(dict(job,op="click"))=={"clicked":True}
                await asyncio.sleep(1.7)
                # The buttons are on screen now. The last message is still the second bubble.
                while "answers" not in (pair:=await pipe.exchange(dict(job,op="read"))):
                    assert not pair.get("error") and not pair.get("wait"),pair
                    await asyncio.sleep(1)
                first,second=pair["answers"]
                assert second["text"]=="第二段" and second["joined"] is True and "joined" not in first
                p=await ready(history=p["finger"])
                assert p["last"]==second["id"]==p["recent"][-1]
                rows=p["history"]["rows"]
                assert [r["body"] for r in rows][-2:]==[first["text"],second["text"]]
                assert [r["prev"] for r in rows[-2:]]==[pair["echo"],first["id"]]
                # Typing removes the buttons. That must not look like a changed conversation.
                follow=dict(job,ticket=uid(),anchor=p["last"],text="next")
                assert await pipe.exchange(dict(follow,op="prepare"))=={"prepared":True}
                assert await pipe.exchange(dict(follow,op="click"))=={"clicked":True}
        finally:await pipe.close()
    asyncio.run(run())


@pytest.mark.skipif(os.environ.get("HUB_NATIVE_FIXTURE")!="1",reason="requires a local Duet fixture build")
def test_duet_failed_row_is_not_an_echo(tmp_path):
    async def run():
        pipe=dot_background.WebViewPipe()
        await pipe.open(dot_background.EXE.with_name("DuetFixture.exe"))
        try:
            async with asyncio.timeout(20):
                while True:
                    p=await pipe.exchange(dict(op="probe"))
                    if p.get("state")=="ready":break
                    await asyncio.sleep(.25)
                assert p["main"] and p["agent"]=="duet"
                job=dict(ticket=uid(),page=p["page"],finger=p["finger"],anchor=p["last"],text="simulate failed turn")
                assert await pipe.exchange(dict(job,op="prepare"))=={"prepared":True}
                assert await pipe.exchange(dict(job,op="click"))=={"clicked":True}
                assert await pipe.exchange(dict(job,op="read"))=={"error":"unsent"}
                assert (await pipe.exchange(dict(op="probe")))["state"]=="blocked"
                assert (await pipe.exchange(dict(job,op="click"))).get("error")
        finally:await pipe.close()
    asyncio.run(run())
