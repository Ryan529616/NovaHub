"""Host and HTTPS guest end-to-end tests; model and external relay delivery are stubbed."""
import asyncio
import base64
import uuid

import testweb as httpx
import pytest

import attachments as files
from rooms import Rooms,guest_app,GUEST_PORT
from hub import Hub,ROOT
from server import local_guard,web_app

ORIGIN="https://test-device.example.org"
URL="/hub/class"
HEADERS={"origin":ORIGIN,"x-agent-hub":"1","sec-fetch-site":"same-origin"}
PNG=base64.b64decode("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=")

def item(name,raw):
    return dict(name=name,data=base64.b64encode(raw).decode())

def test_validation():
    for name,data in [("../x.jpg",b"foo"),("z.html",b"bad"),("z.exe",b"MZ"),
                      ("bad.png",b"not an image"),("bad.jpg",PNG),("z.svg",b"<svg>"),
                      ("x.txt",b"\xff"),("q.txt",b"\x00"),("large.txt",b"b"*(files.LIMIT+1))]:
        with pytest.raises(ValueError): files.parse([item(name,data)])
    with pytest.raises(ValueError): files.parse([item("f.txt",b"x")]*4)
    with pytest.raises(ValueError): files.parse([{"name":"test.png","data":"bn=="+"***"}])
    assert files.parse([item("電路.png",PNG)])[0].mime=="image/png"

def pdf(text):
    """A one-page document written by hand, with its cross-reference table."""
    stream=b"BT /F1 24 Tf 72 700 Td ("+text+b") Tj ET"
    parts=[b"<</Type/Catalog/Pages 2 0 R>>",b"<</Type/Pages/Kids[3 0 R]/Count 1>>",
           b"<</Type/Page/Parent 2 0 R/MediaBox[0 0 612 792]/Contents 4 0 R/Resources<</Font<</F1 5 0 R>>>>>>",
           b"<</Length "+str(len(stream)).encode()+b">>stream\n"+stream+b"\nendstream",
           b"<</Type/Font/Subtype/Type1/BaseFont/Helvetica>>"]
    out,at=b"%PDF-1.4\n",[]
    for n,p in enumerate(parts,1):
        at.append(len(out)); out+=str(n).encode()+b" 0 obj"+p+b"endobj\n"
    start=len(out)
    out+=b"xref\n0 6\n0000000000 65535 f \n"+b"".join(b"%010d 00000 n \n"%n for n in at)
    return out+b"trailer<</Size 6/Root 1 0 R>>\nstartxref\n"+str(start).encode()+b"\n%%EOF"


def test_pdf_text():
    made=files.parse([item("notes.pdf",pdf(b"Sample 470 ohm"))])[0]
    assert "470 ohm" in made.excerpt
    with pytest.raises(ValueError):files.parse([item("broken.pdf",b"%PDF-1.7 broken")])


def test_still_images_only():
    # The two real files are 1 x 1 pixels. The others only need headers that say too much.
    gif=base64.b64decode("R0lGODlhAQABAIAAAAAAAP///yH5BAEAAAAALAAAAAABAAEAAAIBRAA7")
    assert files.parse([item("one.gif",gif)])[0].mime=="image/gif"
    frame=gif[13+6+8:-1]
    with pytest.raises(ValueError):files.parse([item("moving.gif",gif[:-1]+frame+b";")])
    huge=PNG[:16]+(20000).to_bytes(4,"big")*2+PNG[24:]
    with pytest.raises(ValueError,match="太大"):files.parse([item("huge.png",huge)])
    with pytest.raises(ValueError):files.parse([item("cut.png",PNG[:40])])


def test_uploaded_guest_lifecycle(tmp_path):
    asyncio.run(lifecycle(tmp_path))

async def lifecycle(tmp_path):
    from test_rooms import Engine,finish
    h=Hub(tmp_path);r=Rooms(h,Engine,Engine);r.public_origin=ORIGIN
    app=local_guard(guest_app(r,ROOT),GUEST_PORT,ORIGIN)
    made=await r.edit(dict(name="房間",policy={"codex":["images","docs"]},invite=["訪客"]))
    rid=made["id"]
    def owner(op,**kw):return r.action(dict(action=op,room=rid,rev=r.config(rid)["rev"],**kw))
    async with httpx.AsyncClient(transport=httpx.ASGITransport(app=app),base_url=ORIGIN,headers=HEADERS) as g:
        for path in ["/hub/state","/hub/send","/events","/health","/index.html","/guest.js","/server.py"]:
            assert (await g.get(path)).status_code>=400
        assert (await g.post(URL,json={"action":"state"},headers={"origin":"https://evil.invalid"})).status_code==403
        token=made["links"][0]["link"].split("#")[1]
        g.headers["authorization"]="Bearer "+(await g.post(URL,json={"action":"join","token":token})).json()["ticket"]
        person=r.auth(g.headers["authorization"][7:])
        await owner("visitorSettings",id=person["id"],grants={"codex":"ask"})
        data=dict(action="send",id=uuid.uuid4().hex,rev=r.config(rid)["rev"],body="@Codex",
                  files=[item("貼圖.png",PNG),item("問題.md","電阻".encode())])
        state=(await g.post(URL,json=data)).json()
        assert state["messages"][0]["pending"]==["Codex"] and not r.sessions
        f=state["messages"][0]["files"][0]
        assert f["size"]==len(PNG) and "data" not in f
        read=dict(action="file",id=f["id"])
        res=await g.post(URL,json=read)
        assert res.content==PNG and "attachment" in res.headers["content-disposition"]
        assert (await g.post(URL,json=read|{"id":"1"*32})).status_code==403
        assert (await g.post(URL,json=data)).status_code==200
        assert (await g.post(URL,json=data|{"files":[]})).status_code==400
        mid=h.db.execute("SELECT id FROM messages").fetchone()[0]
        await owner("approve",id=mid,agent="codex")
        await finish(r)
        s=r.sessions[rid][0]
        assert s.images==[("image/png",PNG)] and "電阻" in s.questions[0]
        await owner("remove",id=person["id"])
        assert (await g.post(URL,json=read)).status_code==403
    await r.close();h.close()

def test_normal_chat(tmp_path):
    h=Hub(tmp_path)
    try:
        mid=uuid.uuid4().hex
        raw=b"Sample 470 ohm @Duet"
        data=dict(id=mid,room="sandbox",body="@Dot @Duet",mode="group",files=files.parse([item("spec.txt",raw)]))
        assert h.post(data)==h.post(data)
        assert h.db.execute("SELECT count(*) FROM deliveries WHERE mid=?",(mid,)).fetchone()[0]==2
        f=files.listing(h.db,"sandbox",mid)[0]
        assert files.download(h.db,"sandbox",f["id"]).body==raw
        assert files.download(h.db,"other",f["id"]).status_code==404
        with pytest.raises(ValueError): h.post(data|{"files":[]})
    finally: h.close()
