"""Offline checks for guest rights and Neon isolation."""
import asyncio
import json
from types import SimpleNamespace
import pytest
from hub import Hub,uid
from rooms import Rooms
from neon_room import NeonSession,MODEL,command,SETTINGS
from cli import AgentError
from test_rooms import Engine,finish

class TestNeon:
    def test_restrictions(self):
        assert MODEL in command() and "--disable-slash-commands" in command()
        assert "--continue" not in command() and "--resume" not in command()
        assert SETTINGS["toolPermission"]=="strict" and not SETTINGS["useG1Credits"]
        assert {"command(*)","read_file(*)","write_file(*)","mcp(*)","read_url(*)","execute_url(*)"}<=set(SETTINGS["permissions"]["deny"])
        async def reject():
            for event in ("wrong-conversation","tool"):
                s=NeonSession("demo")
                s.thread="test"
                async def drain():pass
                async def read():
                    return dict(event="step_update",step_update=dict(step_type="tool",
                            conversation_id="test" if event=="tool" else "wrong"))
                async def close():s.p=None
                s.read=read;s._close=close
                s.p=SimpleNamespace(returncode=None,stdin=SimpleNamespace(write=lambda *_:None,drain=drain))
                with pytest.raises(AgentError):await s.ask("hi")
                assert not s.alive
        asyncio.run(reject())

    def test_joined_permissions_and_reset(self,tmp_path):
        class Echo:
            def __init__(self,instructions):
                assert "hub-figure" in instructions
                self.alive=True;self.thread=uid();self.model=MODEL;self.turns=0
            async def start(self):pass
            async def ask(self,text,images=()):
                self.turns+=1
                return dict(body=text,turn=self.turns,model=MODEL)
            async def close(self):self.alive=False
        async def run():
            h=Hub(tmp_path)
            r=Rooms(h,Engine,neon_engine=Echo)
            r.public_origin="https://demo.example.org"
            a=await r.edit(dict(name='test',policy={'neon':[],'codex':[]},capacity=1))
            rid=a['id']
            v=r.auth((await r.join(a["links"][0]["link"].split("#")[1],"學生"))["ticket"])
            def data(action,**kw):return dict(action=action,room=rid,rev=r.config(rid)["rev"],**kw)
            async def guest():
                return await r.action(dict(action="send",body="@Neon hello",id=uid(),rev=r.config(rid)["rev"]),v)
            async def access(mode):await r.action(data("visitorSettings",id=v["id"],grants={"neon":mode}))
            assert not (await guest())["messages"][-1]["pending"]
            await finish(r)
            await access("ask")
            assert (await guest())["messages"][-1]["pending"]==["Neon"]
            await access("deny")
            assert r.guest_view(v)["messages"][-1]["declined"]
            with pytest.raises(ValueError):await guest()
            await access("auto")
            await guest();await finish(r)
            s=r.neon_sessions[rid][0]
            assert r.guest_view(v)["messages"][-1]["body"]=="hello"
            await guest();await finish(r)
            assert s.turns==3
            await r.action(data("send",body="@Neon @Codex secret",mode="blind",id=uid()))
            await finish(r)
            assert s.turns==3 and 'secret' not in json.dumps(r.guest_view(v))
            await r.action(data("reset",agent="neon"))
            assert not s.alive
            await access("ask")
            assert (await guest())["messages"][-1]["pending"]==["Neon"]
            await r.close();h.close()
        asyncio.run(run())


def test_neon_effort_per_room(tmp_path):
    import neon_room
    levels=["low","medium","high","xhigh"]
    assert list(neon_room.MODELS)==levels
    for level in levels:
        argv=command(level)
        assert argv[argv.index("--model")+1]=="gemini-4-neon-"+level
        assert json.loads(argv[argv.index("--settings")+1])==SETTINGS
    with pytest.raises(AgentError): command("ultra")

    class Echo:
        def __init__(self,instructions):
            self.alive=False
            self.thread=uid()
            self.turns=0
        async def start(self):
            self.model=neon_room.MODELS[self.effort]
            self.alive=True
        async def ask(self,text,images=()):
            self.turns+=1
            return dict(body=self.effort,model=self.model,effort=self.effort,turn=self.turns)
        async def close(self):self.alive=False

    async def run():
        h=Hub(tmp_path)
        r=Rooms(h,Engine,neon_engine=Echo)
        r.public_origin="https://demo.example.org"
        assert r.catalog()["neon"]["efforts"]==levels
        assert r.config("lounge")["neonEffort"]=="medium"
        opts=dict(name="room",policy={"neon":[],"codex":[]})
        for bad in ("ultra","HIGH","",[],None,4):
            with pytest.raises(ValueError):await r.edit(dict(opts,neonEffort=bad))
        with pytest.raises(ValueError):await r.edit(dict(opts,policy={},neonEffort="high"))
        a=await r.edit(dict(opts,neonEffort="low",capacity=1))
        rid=a["id"]
        b=(await r.edit(dict(opts,neonEffort="high")))["id"]
        v=r.auth((await r.join(a["links"][0]["link"].split("#")[1],"Guest"))["ticket"])
        with pytest.raises(PermissionError):
            await r.action(dict(action="edit",neonEffort="high"),v)
        def packet(op,room=rid,**kw):
            return dict(action=op,room=room,rev=r.config(room)["rev"],**kw)
        await r.action(packet("visitorSettings",id=v["id"],grants={"neon":"auto"}))
        await r.action(packet("send",body="@Neon @Codex A",id=uid()))
        with pytest.raises(ValueError,match="本輪"):
            await r.edit(dict(opts,room=rid,rev=r.config(rid)["rev"],neonEffort="high"))
        await finish(r)
        first=r.neon_sessions[rid][0]
        codex=r.sessions[rid][0]
        assert first.model=="gemini-4-neon-low"
        await r.action(packet("send",room=b,body="@Neon B",id=uid()))
        await finish(r)
        other=r.neon_sessions[b][0]
        assert other.model=="gemini-4-neon-high"
        await r.edit(dict(opts,room=rid,rev=r.config(rid)["rev"]))
        assert first.alive and r.config(rid)["neonEffort"]=="low"
        old=dict(opts,room=rid,rev=r.config(rid)["rev"],neonEffort="xhigh")
        await r.edit(old)
        with pytest.raises(ValueError):await r.edit(old)
        assert not first.alive and rid not in r.neon_sessions
        assert r.sessions[rid][0] is codex and r.neon_sessions[b][0] is other and other.alive
        await r.action(dict(action="send",rev=r.config(rid)["rev"],body="@Neon C",id=uid()),v)
        await finish(r)
        fresh=r.neon_sessions[rid][0]
        assert fresh.model=="gemini-4-neon-xhigh" and fresh.turns==1
        assert r.guest_view(v)["messages"][-1]["body"]=="xhigh"
        await r.action(packet("send",body="@Neon @Codex D",mode="blind",id=uid()))
        await finish(r)
        assert fresh.turns==1 and h.db.execute(
            "SELECT body FROM messages WHERE room=? AND author='neon' ORDER BY seq DESC LIMIT 1",(rid,)
        ).fetchone()[0]=="xhigh"
        await r.close();h.close()
        h=Hub(tmp_path)
        r=Rooms(h,Engine,neon_engine=Echo)
        r.public_origin="https://demo.example.org"
        assert r.config(rid)["neonEffort"]=="xhigh" and r.config(b)["neonEffort"]=="high"
        assert not h.db.execute("PRAGMA foreign_key_check").fetchall()
        await r.close();h.close()
    asyncio.run(run())


def test_neon_init_must_match(tmp_path,monkeypatch):
    import neon_room
    monkeypatch.setattr(neon_room.cli,"agy_exe",lambda:tmp_path/"fake.exe")
    monkeypatch.setattr(neon_room.cli,"workdir",lambda name:tmp_path)
    async def scenario():
        for model,mode in [("gemini-4-neon-medium","strict"),("gemini-4-neon-high","default"),
                           ("gemini-4-neon-high","strict")]:
            async def spawn(*args,**kwargs):
                assert args[args.index("--model")+1]=="gemini-4-neon-high"
                stream=asyncio.StreamReader()
                stream.feed_data(json.dumps(dict(event="init",conversation_id=uid(),
                    init=dict(model=model,permission_mode=mode))).encode()+b"\n")
                stream.feed_eof()
                return SimpleNamespace(stdout=stream,stdin=None,returncode=0)
            monkeypatch.setattr(asyncio,"create_subprocess_exec",spawn)
            session=NeonSession("test")
            session.effort="high"
            if mode=="strict" and model=="gemini-4-neon-high":
                await session.start()
                assert session.model==model
                await session.close()
            else:
                with pytest.raises(AgentError,match="模型或工具權限不符"):await session.start()
                assert session.p is None and session.thread is None
    asyncio.run(scenario())
