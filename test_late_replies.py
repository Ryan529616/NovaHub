"""Synthetic history only: work that finishes later stays in the room that asked for it."""
import asyncio

import pytest

import native_companion as native
import native_history as nh
from hub import uid
from native_companion import DUET_TAG, duet_payload, split_duet
from rooms import Rooms
from test_dot_direct import setup, sha
from test_native_companion import enable
from test_native_history import configured


def line(key,body,role="agent",prev=None,**extra):
    row=dict(key=sha(key),role=role,body=body,ts=None,**extra)
    if prev:row["prev"]=sha(prev)
    return row


def ask(h,a,pin,state,room="lounge",answer=None):
    """A shared question whose native ID the Hub recorded, with an optional first answer."""
    mid=uid()
    body="@"+a+" a shared synthetic question"
    replied="dot_" if a=="dot" else "native_"
    with h.db:
        h.insert(mid,room,"me",body,"group",None)
        if a=="dot":
            h.db.execute("INSERT INTO dot_direct_turns VALUES(?,?,?,?,?,?,?)",(mid,uid(),uid(),sha("before"),sha("q"),0,0))
        else:
            h.db.execute("INSERT INTO native_turns VALUES(?,?,?,?,?)",(mid,a,pin,sha("before"),sha("q")))
        h.db.execute("INSERT INTO deliveries VALUES(?,?,?,NULL,?)",(mid,a,body,replied+state))
        if answer:h.insert(uid(),room,a,answer,"group",mid,source=a+"-web:"+sha("first"))
    rows=[line("before","historical"),line("q",body,"me","before")]
    if answer:rows.append(line("first",answer,prev="q"))
    return mid,rows


def bodies(h,room):return [m["body"] for m in h.state(room)["messages"]]


def test_duet_answer_split_inside_one_native_message():
    packet=duet_payload("question")
    tag=DUET_TAG.match(packet)[1]
    start,end=f"〔起{tag}〕",f"〔止{tag}〕"
    def answer(i,text,joined=False):
        return dict(id=sha(str(i)),text=text,**({"joined":True} if joined else {}))
    def own(*rows):return [x["text"] for x in split_duet(packet,list(rows))[0]]
    assert own(answer(0,start+"first"),answer(1,"last"+end,True))==["first","last"]
    assert own(answer(0,start+"first"),answer(1,"middle",True),answer(2,"last"+end,True))==["first","middle","last"]
    assert own(answer(0,"report"),answer(1,start+"a"),answer(2,"b"+end,True),answer(3,start+"c"+end))==["a","b","c"]
    # Only the provider's own message boundary joins bubbles. Neighbours never do.
    for rows in ([answer(0,start+"first"),answer(1,"last"+end)],
                 [answer(0,start+"first"),answer(1,"report"),answer(2,"last"+end,True)],
                 [answer(0,start+"first"),answer(1,"last"+end+"extra",True)],
                 [answer(0,start+"first"),answer(1,"never closed",True)],
                 [answer(0,"first"),answer(1,"last"+end,True)],
                 [answer(0,start+"a"),answer(1,start+"b"+end,True)][:1]):
        assert not own(*rows)
    assert not split_duet(duet_payload("other"),[answer(0,start+"a"),answer(1,"b"+end,True)])[0]


def test_split_duet_answer_reaches_the_room(tmp_path):
    async def run():
        h,_,_=setup(tmp_path)
        c=h.companions["duet"]
        p=enable(c)
        try:
            rid=h.channels.owner(dict(action="create",name="test",participation="all"))["id"]
            mid=h.channels.post("me",rid,"question")["post_id"]
            async def exchange(job):
                if job["op"]=="prepare":return {"prepared":True}
                if job["op"]=="click":return {"clicked":True}
                tag=DUET_TAG.match(job["text"])[1]
                return dict(echo=sha("echo"),answers=[dict(id=sha("1"),text=f"〔起{tag}〕long part"),
                    dict(id=sha("2"),text=f"ending〔止{tag}〕",joined=True)])
            c.exchange=exchange
            async with asyncio.timeout(6):await c.deliver(c.next(),p)
            assert c.state(mid)=="native_replied"
            assert bodies(h,rid)==["question","long part","ending"] and not bodies(h,"duet")
        finally:h.close()
    asyncio.run(run())


@pytest.mark.parametrize("a",("dot","muse"))
@pytest.mark.parametrize("state",("replied","uncertain"))
def test_finished_work_follows_its_shared_question(tmp_path,a,state):
    h,pin=configured(tmp_path,a)
    try:
        m=h.mirror
        first="我會先比較幾個作品，再整理給你。" if state=="replied" else None
        mid,rows=ask(h,a,pin,state,answer=first)
        with h.db:m.listen(a,mid)
        assert m.listening(a)
        last="first" if first else "q"
        rows+=[line("done","完整比較結果",prev=last),line("more","補充一點",prev="done")]
        for _ in range(2):assert m.merge(a,dict(finger=pin,rows=rows))=="partial"
        assert bodies(h,"lounge")[-2:]==["完整比較結果","補充一點"]
        assert not {"完整比較結果","補充一點"}&set(bodies(h,a))
        parents=h.db.execute("SELECT DISTINCT parent FROM messages WHERE room='lounge' AND author=?",(a,)).fetchall()
        assert [r[0] for r in parents]==[mid]
        done=("dot" if a=="dot" else "native")+"_replied"
        assert h.db.execute("SELECT state FROM deliveries WHERE mid=?",(mid,)).fetchone()[0]==done
    finally:h.close()


@pytest.mark.parametrize("a",("dot","muse"))
def test_private_messages_never_follow_a_room(tmp_path,a):
    h,pin=configured(tmp_path,a)
    try:
        m=h.mirror
        mid,rows=ask(h,a,pin,"replied",answer="我會先查一下。")
        def published(extra):
            with h.db:
                m.listen(a,mid)
            assert m.merge(a,dict(finger=pin,rows=rows+extra))=="partial"
            return [b for b in bodies(h,"lounge") if "private" in b]
        # The owner spoke in the private chat first, or something unreadable sits in between.
        assert not published([line("dm","private question","me","first"),line("r1","private answer",prev="dm")])
        assert not published([line("r2","private after a skipped row",prev="unseen")])
        assert not published([line("r3","private without a verified position")])
        assert "private answer" in bodies(h,a)
        # A finished answer, or one from long ago, no longer collects anything.
        with h.db:h.db.execute("DELETE FROM native_open")
        assert m.merge(a,dict(finger=pin,rows=rows+[line("r4","private scheduled report",prev="first")]))=="partial"
        with h.db:
            h.db.execute("UPDATE messages SET ts=ts-? WHERE id=?",(nh.LISTEN*1000+1,mid))
            m.listen(a,mid)
        assert not m.listening(a)
        assert not [b for b in bodies(h,"lounge") if "private" in b]
    finally:h.close()


def test_late_duet_answer_is_routed_by_its_tag_only(tmp_path):
    h,pin=configured(tmp_path,"duet")
    try:
        m=h.mirror
        packet=duet_payload("shared question")
        tag=DUET_TAG.match(packet)[1]
        mid,rows=ask(h,"duet",pin,"uncertain")
        with h.db:h.db.execute("UPDATE deliveries SET payload=? WHERE mid=?",(packet,mid))
        rows[1]["body"]=packet
        rows+=[line("report","untagged private report",prev="q"),
               line("dm","another private question","me","report"),
               line("one",f"〔起{tag}〕finished work",prev="dm"),
               line("two",f"last part〔止{tag}〕",prev="one",continues=sha("one")),
               line("fake","〔起0123456789abcdef〕unknown〔止0123456789abcdef〕",prev="two")]
        for _ in range(2):assert m.merge("duet",dict(finger=pin,rows=rows))=="partial"
        assert bodies(h,"lounge")[1:]==["finished work","last part"]
        assert h.db.execute("SELECT state FROM deliveries WHERE mid=?",(mid,)).fetchone()[0]=="native_replied"
        assert not [b for b in bodies(h,"duet") if "〔" in b or "untagged" in b]
        # An archived room gets nothing, and the tagged text does not leak into the private chat.
        other=duet_payload("second")
        t2=DUET_TAG.match(other)[1]
        with h.db:
            h.db.execute("UPDATE deliveries SET payload=?,state='native_uncertain' WHERE mid=?",(other,mid))
            h.db.execute("UPDATE rooms SET archived=1 WHERE id='lounge'")
        m.merge("duet",dict(finger=pin,rows=rows+[line("three",f"〔起{t2}〕closed room〔止{t2}〕",prev="fake")]))
        assert "closed room" not in "".join(bodies(h,"lounge")+bodies(h,"duet"))
    finally:h.close()


def test_early_note_is_published_and_the_page_stays_awake(tmp_path,monkeypatch):
    async def run():
        h,d,b=setup(tmp_path)
        c=h.companions["muse"]
        p=enable(c)
        r=Rooms(h)
        try:
            mid=uid()
            cfg=r.config((await r.edit(dict(name="room",policy={"dot":[],"muse":[]})))["id"])
            r.post(dict(room=cfg["room"],id=mid,body="@Muse compare"),cfg)
            async def exchange(job):
                if job["op"]=="prepare":return {"prepared":True}
                if job["op"]=="click":return {"clicked":True}
                return dict(echo=sha("q"),answers=[dict(id=sha("a"),text="我會先比較。")],more=True)
            c.exchange=exchange
            async with asyncio.timeout(6):await c.deliver(c.next(),p)
            assert c.state(mid)=="native_replied" and h.mirror.listening("muse")
            # A newer question to the same agent ends it. The next bubble belongs to that question.
            h.post(dict(id=uid(),room="muse",body="private"))
            async def reply(job):
                if job["op"]!="read":return await exchange(job)
                return dict(echo=sha("q2"),answers=[dict(id=sha("a2"),text="我會處理。")],more=True)
            c.exchange=reply
            await c.deliver(c.next(),p)
            assert not h.mirror.listening("muse")

            d.step(dict(b,op="poll",state="ready",last=sha("before")))
            other=uid()
            r.post(dict(room=cfg["room"],id=other,body="@Dot compare"),cfg)
            job=d.step(dict(b,op="poll",state="ready",last=sha("before")))
            d.step(dict(b,op="arm",ticket=job["ticket"]))
            d.step(dict(b,op="result",ticket=job["ticket"],result=dict(echo=sha("dq"),
                answers=[dict(id=sha("da"),text="我會先比較。")],more=True)))
            assert d.state(other)=="dot_replied" and h.mirror.listening("dot") and d.background.needs_browser()
            with h.db:h.db.execute("DELETE FROM native_open")
            assert not d.background.needs_browser()
        finally:
            await r.close()
            h.close()
    asyncio.run(run())
