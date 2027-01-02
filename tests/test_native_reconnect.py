"""Synthetic pages only: a lost page reconnects by itself and never repeats a click."""
import asyncio
import logging

import native_companion as native
from hub import uid
from test_dot_direct import setup, sha
from test_native_companion import enable


class Page:
    """A scripted worker. Each open() is a fresh page. No WebView, account or network."""
    def __init__(self,c,probe,monkeypatch):
        self.c,self.probe=c,probe
        self.opened,self.ops=0,[]
        self.replies={}
        c.open,c.exchange,c.close=self.open,self.exchange,self.close
        monkeypatch.setattr(native,"RETRY",.05,raising=False)
        monkeypatch.setattr(native,"RETRY_QUEUED",.05,raising=False)

    async def open(self,exe):self.opened+=1
    async def close(self):pass

    async def exchange(self,job):
        op=job["op"]
        self.ops.append(op)
        reply=self.replies.get(op)
        if callable(reply):reply=reply(job)
        if isinstance(reply,Exception):raise reply
        for row in (reply or {}).get("answers",[]):  # a real page now ends with the answer
            self.probe=dict(self.probe,last=row["id"],recent=[*self.probe["recent"],row["id"]])
        if reply is not None:return reply
        if op=="probe":return dict(self.probe,state="ready",main=True)
        return {"prepare":{"prepared":True},"click":{"clicked":True}}[op]


def scenario(tmp_path,monkeypatch,agent,body):
    async def run():
        h,_,_=setup(tmp_path)
        c=h.companions[agent]
        page=Page(c,enable(c),monkeypatch)
        task=None
        async def until(test,limit=4):
            nonlocal task
            task=task or asyncio.create_task(c.run())
            async with asyncio.timeout(limit):
                while not test():
                    if task.done():task.result()
                    await asyncio.sleep(.01)
        try:await body(h,c,page,until)
        finally:
            if task:
                task.cancel()
                await asyncio.gather(task,return_exceptions=True)
            h.close()
    asyncio.run(run())


def test_lost_page_reconnects_without_the_owner(tmp_path,monkeypatch,caplog):
    async def body(h,c,page,until):
        broken=iter([TimeoutError(),dict(state="fault"),dict(state="fault")])
        page.replies["probe"]=lambda job:next(broken,None)
        c.set_phase("checking")
        await until(lambda:c.phase=="ready")
        assert page.opened==4 and c.available()
    with caplog.at_level(logging.WARNING,"hub.native"):
        scenario(tmp_path,monkeypatch,"duet",body)
    assert "duet" in caplog.text and "TimeoutError" in caplog.text and "probe" in caplog.text


def test_signed_out_page_still_waits_for_the_owner(tmp_path,monkeypatch):
    async def body(h,c,page,until):
        for state in ("login","verification","wrong","unpaired","occupied"):
            assert state in native.PAUSED
        page.replies["probe"]=dict(state="occupied")
        c.set_phase("checking")
        await until(lambda:c.phase=="occupied")
        await asyncio.sleep(.3)
        assert page.opened==1 and not c.available()
    scenario(tmp_path,monkeypatch,"muse",body)


def test_failure_after_the_click_is_only_reread(tmp_path,monkeypatch):
    async def body(h,c,page,until):
        mid=uid()
        h.post(dict(id=mid,room="muse",body="one click"))
        lost=iter([dict(error="lost")])
        def read(job):
            bad=next(lost,None)
            if bad:return bad
            assert job["manual"]
            return dict(echo=sha("q"),answers=[dict(id=sha("a"),text="ok")])
        page.replies["read"]=read
        await until(lambda:c.state(mid)=="native_replied")
        assert page.ops.count("click")==page.ops.count("prepare")==1 and page.opened==2
        await until(lambda:c.phase=="ready")
    scenario(tmp_path,monkeypatch,"muse",body)


def test_reread_gives_up_but_stays_connected(tmp_path,monkeypatch):
    async def body(h,c,page,until):
        mid=uid()
        h.post(dict(id=mid,room="muse",body="one click"))
        page.replies["read"]=dict(error="lost")
        await until(lambda:c.state(mid)=="native_uncertain" and c.phase=="ready")
        assert page.ops.count("click")==1 and page.ops.count("read")==1+native.REREADS
        c.owner({"readPair":mid})
        assert c.state(mid)=="native_read"
    scenario(tmp_path,monkeypatch,"muse",body)


def test_unclicked_question_is_offered_once_more(tmp_path,monkeypatch):
    async def body(h,c,page,until):
        rid=h.channels.owner(dict(action="create",name="test",participation="all"))["id"]
        mid=h.channels.post("me",rid,"question")["post_id"]
        prepares=iter([dict(error="draft")])
        page.replies["prepare"]=lambda job:next(prepares,None)
        sent=[]
        def click(job):
            sent.append(job["text"])
            return {"clicked":True}
        page.replies["click"]=click
        def read(job):
            tag=native.DUET_TAG.match(job["text"])[1]
            return dict(echo=sha("q"),answers=[dict(id=sha("a"),text=f"〔起{tag}〕ok〔止{tag}〕")])
        page.replies["read"]=read
        await until(lambda:c.state(mid)=="native_replied")
        assert len(sent)==1 and sent[0].count(native.DUET_HEADER)==1 and sent[0].endswith("question")
        # A page that keeps refusing the draft is reported as unsent, never retried forever.
        other=h.channels.post("me",rid,"second")["post_id"]
        page.replies["prepare"]=dict(error="draft")
        page.ops.clear()
        await until(lambda:c.state(other)=="native_failed")
        assert page.ops.count("prepare")==2 and "click" not in page.ops
    scenario(tmp_path,monkeypatch,"duet",body)


def test_waiting_question_survives_a_reconnect_within_its_limit(tmp_path,monkeypatch):
    async def body(h,c,page,until):
        mid,late=uid(),uid()
        h.post(dict(id=mid,room="muse",body="queued"))
        h.post(dict(id=late,room="muse",body="too old"))
        with h.db:h.db.execute("UPDATE messages SET ts=0 WHERE id=?",(late,))
        broken=iter([dict(state="fault")])
        page.replies["probe"]=lambda job:next(broken,None)
        page.replies["read"]=dict(echo=sha("q"),answers=[dict(id=sha("a"),text="ok")])
        await until(lambda:c.state(mid)=="native_replied" and c.state(late)=="native_expired")
        assert page.ops.count("click")==1
    scenario(tmp_path,monkeypatch,"muse",body)


def test_long_work_ends_the_turn_not_the_connection(tmp_path,monkeypatch):
    async def body(h,c,page,until):
        monkeypatch.setattr(native,"WINDOW",1.5,raising=False)
        mid=uid()
        h.post(dict(id=mid,room="duet",body="long job"))
        page.replies["read"]=dict(echo=sha("q"))
        await until(lambda:c.state(mid)=="native_uncertain" and c.phase=="ready")
        assert page.opened==1 and c.available()
    scenario(tmp_path,monkeypatch,"duet",body)


def test_known_message_replaces_a_vanished_witness(tmp_path):
    """The saved row may have been a temporary control. Any exchanged message proves the same chat."""
    h,_,_=setup(tmp_path)
    try:
        c=h.companions["duet"]
        p=enable(c)
        gone=dict(p,last=sha("new"),recent=[sha("answer"),sha("new")],main=True,state="ready")
        assert not c.accept(gone)
        h.insert(uid(),"duet","duet","ok","dm",source="duet-web:"+sha("answer"))
        assert not c.accept(dict(gone,finger=sha("other")))
        assert c.accept(gone) and c.witness==sha("new")
    finally:h.close()


def test_owner_reconnect_may_look_further_back(tmp_path,monkeypatch):
    async def body(h,c,page,until):
        seen=[]
        def probe(job):
            seen.append(job)
            return dict(page.probe,last=sha("x"),recent=[sha("x")],state="ready",main=True)
        page.replies["probe"]=probe
        c.owner({"enabled":True})
        await until(lambda:c.phase=="missing_anchor")
        assert seen[0]["witness"]==sha("before") and seen[0]["seek"]==c.finger
    scenario(tmp_path,monkeypatch,"duet",body)
