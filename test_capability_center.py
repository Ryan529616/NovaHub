"""Isolated guest/owner, deliberately no external traffic."""
import asyncio
import json
import pytest
from unittest.mock import patch
from hub import Hub,uid
import capabilities as cap
from rooms import Rooms
from test_rooms import Engine,finish
import research

class Native(Engine):
    """Asks for Hub tools in the one JSON form that every agent uses."""
    async def ask(self,q,images=()):
        if "Hub 已處理本題" in q:
            result=json.loads(q.split("\n",1)[1])
            if self.again:
                self.again=False
                return dict(body=self.call)
            return dict(body="result "+str(result))
        if "ordinary" in q:return dict(body="normal")
        name,query=("calculate","6*7") if "calc" in q else ("read_public_page","https://example.org/")
        self.call=json.dumps({"hub_tool":name,"arguments":{"query":query}})
        self.again="duplicate" in q
        return dict(body=self.call)

class Text:
    def __init__(self,instructions):
        self.thread=uid();self.alive=True
        assert "hub_tool" in instructions
    async def start(self):pass
    async def close(self):self.alive=False
    async def ask(self,q,images=()):
        if "Hub 已處理本題" in q:
            assert "public snippet" in q
            return dict(body="source [1]",tokens=5)
        return dict(body=json.dumps({"hub_tool":"read_public_page","arguments":{"query":"https://example.org/"}}),tokens=3)

class Fixture:
    async def start(self,p):
        self.h=Hub(p)
        self.r=Rooms(self.h,Native,Text,Text);self.r.public_origin="https://demo.example.org"
        a=await self.r.edit(dict(name="A",policy={"codex":[],"claude":[],"neon":[]},capacity=2))
        self.rid=a["id"]
        self.b=(await self.r.edit(dict(name="B",policy={"codex":[]})))["id"]
        token=a["links"][0]["link"].split("#")[1]
        self.g=self.r.auth((await self.r.join(token,"訪客"))["ticket"])
        self.other=self.r.auth((await self.r.join(token,"好友"))["ticket"])
    def owner(self,action,**kw):
        rid=kw.pop("room",self.rid)
        return self.r.action(dict(action=action,room=rid,rev=self.r.config(rid)["rev"],**kw))
    async def post(self,a="codex",question="read https://example.org/"):
        data=await self.r.action(dict(action="send",rev=self.r.config(self.rid)["rev"],id=uid(),body="@"+a+" "+question),self.g)
        return data["messages"][-1]["id"]
    async def pending(self,mid):
        async with asyncio.timeout(2):
            while not self.r.center.for_owner(mid):await asyncio.sleep(.01)
        return self.r.center.for_owner(mid)[0]
    def act(self,item,decision,**other):
        return self.owner("toolDecision",agent=item["agent"],id=item["mid"],ticket=item["ticket"],decision=decision,**other)
    def state(self,mid):
        return self.h.db.execute("select state from deliveries where mid=?",(mid,)).fetchone()[0]
    async def close(self):
        await self.r.close()
        self.h.close()

def fake(k,q):
    return [dict(title="Public",url=q,excerpt="public snippet")]

@pytest.mark.parametrize("agent",cap.LOCAL)
def test_propose_and_continue(tmp_path,agent):
    async def run():
        f=Fixture();await f.start(tmp_path)
        with patch("research.lookup",side_effect=fake) as get:
            mid=await f.post(agent,"duplicate https://example.org/")
            i=await f.pending(mid)
            assert get.call_count==0 and f.state(mid)=="tool_approval"
            assert i["cap"]=="page" and f.r.job_limit._value==3
            assert i["ticket"] not in json.dumps(f.r.guest_view(f.other))
            with pytest.raises(PermissionError):
                await f.r.action(dict(action="toolDecision",ticket=i["ticket"],decision="share"),f.g)
            with pytest.raises(ValueError):await f.act(i,"share",room=f.b)
            await f.act(i,"review")
            with pytest.raises(ValueError):await f.act(i,"share")
            await finish(f.r)
            assert get.call_count==1 and f.state(mid)=="replied"
            assert not f.r.sessions and not f.r.claude_sessions and not f.r.neon_sessions
            assert f.r.config(f.rid)["policy"][agent]==[]
            assert f.r.guest_view(f.g)["messages"][-1]["reviewing"]
            response=f.h.db.execute("SELECT id,author FROM messages WHERE parent=? AND author=?",(mid,agent)).fetchone()
            assert response["author"]==agent
            await f.owner("publish",id=response["id"])
            assert f.r.guest_view(f.other)["messages"][-1]["links"][0]["url"]=="https://example.org/"
            mid=await f.post(agent)
            i=await f.pending(mid)
            await f.act(i,"share")
            await finish(f.r)
            assert get.call_count==2 and f.r.guest_view(f.g)["messages"][-1]["bot"]
        await f.close()
    asyncio.run(run())

@pytest.mark.parametrize("op",["deny","timeout","remove","block","revoke","shutdown"])
def test_no_late_execution(tmp_path,op,monkeypatch):
    if op=="timeout":monkeypatch.setattr(cap,"WAIT_SECONDS",.15)
    async def run():
        f=Fixture();await f.start(tmp_path)
        with patch("research.lookup",side_effect=fake) as call:
            mid=await f.post()
            item=await f.pending(mid)
            if op=="deny":await f.act(item,"deny")
            if op=="remove":await f.owner("remove",id=f.g["id"])
            if op=="revoke":await f.owner("visitorSettings",id=f.g["id"],grants={"codex":"deny"})
            if op=="block":await f.owner("capability",agent="codex",cap="page",setting="deny")
            if op=="shutdown":await f.r.close()
            await asyncio.gather(*list(f.r.jobs.values()),return_exceptions=True)
            assert not call.called and not f.r.center.pending
            assert f.state(mid) in ("declined","interrupted")
            with pytest.raises(ValueError):await f.act(item,"share")
            assert f.r.job_limit._value==3
        await f.close()
    asyncio.run(run())

def test_granted_and_blocked(tmp_path):
    async def run():
        f=Fixture();await f.start(tmp_path)
        with patch("research.lookup",side_effect=fake) as get:
            assert f.r.permissions(f.g["id"])["codex"]=="auto"
            mid=await f.post(question="ordinary")
            await finish(f.r)
            assert f.state(mid)=="replied" and f.r.guest_view(f.g)["messages"][-1]["body"]=="normal"
            await f.owner("capability",agent="codex",cap="page",setting="auto")
            mid=await f.post()
            await finish(f.r)
            assert f.state(mid)=="replied" and not f.r.center.pending and get.call_count==1
            assert not f.r.config(f.b)["policy"]["codex"]
            mid=await f.post(question="read another web page")
            i=await f.pending(mid)
            assert i["external"]
            await f.act(i,"deny");await finish(f.r)
            assert get.call_count==1
            await f.owner("capability",agent="codex",cap="page",setting="deny")
            mid=await f.post()
            await finish(f.r)
            assert f.state(mid)=="declined" and get.call_count==1
            with pytest.raises(ValueError):
                await f.r.action(dict(action="send",rev=f.r.config(f.rid)["rev"],id=uid(),body="@codex read",
                                     requests={"codex":{"page":"https://example.org/"}}),f.g)
            await f.owner("capability",agent="codex",cap="calc",setting="auto")
            mid=await f.post(question="calc")
            await finish(f.r)
            assert "42" in f.r.guest_view(f.g)["messages"][-1]["body"]
            await f.owner("visitorSettings",id=f.g["id"],grants={"codex":"ask","neon":"deny"})
            await f.owner("capability",agent="codex",cap="calc",setting="ask")
            mid=await f.post(question="ordinary")
            assert f.state(mid)=="approval"
            with pytest.raises(ValueError):await f.post("neon")
        await f.close()
    asyncio.run(run())

def test_constrained_protocol():
    assert cap.parse_call('{"hub_tool":"calculate","arguments":{"query":"2+2"}}')[0]=="calculate"
    assert cap.parse_call('examples: {"hub_tool":"calculate"}') is None
    assert not cap.public_input("page","https://example.org/","https://example.org/not-the-same")
    assert not cap.public_input("search","old notes","please search")
    assert not cap.public_input("search","key=abcdef","key=abcdef")
    assert cap.public_input("papers","BERT","找 BERT 論文")
    with pytest.raises(cap.Stopped):cap.bound_query("calc",{"query":"1+1","other":"unsafe"})
    with pytest.raises(research.LookupError):cap.bound_query("page",{"query":"https://127.0.0.1/"})

