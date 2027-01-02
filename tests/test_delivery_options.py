"""Offline checks for desktop queue ownership, stream guards and room preferences."""
import asyncio
import time
import pytest
import claude_room
from hub import Hub, uid
from rooms import Rooms
from test_rooms import Engine, finish
from cli import AgentError

def test_choices():
    m=dict(value="default",resolvedModel="claude-model-1",supportsEffort=True,
           supportedEffortLevels=["low","medium","not-a-level"])
    assert claude_room.choices({"models":[m]})["default"]["levels"]==["default","low","medium"]
    assert claude_room.selection("default","default")==[]
    assert claude_room.selection("claude-model-1","low")==["--model","claude-model-1","--effort","low"]
    with pytest.raises(AgentError):claude_room.selection("--help","medium")
    with pytest.raises(AgentError):claude_room.selection("default","unexpected")

def test_independent_switch(tmp_path):
    class Local:
        def __init__(self,instruction):
            self.thread=uid();self.alive=True;self.turns=0;self.model=None
        async def start(self): self.model=self.choice
        async def ask(self,text,images=()):
            self.turns+=1
            return dict(body=text,model=self.choice,effort=self.effort)
        async def close(self):self.alive=False
    async def run():
        h=Hub(tmp_path)
        r=Rooms(h,Engine,Local)
        r.claude_models_at=time.monotonic()+300
        r.claude_models={"claude-model-1":{"levels":["default","low"]}}
        base=dict(name="room",policy=dict(claude=[],codex=[]))
        rid=(await r.edit(base))["id"]
        def data(**kw):return dict(room=rid,rev=r.config(rid)["rev"],**kw)
        await r.action(data(action="send",id=uid(),body="@Claude @Codex check"))
        await finish(r)
        old=r.claude_sessions[rid][0];codex=r.sessions[rid][0]
        for model,effort in (("claude-model-1","max"), ("bad","low"), (None,"low")):
            with pytest.raises(ValueError):
                await r.edit(data(**base,claudeModel=model,claudeEffort=effort))
            assert old.alive
        await r.edit(data(**base,claudeModel="claude-model-1",claudeEffort="low"))
        assert not old.alive and r.sessions[rid][0] is codex
        await r.action(data(action="send",id=uid(),body="@Claude check"))
        await finish(r)
        current=r.claude_sessions[rid][0]
        assert current.model=="claude-model-1" and current.effort=="low"
        await r.edit(data(**base))
        assert r.claude_sessions[rid][0] is current
        await r.close();h.close()
        h=Hub(tmp_path)
        r=Rooms(h,Engine,Local)
        assert r.config(rid)["claudeEffort"]=="low"
        assert r.config(rid)["claudeModel"]=="claude-model-1"
        await r.close();h.close()
    asyncio.run(run())
