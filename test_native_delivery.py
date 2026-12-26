"""Synthetic fixture workers only. Never use a paired profile or a real mailbox."""
import asyncio
import os
import pytest
from hub import uid
from test_dot_direct import setup, sha
from test_native_companion import enable
from native_companion import DUET_TAG, duet_payload, split_duet


def test_duet_exact_bubble_binding():
    packet=duet_payload("question")
    tag=DUET_TAG.match(packet)[1]
    def wrap(v):return f"〔起{tag}〕{v}〔止{tag}〕"
    def answer(i,text):return dict(id=sha(str(i)),text=text)
    rows=[answer(0,"earlier job"),answer(1,wrap("first")),answer(2,"interleaved"),
          answer(3,wrap("second")),answer(4,"other work")]
    own,other=split_duet(packet,rows)
    assert [x["text"] for x in own]==["first","second"]
    assert [x["text"] for x in other]==["earlier job","interleaved","other work"]
    assert not split_duet(duet_payload("same"),rows)[0]
    for text in (wrap("valid")+"extra",wrap("valid")[:-1],wrap("a")+wrap("b"),wrap(""),"unrelated"):
        assert not split_duet(packet,[answer(8,text)])[0]
    assert not split_duet("legacy",rows)[0]
    skip="HUB_SKIP_"+"3"*24
    packet=duet_payload("否則只回 "+skip+" 。")
    assert split_duet(packet,[answer(9,skip)],True)[0]==[answer(9,skip)]
    assert not split_duet(packet,[answer(9,skip)],False)[0]


def test_separate_report_from_peer_discussion(tmp_path):
    async def run():
        h,d,base=setup(tmp_path)
        d.step(dict(base,op="poll",state="ready",last=sha("start")))
        c=h.companions['duet']
        p=enable(c)
        enable(h.companions['muse'])
        try:
            rid=h.channels.owner(dict(action="create",name="test",participation="all",roundLimit=2))['id']
            mid=h.channels.post("me",rid,"question")["post_id"]
            async def exchange(job):
                if job["op"]=="prepare":return {"prepared":True}
                if job["op"]=="click":return {"clicked":True}
                tag=DUET_TAG.match(job["text"])[1]
                lines=[f"〔起{tag}〕{m}〔止{tag}〕" for m in ("critique","reason","alternative")]
                lines.extend(["unrelated scheduled report @all","unrelated stats"])
                return dict(echo=sha("echo"),answers=[dict(id=sha(str(i)),text=v) for i,v in enumerate(lines)])
            c.exchange=exchange
            await c.deliver(c.next(),p)
            assert c.state(mid)=="native_replied"
            assert [m["body"] for m in h.state(rid)["messages"]]==["question","critique","reason","alternative"]
            assert [m["body"] for m in h.state("duet")["messages"]]==["unrelated scheduled report @all","unrelated stats"]
            with h.db:
                for a in ('dot','muse'):
                    h.db.execute("UPDATE deliveries SET state=? WHERE mid=? AND agent=?",("dot_replied" if a=="dot" else "native_replied",mid,a))
                    h.insert(uid(),rid,a,"question-related","channel",mid)
            h.channels.rounds.advance()
            reviews=list(h.db.execute("SELECT payload FROM deliveries WHERE mid<>?",(mid,)))
            assert len(reviews)==3 and all("unrelated" not in r[0] for r in reviews)
            assert sum("alternative" in r[0] for r in reviews)==2
        finally:h.close()
    asyncio.run(run())


@pytest.mark.skipif(os.getenv('HUB_NATIVE_FIXTURE')!='1',reason='isolated WebView2 fixture')
def test_muse_waits_for_live_editor_and_handles_queue(tmp_path):
    async def run():
        h,_,_=setup(tmp_path)
        c=h.companions["muse"]
        c.exe=c.exe.with_name("MuseFixture.exe")
        c.witness=sha('["muse","https://muse.ai/","agent","old-Muse"]')
        c.owner({"enabled":True})
        task=asyncio.create_task(c.run())
        try:
            async with asyncio.timeout(60):
                while c.phase!="ready":
                    assert c.phase in ("checking","starting")
                    await asyncio.sleep(.2)
                dm=uid()
                h.post(dict(room="muse",body="test1",id=dm))
                ch=h.channels.owner(dict(action="create",name="offline",participation="free"))["id"]
                mid=h.channels.post("me",ch,"@Muse test2")["post_id"]
                while c.next():
                    await asyncio.sleep(.25)
                for q,room in ((dm,"muse"),(mid,ch)):
                    assert c.state(q)=="native_replied"
                    assert h.db.execute("SELECT count(*) FROM messages WHERE parent=? AND room=? AND author='muse'",(q,room)).fetchone()[0]==2
                    assert h.db.execute("SELECT count(*) FROM native_turns WHERE mid=? AND echo IS NOT NULL",(q,)).fetchone()[0]==1
        finally:
            task.cancel()
            await asyncio.gather(task,return_exceptions=True)
            h.close()
    asyncio.run(run())
