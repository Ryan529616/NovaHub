"""Network-free regression tests for group permissions and reader privacy."""
import asyncio
import json
from unittest.mock import patch
import testweb as httpx
import pytest
from hub import Hub,uid
from rooms import Rooms,guest_app,GUEST_PORT
from server import web_app,local_guard
from test_rooms import Engine,finish
from pathlib import Path
import research

class Probe(Engine):
    launched=[]
    async def ask(self,q,images=()):
        Probe.launched.append((self,self.instruction,q))
        return dict(body="private answer",sources={},tokens=7)

async def create(root):
    h=Hub(root)
    r=Rooms(h,Probe,Probe);r.public_origin="https://demo.example.org"
    x=await r.edit(dict(name="A",policy={"codex":[],"claude":[],"dot":[]},capacity=3))
    b=await r.edit(dict(name="B",policy={"codex":[]},capacity=1))
    async def join(room,name):
        return (await r.join(room["links"][0]["link"].split("#")[1],name))["ticket"]
    one=await join(x,"一");two=await join(x,"二");other=await join(b,"三")
    return h,r,x["id"],one,two,other

def test_per_message_reads_and_typing(tmp_path):
    asyncio.run(presence(tmp_path))

async def presence(root):
    h,r,rid,one,two,other=await create(root)
    owner="http://127.0.0.1:8780"
    origin=r.public_origin
    guest=local_guard(guest_app(r,Path.cwd()),GUEST_PORT,origin)
    async with httpx.AsyncClient(transport=httpx.ASGITransport(app=guest),base_url=origin,
        headers={"origin":origin,"X-Agent-Hub":"1"}) as g,httpx.AsyncClient(transport=httpx.ASGITransport(app=web_app(h,classroom=r)),
        base_url=owner,headers={"origin":owner,"X-Agent-Hub":"1"}) as o:
        async def visit(k,op="state",want=200,**fields):
            res=await g.post("/hub/class",headers={"Authorization":"Bearer "+k},json=dict(action=op,**fields))
            assert res.status_code==want
            return res.json()
        def state():
            v=h.state(rid);r.decorate(v,rid);return v
        def packet(action,**kw):
            return dict(room=rid,rev=r.config(rid)["rev"],action=action,**kw)
        await r.action(packet("visitorSettings",id=r.auth(one)["id"],nickname="私下暱稱",grants={}))
        await visit(one,"presence",typing=True)
        assert state()["typing"]==["私下暱稱"] and (await visit(two))["typing"]==["一"]
        assert not (await visit(one))["typing"] and not (await visit(other))["typing"]
        await visit(one,"presence",403,room=rid,typing=True)
        await visit(one,"presence",400,body="secret",typing=True)
        await visit(one,"presence",400,typing=1)
        r.presence.typing[rid,r.auth(one)["id"]]=0
        assert not state()["typing"]
        res=await o.post("/hub/class",json=dict(action="presence",room=rid,typing=True))
        assert res.status_code==200 and (await visit(two))["typing"]==["我"]
        mids=[uid(),uid()]
        for mid in mids:await r.action(packet("send",id=mid,body="hi"))
        assert not (await visit(two))["typing"]
        await visit(one)
        assert not state()["messages"][0]["readBy"]
        await visit(one,"presence",read=[mids[1],mids[1]])
        first=state()["messages"][1]["readBy"]
        assert first[0]["name"]=="私下暱稱" and state()["messages"][1]["readTotal"]==2
        assert not state()["messages"][0]["readBy"]
        await visit(other,"presence",read=mids)
        await visit(one,"presence",read=[mids[1]])
        assert state()["messages"][1]["readBy"]==first
        assert "私下暱稱" not in json.dumps(await visit(two),ensure_ascii=False)
        await visit(two,"send",id=uid(),body="hello",rev=r.config(rid)["rev"])
        m=state()["messages"][-1]
        await o.post("/hub/class",json=dict(action="presence",room=rid,read=[m["id"]]))
        assert (await visit(two))["messages"][-1]["readBy"][0]["name"]=="我"
        await r.action(packet("remove",id=r.auth(one)["id"]))
        await visit(one,"presence",403,typing=True)
        assert state()["messages"][1]["readBy"]==first
        assert state()["messages"][1]["readTotal"]==2
    await r.close();h.close()

def test_one_shot(tmp_path):
    asyncio.run(check_grants(tmp_path))

async def check_grants(root):
    h,r,rid,one,two,other=await create(root);p=r.auth(one)
    def owner(op,**kwargs):
        return r.action(dict(action=op,room=rid,rev=r.config(rid)["rev"],**kwargs))
    await owner("visitorSettings",id=p["id"],grants={"codex":"auto","claude":"deny"})
    async def post(req,body="@Codex hello",key=None):
        return await r.action(dict(action="send",rev=r.config(rid)["rev"],id=key or uid(),requests=req,body=body),p)
    await post({});await finish(r)
    original=r.sessions[rid][0]
    for req in ({"codex":{"shell":True}},{"dot":{"calc":True}},{"codex":{"calc":"yes"}},
                {"codex":{"page":"file:///tmp/x"}},{"dot":{"page":"https://example.org/"}}):
        with pytest.raises(ValueError):await post(req)
    with pytest.raises(ValueError):await post({"claude":{"search":"ok"}},"@Claude ask")
    req={"calc":True,"page":"https://example.org/"}
    key=uid()
    with patch("research.lookup",return_value=[dict(title="source",url=req["page"],excerpt="extracted")]) as lookup:
        await post({"codex":req},key=key)
        await post({"codex":req},key=key)
        with pytest.raises(ValueError):await post({"codex":{"calc":True}},key=key)
        mid=r.guest_view(p)["messages"][-1]["id"]
        assert not r.jobs and lookup.call_count==0
        with pytest.raises(PermissionError):await r.action(dict(action="approve",id=mid),p)
        with pytest.raises(ValueError):await owner("approve",agent="codex",id=mid)
        with pytest.raises(ValueError):await owner("approve",agent="codex",id=mid,request={"calc":True},decision="share")
        await owner("approve",agent="codex",id=mid,request=req,decision="review")
        with pytest.raises(ValueError):await owner("approve",agent="codex",id=mid,request=req,decision="share")
        await finish(r)
        lookup.assert_called_once_with("page","https://example.org/")
        session,rules,text=Probe.launched[-1]
        assert session is not original and not session.alive and "extracted" in text and "calculate" in rules
        assert r.sessions[rid][0] is original and not r.config(rid)["policy"]["codex"]
        result=h.state(rid);r.decorate(result,rid)
        answer=result["messages"][-1]
        assert answer["info"]["links"][0]["title"]=="source" and answer["canPublish"]
        assert r.guest_view(p)["messages"][-1]["reviewing"]==["Codex"]
        assert not any(m["id"]==answer["id"] for m in r.guest_view(r.auth(two))["messages"])
        await owner("publish",id=answer["id"])
        assert r.guest_view(p)["messages"][-1]["links"][0]["title"]=="source"
        await post({"codex":req})
        mid=r.guest_view(p)["messages"][-1]["id"]
        await owner("decline",id=mid,agent="codex")
        assert lookup.call_count==1
        await post({"codex":req})
        mid=r.guest_view(p)["messages"][-1]["id"]
        await owner("approve",id=mid,agent="codex",request=req,decision="share")
        await finish(r)
        assert lookup.call_count==2 and r.guest_view(r.auth(two))["messages"][-1]["body"]=="private answer"
        assert not r.guest_view(r.auth(other))["messages"]
    await r.close();h.close()

def test_only_public_web():
    for url in ("file:///a","http://example.org/","https://example.org:9000","https://localhost/","https://127.0.0.1/",
                "https://example.org@host.org","https://[::1]","https://test.ts.net/","https://host.org\nx"):
        with pytest.raises(research.LookupError):research.parse_url(url)
    for address in ("127.0.0.1","192.168.2.2","10.0.0.1","169.254.169.254","100.64.0.1","224.0.0.1","0.0.0.0"):
        with patch("socket.getaddrinfo",return_value=[(None,None,None,None,(address,443))]):
            with pytest.raises(research.LookupError):research.public_address("example.org")
    with patch("research.fetch",return_value=("https://example.org/","text/html","<title>Title</title><script>secret</script><p>real</p>")):
        context,links=research.gather({"page":"https://example.org/"})
        assert "real" in context and "secret" not in context and "real" not in str(links)
