"""Templates and the way a room answers, through the same request the page sends."""
import asyncio

import pytest

from hub import Hub, uid
from rooms import Rooms
from test_rooms import Engine, finish

TUTOR = "你是電子學家教，從物理直覺、單位與算式解題。"


def test_a_tutor_room_from_a_template(tmp_path, monkeypatch):
    async def run():
        h = Hub(tmp_path)
        tool = "ee.search"
        for name, value in (("keys", (tool,)), ("titles", {tool: "電子學知識庫"}), ("asking", ()), ("catalog", {}), ("text", "")):
            monkeypatch.setattr(h.own, name, lambda *_, value=value: value)
        r = Rooms(h, Engine, Engine)
        data = dict(name="電子學教室", policy={"codex": [tool, "images", "docs"]}, blocked={"codex": ["search"]}, role=" "+TUTOR+"\r\n")
        made, = (await r.action(dict(action="saveTemplate", template=data)))["templates"]
        assert made["role"] == TUTOR and made["policy"] == data["policy"] and made["blocked"] == {"codex": ["search"]}
        room = await r.edit(dict(name="第一堂", policy=made["policy"], initialBlocks=made["blocked"], role=made["role"]))
        cfg = r.config(room["id"])
        shown = r.decorate(h.state(room["id"], 0), room["id"])
        assert cfg["role"] == TUTOR and [t["name"] for t in shown["templates"]] == ["電子學教室"]
        assert next(x for x in shown["rooms"] if x["id"] == room["id"])["role"] == TUTOR

        async def ask(rid):
            await r.action(dict(action="send", room=rid, rev=r.config(rid)["rev"], id=uid(), body="@Codex 問題"))
            await finish(r)
            return r.sessions[rid][0]
        first = await ask(room["id"])
        assert first.instruction.startswith(TUTOR) and "電子學知識庫" in first.instruction
        # Another way of answering starts a new conversation. The same one does not.
        await r.edit(dict(room=room["id"], rev=r.config(room["id"])["rev"], name="改名", policy=cfg["policy"]))
        assert await ask(room["id"]) is first
        await r.edit(dict(room=room["id"], rev=r.config(room["id"])["rev"], name="改名", policy=cfg["policy"], role=""))
        second = await ask(room["id"])
        assert second is not first and TUTOR not in second.instruction and not first.alive
        # A tool that is gone leaves the template usable.
        monkeypatch.setattr(h.own, "keys", lambda: ())
        left, = (await r.action(dict(action="saveTemplate", id=made["id"], template=dict(name="家教", policy=made["policy"]))))["templates"]
        assert left["id"] == made["id"] and left["policy"] == {"codex": ["images", "docs"]} and not left["role"]
        assert (await r.action(dict(action="removeTemplate", id=made["id"])))["templates"] == []
        await r.close()
        h.close()
    asyncio.run(run())


def test_what_a_template_may_hold(tmp_path):
    async def run():
        h = Hub(tmp_path)
        r = Rooms(h, Engine)
        good = dict(name="讀書會", policy={"claude": ["search"]}, blocked={"claude": ["search"], "codex": ["docs"]}, claudeModel="default")
        saved, = (await r.action(dict(action="saveTemplate", template=good)))["templates"]
        assert saved["policy"] == {"claude": []} and saved["blocked"] == {"claude": ["search"]}
        for wrong in ({}, {"name": "x"}, {**good, "name": ""}, {**good, "policy": {"dot": ["search"]}}, {**good, "room": "x"},
                      {**good, "role": "x"*601}, {**good, "role": 5}, {**good, "claudeModel": ["x"]}):
            with pytest.raises(ValueError):
                await r.action(dict(action="saveTemplate", template=wrong))
        for wrong in (dict(action="removeTemplate", id="nope"), dict(action="removeTemplate"),
                      dict(action="saveTemplate", id="nope", template=good), dict(action="saveTemplate", id=None, template=good, more=1)):
            with pytest.raises(ValueError):
                await r.action(wrong)
        for n in range(39):
            await r.action(dict(action="saveTemplate", template={**good, "name": str(n)}))
        with pytest.raises(ValueError, match="最多"):
            await r.action(dict(action="saveTemplate", template=good))
        # Guests have no such request, and a room takes its way of answering along when it is deleted for good.
        with pytest.raises(PermissionError):
            await r.action(dict(action="saveTemplate", template=good), {"id": "v", "room": "lounge", "name": "x"})
        room = await r.edit(dict(name="短命", policy={"codex": []}, role="簡短回答"))
        rid = room["id"]
        await r.action(dict(action="trashRooms", rooms=[dict(id=rid, rev=1, lastSeq=0, messageCount=0, fileCount=0)]))
        gone = next(t for t in r.decorate(h.state("lounge", 0), "lounge")["trash"] if t["id"] == rid)
        await r.action(dict(action="purgeRoom", rooms=[dict(id=rid, rev=gone["rev"])],
                            confirm=dict(id=rid, name="短命", deletedAt=gone["deletedAt"], lastSeq=0)))
        assert not h.db.execute("SELECT 1 FROM room_roles").fetchone()
        await r.close()
        h.close()
    asyncio.run(run())
