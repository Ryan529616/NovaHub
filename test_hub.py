import asyncio

import testweb as httpx
import pytest
from hub import Hub, uid
from server import web_app
from test_dot_direct import setup, sha
from test_native_companion import enable


def test_empty_group_notes(tmp_path):
    h=Hub(tmp_path)
    try:
        rid=h.edit(dict(name="草稿",members=[]))["id"]
        h.post(dict(room=rid,body="不投遞",id=uid()))
        with pytest.raises(ValueError): h.post(dict(room=rid,body="@Dot",id=uid()))
        h.edit(dict(room=rid,name="草稿",members=["dot"]))
        assert not h.db.execute("SELECT * FROM deliveries").fetchall()
        assert h.db.execute("SELECT count(*) FROM messages WHERE room=?",(rid,)).fetchone()[0]==1
    finally: h.close()


def test_reveal_only_one_round(tmp_path):
    h=Hub(tmp_path)
    p=uid()
    for i in range(2):
        mid=p if i==0 else uid()
        h.post(dict(room="sandbox",id=mid,body="@Dot @Muse 題目",mode="blind",
                    parent=None if i==0 else p))
    h.reveal({"id":p})
    assert [row[0] for row in h.db.execute("SELECT shown FROM messages ORDER BY seq")]==[1,1,1,0,0,0]
    h.close()


def test_nothing_is_stored_for_an_agent_that_is_not_connected(tmp_path):
    h=Hub(tmp_path)
    try:
        for a in ("dot","duet","muse"):
            with pytest.raises(ValueError,match="還沒連接"):h.post(dict(room=a,id=uid(),body="嗨"))
        assert not h.db.execute("SELECT 1 FROM messages").fetchone()
        assert set(h.state("dot")["agents"])=={"dot","duet","muse"}
    finally: h.close()


def test_messenger(tmp_path):
    asyncio.run(verify(tmp_path))


async def verify(tmp_path):
    h,d,base=setup(tmp_path)
    poll=dict(base,op="poll",state="ready",last=sha("start"))
    d.step(poll)
    enable(h.companions["muse"])
    async with httpx.AsyncClient(transport=httpx.ASGITransport(app=web_app(h)),base_url="http://127.0.0.1:8780",
            headers={"x-agent-hub":"1"}) as me:
        assert (await me.get("/hub/state",headers={"origin":"https://outside.invalid"})).status_code==403
        assert (await me.get("/hub/state",headers={"x-agent-hub":"0"})).status_code==403
        assert (await me.get("/hub/state",headers={"Host":"example.com"})).status_code==403
        assert (await me.post("/hub/send",json={})).status_code==400
        assert (await me.get("/health")).json()["service"]=="agent-hub"
        async def send(room,body,code=200,**kw):
            data=dict(room=room,id=uid(),body=body,**kw)
            for _ in range(2):
                res=await me.post("/hub/send",json=data)
                assert res.status_code==code,res.text
            return data["id"]
        first=await send("dot","只給 Dot")
        job=d.step(poll)
        assert job["text"]=="只給 Dot"
        d.step(dict(base,op="arm",ticket=job["ticket"]))
        d.step(dict(base,op="result",ticket=job["ticket"],
                    result=dict(echo=sha("q"),answers=[dict(id=sha("a"),text="這是私訊")])))
        assert h.state("dot")["messages"][0]["status"]["dot"]=="dot_replied"
        assert h.state("dot")["messages"][-1]["body"]=="這是私訊"
        gid=(await me.post("/hub/room",json={"name":"測試小組","members":["dot","muse"]})).json()["id"]
        await send(gid,"@Duet 隱私",400)
        await send(gid,"@dot 引用私訊",400,parent=h.state("dot")["messages"][-1]["id"])
        await send(gid,"@Dot @Muse 獨立問題",400,mode="blind")
        await send(gid,"一般筆記")
        question=await send(gid,"@Dot ＠Muse 問題")
        assert dict(h.db.execute("SELECT agent,state FROM deliveries WHERE mid=?",(question,)))==dict(dot="dot_queue",muse="native_queue")
        assert h.search("這是私訊") and not h.search("沒有這句")
        h.companions["muse"].owner({"cancel":question})
        d.owner({"cancel":question})
        h.edit(dict(room=gid,name="已改名",members=["dot"],archived=True))
        await send(gid,"不該送達",400)
        await send("sandbox","@Dot @Muse 測試",mode="blind")
        assert (await me.post("/hub/settings",json={})).status_code>=400
    h.close()
    h=Hub(tmp_path)
    assert h.room(gid)["name"]=="已改名" and h.message(first)["body"]=="只給 Dot"
    assert len(h.state("sandbox")["messages"])==3
    h.close()
