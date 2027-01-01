"""No installer or real account. Exercise the same gate used on the child pipe."""
import asyncio
import time
from types import SimpleNamespace

import pytest
from hub import Hub
from rooms import Rooms
from setup import Setup
from outside import Outside
from update_gate import PENDING, UpdateGate

KEY = "1"*32


@pytest.fixture
def gate(tmp_path):
    hub = Hub(tmp_path)
    rooms = Rooms(hub)
    outside = Outside(hub, rooms)
    gate = UpdateGate(hub, rooms, outside)
    gate.setup = Setup(hub, rooms, outside)
    gate.clients = 1
    gate.last_busy -= 120
    yield gate
    hub.close()


def test_gate_denies_busy_owners(gate):
    assert not gate.busy()
    for collection in (gate.setup.windows, gate.rooms.jobs, gate.hub.own.pages.looking):
        collection["test"] = SimpleNamespace(done=lambda:False)
        assert gate.busy()
        collection.clear()
    gate.hub.uploads.active.add("upload")
    assert gate.busy()
    gate.hub.uploads.active.clear()
    for gate.clients in (0, 2):
        assert gate.busy()
    gate.clients = 1
    gate.hub.uploads.db.execute("INSERT INTO batches VALUES(?,?,?,?,?,?,?)",
                                ("a","sandbox","me","test","[]",1,int(time.time())+60))
    gate.control("reserve:"+KEY)
    assert not gate.held
    gate.hub.uploads.db.execute("UPDATE batches SET expires=0")
    assert not gate.busy()
    gate.hub.uploads.db.close()
    gate.control("reserve:"+KEY)
    assert not gate.held


def test_an_update_the_owner_asked_for_skips_only_the_quiet_minute(gate):
    gate.last_busy = time.monotonic()
    gate.control("reserve:"+KEY)
    assert not gate.held
    gate.hub.uploads.active.add("upload")
    gate.control("now:"+KEY)
    assert not gate.held
    gate.hub.uploads.active.clear()
    gate.control("now:"+KEY)
    assert gate.held
    gate.control("cancel:"+KEY)
    assert not gate.held


def test_gate_blocks_open_turns_and_deliveries(gate):
    db = gate.hub.db
    db.execute("""INSERT INTO messages(id,room,author,body,mode,ts,shown)
                  VALUES('test','sandbox','me','fake','group',?,1)""",(int(time.time()*1000),))
    db.execute("INSERT INTO deliveries VALUES('test','dot','',NULL,'working')")
    for state in (*PENDING,'sent'):
        db.execute("UPDATE deliveries SET state=?",(state,))
        assert gate.busy(), state
    db.execute("UPDATE deliveries SET state='dot_replied'")
    assert not gate.busy()
    db.execute("INSERT INTO shared_channels(room,label,description) VALUES('sandbox','qa','')")
    db.execute("INSERT INTO channel_posts VALUES('test','sandbox','me','key','hash','','','')")
    gate.hub.channels.rounds.begin('test',2)
    assert gate.busy()
    gate.observe()
    db.execute("UPDATE channel_rounds SET state='stopped'")
    gate.control("reserve:"+KEY)
    assert not gate.held


def test_admission_while_reserving(gate):
    async def exercise():
        responses = []
        async def inner(scope, receive, send):
            assert gate.busy()
            gate.control("reserve:"+KEY)
            assert not gate.held
        async def send(event):
            if event["type"]=="http.response.start":
                responses.append(event["status"])
        call=gate.wrap(inner)
        req={"type":"http","method":"POST","path":"/hub/send"}
        await call(req,None,send)
        assert gate.active==0
        gate.control("reserve:"+KEY)
        assert gate.held
        await call(req,None,send)
        await call(dict(req,method="GET",path="/events"),None,send)
        await gate.wrap(inner,guest=True)(dict(req,method="GET"),None,send)
        await call(dict(req,method="GET",phone=True),None,send)
        assert responses==[503]*4
        gate.control("cancel:"+"2"*32)
        assert gate.held
        gate.control("cancel:"+KEY)
        assert not gate.held
        gate.control("reserve:bad")
        assert not gate.held
        gate.control("reserve:"+KEY)
        gate.until=time.monotonic()-1
        assert not gate.held
    asyncio.run(exercise())
