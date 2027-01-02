"""No model calls: persistent stream framing, fail-closed checks and room lifecycle."""
import asyncio
import json
import sys
import os
import secrets
import pytest
from hub import Hub,uid
from rooms import Rooms
import cli
from cli import AgentError
import claude_room
from test_rooms import Engine,finish

# Exercise the real pipe reader/writer, including two consecutive responses in one subprocess.
STUB=r"""
import json,sys
thread=sys.argv[1]
memory=[]
for line in sys.stdin:
    e=json.loads(line)
    assert e["session_id"]==thread
    text=e["message"]["content"]
    def emit(**fields):print(json.dumps(dict(session_id=thread,**fields)),flush=True)
    emit(type="system",subtype="init",model="fake-model",apiKeySource="none",permissionMode="dontAsk",
         tools=["Bash"] if text=="badtools" else [],mcp_servers=[])
    if text=="die":sys.exit(1)
    if text=="invalid":
        emit(type="result",subtype="error",is_error=True,result="OAuth token revoked. hidden-string")
        continue
    if text=="other-session":thread="wrong"
    if text=="tool":emit(type="control_request")
    if text.startswith("remember "):memory.append(text[9:])
    emit(type="result",subtype="success",result=",".join(memory) or "empty",usage={"input_tokens":2,"output_tokens":1})
"""

@pytest.fixture
def isolated_cli(monkeypatch):
    original=claude_room.stream_args
    async def ok():return True
    monkeypatch.setattr(claude_room,"status",ok)
    async def launch(*args):
        return await cli.start(sys.executable,["-I","-u","-c",STUB,*args],cli.claude_env(),cli.workdir("test"))
    monkeypatch.setattr(claude_room,"launch",launch)
    monkeypatch.setattr(claude_room,"stream_args",lambda session,instruction:[session])
    return original

def test_pipes_and_errors(isolated_cli):
    args=isolated_cli("test-session","stay local")
    assert args.count("stream-json")==2 and "--no-session-persistence" in args
    assert "--strict-mcp-config" in args and args[args.index("--tools")+1]==""
    async def run():
        s=claude_room.ClaudeSession("test")
        await s.start()
        try:
            one,two=await asyncio.gather(s.ask("remember A"),s.ask("remember B"))
            assert one["body"]=="A" and two["body"]=="A,B" and two["turn"]==2 and two["tokens"]==3
        finally:await s.close()
        for prompt in ("badtools","invalid","other-session","tool","die"):
            c=claude_room.ClaudeSession("test")
            await c.start()
            with pytest.raises(AgentError) as exc:await c.ask(prompt)
            assert "hidden-string" not in str(exc.value) and not c.alive
            if prompt=="invalid":assert "重新登入" in str(exc.value)
    asyncio.run(run())

def test_multi_room_claude(tmp_path,isolated_cli):
    async def run():
        h=Hub(tmp_path)
        r=Rooms(h,Engine)
        r.public_origin="https://demo.example.org"
        policy={"claude":[],"codex":[]}
        async def new(title):
            return (await r.edit(dict(name=title,policy=policy)))["id"]
        def data(room,op,**extra):
            return dict(room=room,action=op,rev=r.config(room)["rev"],**extra)
        async def send(rid,body,mode="group"):
            orig=await r.action(data(rid,"send",id=uid(),body=body,mode=mode))
            await finish(r)
            row=h.db.execute("""SELECT body,info FROM messages m JOIN room_info i ON m.id=i.mid
                              WHERE m.parent=? AND m.author='claude'""",(orig['id'],)).fetchone()
            return (row[0],json.loads(row[1])) if row else (None,None)
        try:
            a,b=await new("A"),await new("B")
            first=await send(a,"@Claude remember ALPHA")
            second=await send(b,"@Claude recall")
            assert first[0]=="ALPHA" and second[0]=="empty"
            sid=first[1]["session"]
            assert sid!=second[1]["session"]
            await send(b,"@Claude remember BETA")
            assert (await send(a,"no mention"))==(None,None)
            assert (await send(a,"@Claude recall"))[0]=="ALPHA"
            private=await send(a,"@Codex @Claude recall","blind")
            assert private[0]=="empty" and private[1]["session"]!=sid
            both=await send(a,"@Codex @Claude recall")
            assert both[0]=="ALPHA" and both[1]["session"]==sid
            codex=r.sessions[a][0]
            await r.action(data(a,"reset",agent="claude"))
            assert a not in r.claude_sessions and r.sessions[a][0] is codex
            assert (await send(a,"@Claude recall"))[0]=="empty"
            claude=r.claude_sessions[a][0]
            await r.action(data(a,"reset",agent="codex"))
            assert a not in r.sessions and r.claude_sessions[a][0] is claude
            await send(a,"@Claude remember PRIVATE")
            invite=await r.action(data(a,"invite",name="Friend"))
            info=await r.join(invite["link"].split("#")[1])
            assert not claude.alive
            person=r.auth(info["ticket"])
            await r.action(data(a,"visitorSettings",id=person["id"],grants={"claude":"ask"}))
            assert (await send(a,"@Claude recall"))[0]=="empty"
            await r.action(dict(action="send",rev=r.config(a)["rev"],body="@Claude remember HUMAN",id=uid()),person)
            assert not r.jobs
            mid=h.db.execute("SELECT id FROM messages WHERE author=?",(person["id"],)).fetchone()[0]
            with pytest.raises(PermissionError):await r.action(dict(action="reset",agent="claude"),person)
            await r.action(data(a,"approve",agent="claude",id=mid))
            await finish(r)
            assert (await send(a,"@Claude recall"))[0]=="HUMAN"
            assert "session" not in json.dumps(r.guest_view(person))
            await r.action(data(a,"remove",id=person["id"]))
            assert (await send(a,"@Claude recall"))[0]=="empty"
            await send(a,"@Claude remember BEFORE")
            await r.edit(dict(name="A",room=a,rev=r.config(a)["rev"],policy={"claude":["docs"]}))
            assert (await send(a,"@Claude recall"))[0]=="empty"
            assert (await send(b,"@Claude recall"))[0]=="BETA"
            assert (await send(a,"@Claude invalid"))==(None,None)
            assert a not in r.claude_sessions and b in r.claude_sessions
            assert (await send(a,"@Claude recall"))[0]=="empty"
            again=await r.action(data(a,"invite",name="Friend"))
            await r.join(again["link"].split("#")[1])
            await send(a,"@Claude remember EXPIRE")
            with h.db:h.db.execute("UPDATE visitors SET until=0 WHERE id=?",(again["id"],))
            await r.expire()
            assert a not in r.claude_sessions
            assert (await send(a,"@Claude recall"))[0]=="empty"
            await r.edit(dict(name="A",room=a,rev=r.config(a)["rev"],policy={},archived=True))
            assert a not in r.claude_sessions
        finally:
            await r.close()
            h.close()
        assert not r.claude_sessions
    asyncio.run(run())

def test_no_api_fallback(monkeypatch):
    monkeypatch.setattr(cli, "claude_exe", lambda: None)
    assert asyncio.run(claude_room.login()) == "missing"
    monkeypatch.setattr(cli, "claude_exe", lambda: "mock-claude.exe")
    class FakeStatus:
        returncode=0
        async def communicate(self):
            return json.dumps(state).encode(),b""
    async def fake(*args,**kwargs):return FakeStatus()
    monkeypatch.setattr(asyncio,"create_subprocess_exec",fake)
    for auth,provider,tier in [("oauth_token","firstParty",None),("api_key","firstParty","max"),
                                ("claude.ai","thirdParty","max"),("claude.ai","firstParty",None)]:
        state={"loggedIn":True,"authMethod":auth,"apiProvider":provider,"subscriptionType":tier}
        with pytest.raises(AgentError):asyncio.run(claude_room.status())
    state={"loggedIn":True,"authMethod":"claude.ai","apiProvider":"firstParty","subscriptionType":"max"}
    assert asyncio.run(claude_room.status())

@pytest.mark.skipif(os.getenv("HUB_VERIFY_CLAUDE_LIVE")!="1",reason="Requires explicit Claude subscription test")
def test_live_claude_rooms(tmp_path):
    """Five tiny synthetic questions, in a disposable Hub with no other agents."""
    async def run():
        h=Hub(tmp_path)
        r=Rooms(h)
        async def ask(rid,question):
            req=await r.action(dict(action="send",room=rid,rev=r.config(rid)["rev"],id=uid(),body="@Claude "+question))
            await finish(r)
            row=h.db.execute("""SELECT m.body,i.info FROM messages m JOIN room_info i ON i.mid=m.id
                WHERE m.parent=? AND m.author='claude'""",(req["id"],)).fetchone()
            if not row:
                error=h.db.execute("SELECT body FROM messages WHERE author='system' AND parent=?",(req["id"],)).fetchone()
                pytest.fail(error[0] if error else "No reply",pytrace=False)
            info=json.loads(row[1])
            print("room",rid[:6],"session",info["session"],"turn",info["turn"],"model",info["model"],"tokens",info["tokens"])
            return row[0],info
        try:
            choices=await r.catalog_claude()
            haiku=next(m for m in choices if m.startswith("claude-haiku-") and "low" in choices[m]["levels"])
            sonnet=next(m for m in choices if m.startswith("claude-sonnet-") and "medium" in choices[m]["levels"])
            a=(await r.edit(dict(name="A",policy={"claude":[]},claudeModel=haiku,claudeEffort="low")))["id"]
            b=(await r.edit(dict(name="B",policy={"claude":[]},claudeModel=sonnet,claudeEffort="medium")))["id"]
            word=secrets.token_hex(6).upper()
            recall="只回答本房先前給你的測試代碼。如果沒看過，請只回答 NONE。"
            answer,first=await ask(a,"請記住本房的測試代碼 "+word+"。只回覆這個代碼。")
            assert word in answer and first["model"]==haiku and first["effort"]=="low"
            other,second=await ask(b,recall)
            assert second["model"]==sonnet and second["effort"]=="medium"
            assert "NONE" in other and word not in other and first["session"]!=second["session"]
            again,third=await ask(a,recall)
            assert word in again and first["session"]==third["session"] and third["turn"]==2
            await r.edit(dict(name="A",policy={"claude":[]},room=a,rev=r.config(a)["rev"],
                              claudeModel=sonnet,claudeEffort="high"))
            after,fourth=await ask(a,recall)
            assert fourth["model"]==sonnet and fourth["effort"]=="high"
            assert "NONE" in after and word not in after and first["session"]!=fourth["session"]
            other_again,fifth=await ask(b,recall)
            assert "NONE" in other_again and second["session"]==fifth["session"] and fifth["turn"]==2
        finally:
            await r.close()
            h.close()
    asyncio.run(run())

