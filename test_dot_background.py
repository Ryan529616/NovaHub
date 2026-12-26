"""Synthetic messages only. Fixture.exe answers every page request from local files."""
import asyncio
import contextlib
import os
from pathlib import Path

import pytest

import dot_background as bg
from hub import Hub, uid
from test_dot_direct import setup, sha


def test_switching_and_interruption(tmp_path,monkeypatch):
    monkeypatch.setattr(bg,"EXE",Path(__file__))
    h,d,base=setup(tmp_path)
    try:
        poll=dict(base,op="poll",state="ready",last=sha("anchor"))
        assert d.step(poll)=={"state":"idle"}
        d.owner({"background":True})
        assert d.step(dict(poll,finger=sha("other")))=={"state":"wrong"}
        d.background.phase_to("standby")
        mid=uid()
        h.post({"id":mid,"room":"dot","body":"owner"})
        assert d.background.needs_browser()
        with pytest.raises(ValueError):d.owner({"background":False})
        d.background.phase_to("starting")
        job=d.step(poll)
        assert job["text"]=="owner"
        assert d.step(dict(base,op="arm",ticket=job["ticket"]))=={"ok":True}
        with pytest.raises(ValueError):d.owner({"background":False})
        d.recover()
        assert d.state(mid)=="dot_uncertain"
    finally:h.close()


@pytest.mark.skipif(os.environ.get("HUB_DOT_FIXTURE")!="1",reason="Needs the local WebView2 fixture build")
def test_real_hidden_webview(tmp_path,monkeypatch):
    exe=bg.EXE.with_name("Fixture.exe")
    assert exe.is_file()
    monkeypatch.setattr(bg,"EXE",exe)
    monkeypatch.setattr(bg,"IDLE",3)
    h=Hub(tmp_path);d=h.direct
    async def run():
        with h.db:
            d.background.select(True)
            h.db.execute("INSERT OR REPLACE INTO dot_direct_config VALUES(1,1)")
        worker=d.background
        task=asyncio.create_task(worker.run())
        async def wait(predicate,limit=35):
            async with asyncio.timeout(limit):
                while not predicate():
                    if task.done():task.result()
                    assert worker.phase not in bg.PAUSED|{"fault"},worker.phase
                    await asyncio.sleep(.25)
        try:
            await wait(lambda:worker.phase=="standby")
            assert worker.proc is None and d.pin==sha("/dots/ab12~cd34|"+"0"*32+"~"+"1"*32)
            mid=uid()
            text='測試 🐦 "quotes" </script> 53 × 7'
            h.post(dict(room="dot",body=text,id=mid))
            await wait(lambda:d.state(mid)=="dot_replied")
            assert [r[0] for r in h.db.execute("SELECT body FROM messages WHERE parent=? ORDER BY seq",(mid,))]==["收到｜"+text,"原生第二段"]
            await wait(lambda:worker.phase=="standby")
        finally:
            task.cancel()
            with contextlib.suppress(asyncio.CancelledError):await task
    try:asyncio.run(run())
    finally:h.close()
