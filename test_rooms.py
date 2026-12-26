"""Exercise the same room service as the owner UI and public guest gateway."""
import asyncio
import base64
from uuid import uuid4
import testweb as httpx
import pytest

import agent_access
import attachments
from hub import Hub,ROOT,uid
from rooms import Rooms
from server import web_app,local_guard
from rooms import GUEST_PORT,guest_app
from test_uploads import PNG,item

ORIGIN="https://demo.example.org"


class Engine:
    """Stands in for one agent's program. It answers at once and remembers what it was given."""
    choice=effort="default"
    model="stub"

    def __init__(self,instruction):
        self.instruction=instruction
        self.thread=uuid4().hex
        self.questions,self.images=[],[]
        self.turns,self.alive=0,False

    async def start(self):self.alive=True

    async def ask(self,question,images=()):
        self.questions.append(question)
        self.images+=images
        self.turns+=1
        return dict(body="answer",model=self.model,effort=self.effort,turn=self.turns,tokens=70)

    async def close(self):self.alive=False


async def finish(r):
    await asyncio.gather(*list(r.jobs.values()))
    await asyncio.sleep(0)

def test_two_rooms_two_guests(tmp_path):
    asyncio.run(scenario(tmp_path))

async def scenario(p):
    h=Hub(p)
    r=Rooms(h,Engine,Engine)
    origin=ORIGIN
    r.public_origin=origin
    def client(app,base):
        return httpx.AsyncClient(transport=httpx.ASGITransport(app=app),base_url=base,
            headers={"origin":base,"x-agent-hub":"1"})
    host=client(web_app(h,classroom=r),"http://127.0.0.1:8780")
    g=client(local_guard(guest_app(r,ROOT),GUEST_PORT,origin),origin)
    async with host,g:
        async def owner(op,code=200,**d):
            res=await host.post("/hub/class",json=dict(action=op,**d))
            assert res.status_code==code,(op,res.text[:200])
            return res.json()
        async def visitor(k,op,code=200,**d):
            res=await g.post("/hub/class",headers={"Authorization":"Bearer "+k} if k else {},json=dict(action=op,**d))
            assert res.status_code==code,(op,res.status_code)
            return res.content if op=="file" and code==200 else res.json()
        async def join(link):
            token=link["link"].split("#")[-1]
            key=(await visitor("","join",token=token))["ticket"]
            await visitor("","join",403,token=token)
            return key
        async def state(rid):
            return (await host.get("/hub/state?room="+rid)).json()
        def data(rid):return dict(room=rid,rev=r.config(rid)["rev"])
        a=await owner("edit",name="A",policy={"codex":["images"],"claude":[]},invite=["甲","乙"])
        b=await owner("edit",name="B",policy={"codex":["docs"]},invite=["丙"])
        ar,br=a["id"],b["id"]
        oldmid=uid()
        await owner("send",**data(ar),body="過往私密記錄",id=oldmid)
        await owner("edit",400,**data(ar),name="拒絕",policy={"dot":["shell"]})
        await owner("edit",400,**data(ar),name="拒絕",policy={"dot":["docs"]})
        await owner("edit",400,name="失敗回滾",policy={},invite=["重複","重複"])
        assert not h.db.execute("SELECT 1 FROM rooms WHERE name='失敗回滾'").fetchone()
        one=await join(a["links"][0]); three=await join(b["links"][0])
        assert not (await visitor(one,"state"))["messages"]
        await owner("send",**data(ar),body="只有甲",id=uid(),files=[item("x.txt",b"private")])
        first=(await visitor(one,"state"))["messages"][0]["files"][0]["id"]
        two=await join(a["links"][1])
        assert not (await visitor(two,"state"))["messages"]
        await owner("send",400,**data(ar),body="@Codex 不應轉寄",id=uid(),parent=oldmid)
        assert await visitor(one,"file",id=first)==b"private"
        for k in [two,three]: await visitor(k,"file",403,id=first)
        for op in ["edit","approve","invite","publish","remove","reset"]:
            await visitor(one,op,403,**data(ar))
        await visitor(one,"send",403,**data(br),body="cross",id=uid())
        await visitor(one,"send",400,rev=data(ar)["rev"],body="@Muse",id=uid())
        await visitor(one,"send",400,rev=data(ar)["rev"],body="x",id=uid(),author="me")
        await owner("visitorSettings",**data(ar),id=r.auth(one)["id"],grants={"codex":"ask"})
        filedata=[item("圖.png",PNG),item("私密.txt",b"FILE_TEXT")]
        d=dict(rev=data(ar)["rev"],body="@Codex 問題",files=filedata,id=uid())
        for _ in range(2): await visitor(one,"send",**d)
        assert not r.jobs and not r.sessions
        question=(await state(ar))["messages"][-1]
        assert question["status"]=={"codex":"approval"}
        mid=question["id"]
        await owner("approve",400,**data(br),id=mid,agent="codex")
        await owner("approve",**data(ar),id=mid,agent="codex")
        await owner("approve",400,**data(ar),id=mid,agent="codex")
        await owner("decline",400,**data(ar),id=mid,agent="codex")
        await finish(r)
        s=r.sessions[ar][0]
        assert s.images==[("image/png",base64.b64decode(PNG) if isinstance(PNG,str) else PNG)] and "FILE_TEXT" not in s.questions[0]
        await owner("send",**data(ar),id=uid(),body="@Codex @Claude 秘密比較",mode="blind")
        await finish(r)
        assert r.sessions[ar][0] is s and "秘密比較" not in str(s.questions)
        assert "秘密比較" not in str(await visitor(one,"state"))
        assert len((await visitor(two,"state"))["messages"])==2
        assert not (await visitor(three,"state"))["messages"]
        await owner("send",**data(br),id=uid(),body="@Codex 請看附件",files=filedata)
        await finish(r)
        other=r.sessions[br][0]
        assert s is not other and not other.images and "FILE_TEXT" in other.questions[0]
        await owner("edit",**data(ar),name="改名",policy={"codex":[],"muse":[]})
        assert ar not in r.sessions and not s.alive and r.sessions[br][0] is other
        await owner("send",**data(ar),body="@Codex 新題",files=filedata,id=uid())
        await finish(r)
        assert not r.sessions[ar][0].images and r.sessions[ar][0].questions==[
            "新題\n本題另有未開放的附件，可向 Hub 申請：read_current_documents, read_current_images"]
        await owner("remove",**data(ar),id=a["links"][0]["id"])
        await visitor(one,"state",403)
        await visitor(one,"file",403,id=first)
        assert (await visitor(two,"state"))["title"]=="改名"
        assert (await visitor(three,"state"))["title"]=="B"
        assert ar not in r.sessions
        await owner("edit",**data(ar),name="已封存",archived=True,policy={})
        await visitor(two,"state",403)
        assert (await host.post("/hub/send",json=dict(room=ar,body="x",id=uid()))).status_code==400
        assert (await host.post("/hub/room",json=dict(room=br,name="x",members=[]))).status_code==400
        assert (await g.get("/hub/state")).status_code in (403,404)
        assert (await g.post("/hub/class",json=dict(action="state"),headers={"origin":"https://invalid.example"})).status_code==403
    await r.close();h.close()
    h=Hub(p);r=Rooms(h,Engine)
    assert r.auth(three)["room"]==br and r.config(br)["policy"]=={"codex":["docs"]}
    with pytest.raises(PermissionError): r.auth(one)
    h.close()

def test_tools():
    assert agent_access.calculate({"query":"4e-3*2000"})==8
    for query in ["open('x')","1/0","2**4","1e1000"]:
        with pytest.raises(ValueError):agent_access.calculate(dict(query=query))
    assert all(not agent_access.ALLOWED[a] for a in agent_access.RELAY)


def test_private_agents_belong_to_the_owner(tmp_path):
    from test_dot_direct import setup,sha
    from test_native_companion import enable
    async def run():
        h,d,base=setup(tmp_path);r=Rooms(h,Engine);r.public_origin=ORIGIN
        try:
            d.step(dict(base,op="poll",state="ready",last=sha("start")))
            enable(h.companions["muse"])
            cfg=await r.edit(dict(name="示範",policy={"dot":[],"muse":[],"codex":[]},invite=["訪客"]))
            rid=cfg["id"]
            v=await r.join(cfg["links"][0]["link"].split("#")[1]); person=r.auth(v["ticket"])
            def packet(op,**d):return dict(action=op,room=rid,rev=r.config(rid)["rev"],**d)
            with pytest.raises(ValueError,match="純文字"):
                await r.action(packet("send",id=uid(),body="@Dot 問候",files=attachments.parse([item("x.txt",b"RESTRICTED")])))
            with pytest.raises(ValueError,match="獨立回答"):
                await r.action(packet("send",mode="blind",body="@Dot @Muse 盲測",id=uid()))
            msg=await r.action(packet("send",id=uid(),body="@Dot @Muse 問候"))
            assert dict(h.db.execute("SELECT agent,state FROM deliveries"))==dict(dot="dot_queue",muse="native_queue")
            m=uid()
            with h.db:h.insert(m,rid,"dot","私人答覆","group",msg["id"])
            assert "私人答覆" not in str(r.guest_view(person))
            await r.action(packet("publish",id=m))
            assert "私人答覆" in str(r.guest_view(person))
            with pytest.raises(ValueError):
                await r.action(dict(action="send",rev=r.config(rid)["rev"],id=uid(),body="@Dot 訪客提問"),person)
            # Even an owner setting cannot hand a private chat to a guest.
            await r.action(packet("visitorSettings",id=person["id"],grants={"dot":"ask"}))
            with pytest.raises(ValueError):
                await r.action(dict(action="send",rev=r.config(rid)["rev"],id=uid(),body="@Dot 訪客提問"),person)
            with pytest.raises(ValueError,match="還沒連接"):h.post(dict(room="duet",id=uid(),body="嗨"))
        finally:await r.close();h.close()
    asyncio.run(run())
