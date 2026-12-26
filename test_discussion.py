"""Isolated discussion regressions. No model, sign-in or real conversation."""
import asyncio
import pytest
from hub import mention_targets, uid
from rooms import Rooms
from test_dot_direct import setup,sha
from test_native_companion import enable
from test_room_capabilities import create


def test_group_all_and_partial_delivery(tmp_path):
    async def run():
        h,d,base=setup(tmp_path)
        r=Rooms(h)
        try:
            d.step(dict(base,op="poll",state="ready",last=sha("start")))
            duet,muse=h.companions.values()
            proof=enable(duet)
            enable(muse)
            r1=await r.edit(dict(name="discussion",policy={"dot":[],"duet":[],"muse":[]}))
            cfg=r.config(r1["id"])
            for offline in (False,True):
                if offline:duet.set_phase("missing_anchor")
                mid=uid()
                data=dict(id=mid,room=cfg["room"],body="＠ALL @Muse @all 同一題")
                r.post(data,cfg)
                r.post(data,cfg)
                found=list(h.db.execute("select agent,state from deliveries where mid=?",(mid,)))
                assert len(found)==3 and dict(found)==dict(dot="dot_queue",muse="native_queue",
                    duet="native_unavailable" if offline else "native_queue")
                assert not r.jobs and h.message(mid)["body"]==data["body"]
            new=dict(proof,main=True,state="ready",last=sha("next"),recent=[sha("next")])
            for bad in (new,dict(new,earlier=sha("other")),dict(new,earlier=proof["last"],main=False),
                        dict(new,earlier=proof["last"],finger=sha("foreign"))):
                assert not duet.accept(bad)
            assert duet.accept(dict(new,earlier=proof["last"]))
            assert duet.witness==sha("next")
        finally:
            await r.close()
            h.close()
    asyncio.run(run())


def test_all_guest_does_not_grant_access(tmp_path):
    assert mention_targets("a@all.com @@all @all-tools",["dot"],labels=["dot"])==[]
    with pytest.raises(ValueError):mention_targets("@all",["dot"],dict(dot="deny"))
    async def run():
        h,r,rid,one,_,_=await create(tmp_path)
        try:
            who=r.auth(one)
            await r.action(dict(room=rid,action="visitorSettings",id=who["id"],rev=r.config(rid)["rev"],
                                grants=dict(claude="deny",codex="ask")))
            cfg=r.config(rid)
            body=dict(room=rid,id=uid(),body="@all 一題")
            r.post(body,cfg,who)
            r.post(body,cfg,who)
            assert dict(h.db.execute("select agent,state from deliveries"))==dict(codex="approval")
            assert not r.jobs
            with pytest.raises(ValueError):r.post(dict(body,id=uid(),body="@all @Claude 一題"),cfg,who)
            with pytest.raises(ValueError):r.post(dict(body,id=uid(),body="@all @Neon 一題"),cfg,who)
        finally:
            await r.close()
            h.close()
    asyncio.run(run())


def test_dot_progress_then_independent_final_read(tmp_path):
    async def run():
        h,d,b=setup(tmp_path)
        r=Rooms(h)
        try:
            cfg=r.config((await r.edit(dict(name="discussion",policy={"dot":[]})))["id"])
            def poll(last):
                return d.step(dict(b,op="poll",state="ready",last=sha(last)))
            def report(**result):
                return d.step(dict(b,op="result",ticket=job["ticket"],result=result))
            poll("before")
            mid=uid()
            r.post(dict(room=cfg["room"],id=mid,body="@all 新問題"),cfg)
            job=poll("before")
            d.step(dict(b,op="arm",ticket=job["ticket"]))
            report(clicked=True)
            q=sha("q")
            report(echo=q)
            assert poll("q")["shared"]
            first=dict(id=sha("draft"),text="我先查一下。")
            for _ in range(5):
                assert not poll("draft")["manual"]
                report(echo=q,progress=first)
            for _ in range(4):
                poll("final")
                report(echo=q)
            d.sample["stable"]-=15
            job=poll("final")
            assert job["manual"] and job["shared"]
            report(echo=q,answers=[first,dict(id=sha("final"),text="完整回答")])
            assert d.state(mid)=="dot_replied"
            assert [x[0] for x in h.db.execute("select body from messages where parent=? order by seq",(mid,))]==["我先查一下。","完整回答"]
            assert not h.db.execute("select 1 from messages where room='dot'").fetchone()
        finally:
            await r.close()
            h.close()
    asyncio.run(run())
