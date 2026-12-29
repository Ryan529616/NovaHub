"""Only fictional peers and disposable owner profiles."""
import asyncio
import base64
import json
import shutil
from pathlib import Path

import pytest

import extension_host as ext


def call(h, op, **params):
    return asyncio.run(h.request(dict(op=op, **params)))


def add(h, location):
    review = call(h, "inspect", path=location)
    v = call(h, "install", ticket=review["ticket"], trusted=True)
    e = v["extensions"][-1]
    return dict(id=e["id"], instance=e["instance"])


def init(h):
    who = add(h, "sample:postcard")
    call(h, "grant", **who, enabled=True)
    call(h, "sync", **who)
    target = dict(**who, chat="sam", accountId="postcard-local", title="Sam")
    return target


def test_review_permissions_and_dedupe(tmp_path):
    h = ext.ExtensionHost(tmp_path)
    review = call(h, "inspect", path="sample:postcard")
    assert not h.vault.exists()
    with pytest.raises(ValueError):
        call(h, "install", ticket=review["ticket"], trusted=False)
    who = add(h, "sample:postcard")
    rows = call(h, "sync", **who)
    assert rows["extensions"][0]["chats"][0]["title"] == "Sam"
    target = dict(**who, accountId="postcard-local", chat="sam", title="Sam", text="test secret")
    with pytest.raises(ValueError):
        call(h, "prepare", **target)
    call(h, "grant", enabled=True, **who)
    preview = call(h, "prepare", **target)
    with pytest.raises(ValueError):
        call(h, "send", **who, ticket=preview["ticket"], confirmed=False)
    preview = call(h, "prepare", **target)
    call(h, "send", **who, ticket=preview["ticket"], confirmed=True)
    with pytest.raises(ValueError):
        call(h, "send", **who, ticket=preview["ticket"], confirmed=True)
    h = ext.ExtensionHost(tmp_path)
    synced = call(h, "sync", **who)
    assert len(synced["extensions"][0]["chats"][0]["messages"]) == 2
    assert b"test secret" not in h.vault.read_bytes()
    preview = call(h, "prepare", **target)
    hidden = call(h, "enable", enabled=False, **who)
    assert "chats" not in hidden["extensions"][0]
    with pytest.raises(ValueError):
        call(h, "sync", **who)
    call(h, "enable", enabled=True, **who)
    call(h, "grant", enabled=True, **who)
    with pytest.raises(ValueError):
        call(h, "send", **who, ticket=preview["ticket"], confirmed=True)


def test_validate_recipient_and_ambiguous_delivery(tmp_path, monkeypatch):
    h = ext.ExtensionHost(tmp_path)
    target = init(h)
    ticket = call(h, "prepare", **target, text="A")["ticket"]
    sent = []
    model = dict(accountId="different", account="Demo · Postcard", chats=[
        dict(id="sam", direct=True, title="Sam", messages=[])])
    async def worker(entry, method, params, root):
        if method == "messaging.sync":
            return model
        sent.append(params)
        return dict(status="accepted", accountId=params["accountId"], chatId="river",
                    requestId=params["requestId"], messageId="bad")
    monkeypatch.setattr(ext, "invoke", worker)
    with pytest.raises(ValueError, match="recipient"):
        call(h, "send", **target, ticket=ticket, confirmed=True)
    assert not sent
    model["accountId"] = "postcard-local"
    model["chats"][0]["title"] = "Someone else"
    ticket = call(h, "prepare", **target, text="A")["ticket"]
    with pytest.raises(ValueError, match="recipient"):
        call(h, "send", **target, ticket=ticket, confirmed=True)
    assert not sent
    model["chats"][0]["title"] = "Sam"
    ticket = call(h, "prepare", **target, text="B")["ticket"]
    with pytest.raises(ValueError, match="Unconfirmed"):
        call(h, "send", **target, ticket=ticket, confirmed=True)
    h = ext.ExtensionHost(tmp_path)
    pending = call(h, "list")["extensions"][0]["pending"]
    with pytest.raises(ValueError):
        call(h, "prepare", **target, text="B")
    assert len(sent) == 1 and sent[0]["text"] == "B"
    call(h, "resolve", **target, checked=True, request=pending["request"])
    assert len(sent) == 1


def test_people_and_frozen_native_membership(tmp_path):
    h = ext.ExtensionHost(tmp_path)
    target = init(h)
    second = add(h, "sample:pocket")
    call(h, "sync", **second)
    link = call(h, "link", **target, name="My friend", confirmed=True)["people"][0]
    with pytest.raises(ValueError):
        call(h, "link", **target, name="Different", confirmed=True)
    details = dict(person=link["id"], confirmed=True)
    call(h, "link", **second, chat="sam", title="Sam", accountId="pocket-local", **details)
    with pytest.raises(ValueError):
        call(h, "link", **details, source="line", keys=["raw username"])
    key = "inbox-" + "a"*32
    call(h, "link", **details, source="line", keys=[key])
    v = call(ext.ExtensionHost(tmp_path), "list")
    assert len(v["people"][0]["links"]) == 3
    assert v["people"][0]["links"][-1]["keys"] == [key]
    call(h, "unlink", **details, link=link["links"][0]["id"])
    removed = call(h, "remove", **second, confirmed=True)
    assert len(removed["people"][0]["links"]) == 1
    assert len(removed["extensions"][0]["chats"]) == 2
    assert not call(h, "deletePerson", **details)["people"]


def test_agents_are_separate_and_scoped(tmp_path):
    h = ext.ExtensionHost(tmp_path)
    init(h)
    agent = add(h, "sample:notebook")
    result = call(h, "ask", **agent, text="Check docs, test")
    assert result["extensions"][1]["history"][1]["text"].startswith("☐ Check")
    with pytest.raises(ValueError):
        call(h, "sync", **agent)
    with pytest.raises(ValueError):
        call(h, "grant", **agent, enabled=True)
    later = call(h, "ask", **agent, text="/last")
    assert later["extensions"][1]["history"][-1]["text"] == "Check docs, test"


@pytest.mark.skipif(not shutil.which("node.exe"), reason="optional Node.js")
def test_node_worker(tmp_path):
    h = ext.ExtensionHost(tmp_path)
    agent = add(h, "sample:node-echo")
    v = call(h, "ask", **agent, text="另一種語言")
    assert v["extensions"][0]["history"][-1]["text"] == "另一種語言"


def test_user_package_fingerprint_timeout_and_restart(tmp_path, monkeypatch):
    h = ext.ExtensionHost(tmp_path)
    folder = tmp_path / "third party"
    shutil.copytree(ext.SAMPLES / "notebook", folder)
    main = folder / "main.py"
    review = call(h, "inspect", path=str(folder))
    main.write_text("import time;time.sleep(15)", encoding="utf8")
    with pytest.raises(ValueError, match="changed"):
        call(h, "install", ticket=review["ticket"], trusted=True)
    who = add(h, str(folder))
    monkeypatch.setattr(ext, "TIMEOUT", 0.25)
    with pytest.raises(ValueError):
        call(h, "ask", **who, text="One")
    assert not h.busy and not list(h.root.glob("run-*"))
    main.write_text("print('unexpected')", encoding="utf8")
    with pytest.raises(ValueError, match="changed"):
        call(h, "ask", **who, text="Two")
    h.vault.write_bytes(b"broken")
    with pytest.raises(ValueError, match="Encrypted"):
        call(h, "list")
    assert h.vault.read_bytes() == b"broken"


def test_changed_code_can_be_reviewed_again_and_keeps_the_owner_data(tmp_path):
    h = ext.ExtensionHost(tmp_path)
    folder = tmp_path / "mine"
    shutil.copytree(ext.SAMPLES / "postcard", folder)
    who = add(h, str(folder))
    with pytest.raises(ValueError, match="No changes"):
        call(h, "inspect", id=who["id"], instance=who["instance"])
    call(h, "grant", **who, enabled=True)
    call(h, "sync", **who)
    call(h, "link", id=who["id"], instance=who["instance"], accountId="postcard-local", chat="sam", title="Sam",
         confirmed=True, name="Sam")
    before = call(h, "list")
    draft = call(h, "prepare", **who, chat="sam", accountId="postcard-local", title="Sam", text="Hello")
    main, manifest = folder / "main.py", folder / "manifest.json"
    main.write_text(main.read_text(encoding="utf8") + "\n# changed\n", encoding="utf8")
    spec = json.loads(manifest.read_text(encoding="utf8"))
    manifest.write_text(json.dumps(dict(spec, version="1.9.0")), encoding="utf8")
    with pytest.raises(ValueError, match="changed"):
        call(h, "sync", **who)
    review = call(h, "inspect", **who)
    assert review["review"]["replaces"] == dict(version=spec["version"], send=True)
    main.write_text(main.read_text(encoding="utf8") + "# and again\n", encoding="utf8")
    with pytest.raises(ValueError, match="changed"):
        call(h, "install", ticket=review["ticket"], trusted=True)
    assert call(h, "list") == before
    review = call(h, "inspect", path=str(folder))
    with pytest.raises(ValueError, match="Review required"):
        call(h, "install", ticket=review["ticket"])
    review = call(h, "inspect", path=str(folder))
    after = call(h, "install", ticket=review["ticket"], trusted=True)
    entry = after["extensions"][0]
    assert len(after["extensions"]) == 1 and entry["instance"] == who["instance"] and entry["version"] == "1.9.0"
    assert entry["chats"] == before["extensions"][0]["chats"] and after["people"] == before["people"]
    assert entry["send"] is False
    with pytest.raises(ValueError):
        call(h, "send", **who, ticket=draft["ticket"], confirmed=True)
    call(h, "sync", **who)
    # The same id from another folder is another program. It never takes over these chats.
    other = tmp_path / "other"
    shutil.copytree(folder, other)
    with pytest.raises(ValueError, match="Already installed"):
        call(h, "inspect", path=str(other))


def test_document_names_people_really_use():
    data = base64.b64encode(b"text").decode()
    for name in ("報告（最終版）.txt", "Q&A, week 3.md", "Ryan's notes.txt", "【重要】行程+地圖 #2.md", "100% 完成！.txt", "a~b=c;d@e.md"):
        assert ext.document(dict(name=name, data=data))["name"] == name
    for name in ("a/b.txt", "a\\b.txt", "a:b.txt", "a*b.md", 'a"b.md', "a|b.md", ".txt", ".hidden.md", "nul.txt", "COM1 .md",
                 "com¹.txt", "a\u200bb.txt", "a\u202eb.txt", "a\u2028b.txt", " a.txt", "x" * 95 + ".md"):
        with pytest.raises(ValueError):
            ext.document(dict(name=name, data=data))


def test_extension_route_is_desktop_only(tmp_path):
    import testweb as httpx
    from hub import Hub
    from server import web_app
    from phone import WRITE
    assert "extensions" not in WRITE
    async def exercise():
        hub = Hub(tmp_path)
        try:
            app = web_app(hub)
            origin = "http://127.0.0.1:8780"
            async def remote(scope, receive, send):
                return await app(dict(scope, phone=True), receive, send)
            for endpoint, expected in [(app, 200), (remote, 400)]:
                async with httpx.AsyncClient(transport=httpx.ASGITransport(app=endpoint), base_url=origin) as client:
                    async def post(headers):
                        return (await client.post("/hub/extensions", json={"op":"list"}, headers=headers)).status_code
                    assert await post({"X-Agent-Hub":"1","Origin":origin}) == expected
                    assert await post({"X-Agent-Hub":"1","Origin":"https://example.org"}) == 403
                    assert await post({"Origin":origin}) == 403
        finally:
            hub.close()
    asyncio.run(exercise())

def test_relay_review_superseded_cancelled_and_recent_duplicate(tmp_path):
    h = ext.ExtensionHost(tmp_path)
    target = init(h)
    def prepare(body="Hello"):
        return call(h, "prepare", **target, text=body)
    def send(p, **more):
        return call(h, "send", **target, ticket=p["ticket"], confirmed=True, **more)
    original = prepare()
    edited = prepare("edited")
    with pytest.raises(ValueError, match="expired"):
        send(original)
    call(h, "cancel", ticket=edited["ticket"])
    with pytest.raises(ValueError, match="expired"):
        send(edited)
    sent = send(prepare())
    assert len(sent["extensions"][0]["chats"][0]["messages"]) == 2
    h = ext.ExtensionHost(tmp_path)
    repeat = prepare()
    assert repeat["review"]["duplicate"]
    with pytest.raises(ValueError, match="duplicate"):
        send(repeat)
    assert len(send(prepare(), repeat=True)["extensions"][0]["chats"][0]["messages"]) == 3
    other = dict(target, chat="river", title="River")
    assert not call(h, "prepare", **other, text="Hello")["review"]["duplicate"]


def test_package_and_capability_checks(tmp_path):
    h = ext.ExtensionHost(tmp_path)
    folder = tmp_path / "no-run"
    shutil.copytree(ext.SAMPLES / "postcard", folder)
    spec = json.loads((folder/"manifest.json").read_text(encoding="utf8"))
    for values in [dict(id="../walk"), dict(capabilities=["sync","ask"]), dict(schema=True), dict(runtime="shell")]:
        (folder/"manifest.json").write_text(json.dumps(dict(spec, **values)))
        with pytest.raises(ValueError):
            call(h,"inspect",path=str(folder))
    assert not h.vault.exists()
    with pytest.raises(ValueError):
        call(h, "inspect", path="sample:../postcard")


def test_rich_history_status_and_explicit_reply(tmp_path):
    h = ext.ExtensionHost(tmp_path)
    who = add(h, "sample:lagoon")
    call(h, "grant", **who, enabled=True)
    before = call(h, "sync", **who)["extensions"][0]["chats"][0]["messages"]
    assert before[1]["delivery"] == "read" and before[0]["image"].startswith("data:image/png;base64,")
    target = dict(**who, chat="sam", title="Sam", accountId="demo", text="", image=before[0]["image"])
    with pytest.raises(ValueError):
        call(h, "prepare", **target, replyTo="other-chat")
    with pytest.raises(ValueError):
        call(h, "prepare", **dict(target, image="https://example.invalid/tracking.png"))
    preview = call(h, "prepare", **target, replyTo="answer")
    assert preview["review"]["quote"]["text"] == before[2]["text"]
    result = call(h, "send", **who, ticket=preview["ticket"], confirmed=True)
    latest = result["extensions"][0]["chats"][0]["messages"][-1]
    assert latest["delivery"] == "accepted" and latest["replyTo"] == "answer" and latest["image"] == target["image"]
    assert ext.merge_history([before[1]], [dict(before[1], delivery="accepted")])[0]["delivery"] == "read"
    with pytest.raises(ValueError):
        ext.merge_history([before[1]], [dict(before[1], mine=False)])
    with pytest.raises(ValueError):
        call(h, "prepare", **init(h), text="hi", replyTo="hello")


def test_preference_and_isolated_suggestion(tmp_path):
    h = ext.ExtensionHost(tmp_path)
    target = init(h)
    person = call(h, "link", **target, name="Demo", confirmed=True)["people"][0]
    link = person["links"][0]["id"]
    opts = dict(person=person["id"], link=link)
    call(h, "prefer", **opts)
    with pytest.raises(ValueError):
        call(h, "prefer", person=person["id"], link="not-owned")
    renamed = call(h, "renamePerson", **opts, name="Renamed", confirmed=True)["people"][0]
    assert renamed["preferred"] == link and renamed["name"] == "Renamed"
    agent = add(h, "sample:notebook")
    call(h, "ask", **agent, text="Do not include")
    with pytest.raises(ValueError):
        call(h, "suggest", **agent, text="/last")
    assert call(h, "suggest", **agent, text="/last", confirmed=True)["suggestion"] == "尚無上一筆"
    assert len(call(h, "list")["extensions"][-1]["history"]) == 2
    assert call(h, "remove", **target, confirmed=True)["people"] == []


def test_sdk_scaffold_and_contact_overlap(tmp_path):
    from hub_sdk import init_package
    h = ext.ExtensionHost(tmp_path)
    folder = tmp_path / "sample"
    init_package(folder, "first.connector", "messaging")
    with pytest.raises(FileExistsError):
        init_package(folder, "first.connector", "messaging")
    who = add(h, str(folder))
    assert call(h, "sync", **who)["extensions"][0]["chats"][0]["messages"][0]["text"] == "Hello"
    keys = ["inbox-" + c * 32 for c in "ab"]
    for key in keys:
        call(h, "link", source="line", keys=[key], name="Sam", confirmed=True)
    first = call(h, "list")["people"][0]
    with pytest.raises(ValueError, match="Conflicting"):
        call(h, "link", source="line", keys=keys, person=first["id"], confirmed=True)
    assert len(call(h, "list")["people"][0]["links"][0]["keys"]) == 1


def test_files_are_bounded_reviewed_and_bound_to_chat(tmp_path):
    import base64
    h = ext.ExtensionHost(tmp_path)
    who = add(h, "sample:parcel")
    call(h, "grant", **who, enabled=True)
    chat = call(h, "sync", **who)["extensions"][0]["chats"][0]
    document = chat["messages"][0]["file"]
    assert document["name"] == "明天的行程.txt"
    target = dict(**who, chat="sam", title="Sam", accountId="local", text="", replyTo="plan")
    for entry in [{"name": name, "data": document["data"]} for name in (
            "../readme.txt", "report.txt.exe", "file.jpg", "file.pdf", "CON.md", "a:b.txt", "a\u202eb.txt")] + [
            dict(name="x.md", data="https://example.invalid"),
            dict(document, data=base64.b64encode(b"x" * 262145).decode()),
            dict(document, data="AP8="), dict(document, url="file:///untrusted")]:
        with pytest.raises(ValueError):
            call(h, "prepare", **target, file=entry)
    note = dict(document, name="meeting.md")
    review = call(h, "prepare", **target, file=note)
    assert review["review"]["quote"]["file"] == document and review["review"]["file"] == note
    delivered = call(h, "send", **who, ticket=review["ticket"], confirmed=True, file=document)
    sent = delivered["extensions"][0]["chats"][0]["messages"][-1]
    assert sent["file"] == note and sent["replyTo"] == "plan" and sent["delivery"] == "accepted"
    assert call(h, "prepare", **target, file=note)["review"]["duplicate"]
    assert not call(h, "prepare", **target, file=document)["review"]["duplicate"]
    other = init(h)
    with pytest.raises(ValueError):
        call(h, "prepare", **other, file=note, text="")
    pdf = dict(name="map.pdf", data=base64.b64encode(b"%PDF-1.4\n%%EOF").decode())
    assert ext.content(dict(file=pdf))["file"] == pdf
    with pytest.raises(ValueError):
        ext.content(dict(file=pdf, image=call(h, "sync", **add(h, "sample:lagoon"))["extensions"][-1]["chats"][0]["messages"][0]["image"]))


def test_personal_web_connectors_are_declarative_and_not_workers(tmp_path, monkeypatch):
    h = ext.ExtensionHost(tmp_path)
    async def never(*args):
        pytest.fail("A personal web panel ran a worker")
    monkeypatch.setattr(ext, "invoke", never)
    assert call(h, "webPanels") == {"sites": []} and not h.vault.exists()
    installed = []
    for site, (name, home) in ext.WEB_SITES.items():
        spec, code = ext.package("web:" + site)
        assert spec["home"] == home and code is None and not spec["sample"]
        who = add(h, "web:" + site)
        installed.append(who)
        current = call(h, "list")["extensions"][-1]
        assert current["kind"] == "web" and current["name"] == name
        assert not current["send"] and current["account"] is None and not current["chats"]
        for op in ("sync", "ask", "grant", "prepare", "send", "suggest", "link"):
            with pytest.raises(ValueError):
                call(h, op, **who, enabled=True, confirmed=True, name="Sam", text="fiction")
        with pytest.raises(ValueError):
            call(h, "inspect", path="web:" + site)
    assert not call(h, "providers")["providers"]
    h = ext.ExtensionHost(tmp_path)
    assert call(h, "webPanels") == {"sites": ["discord", "telegram"]}
    call(h, "enable", **installed[0], enabled=False)
    assert call(h, "webPanels")["sites"] == ["telegram"]
    call(h, "enable", **installed[0], enabled=True)
    call(h, "remove", **installed[1], confirmed=True)
    assert call(h, "webPanels")["sites"] == ["discord"]
    assert add(h, "web:telegram")["instance"] != installed[1]["instance"]
    with pytest.raises(ValueError):
        call(h, "enable", **installed[1], enabled=False)


def test_official_site_cannot_be_redirected_or_claimed(tmp_path, monkeypatch):
    home = tmp_path / "catalog"
    src = home / "discord"
    shutil.copytree(ext.SAMPLES / "discord", src)
    monkeypatch.setattr(ext, "SAMPLES", home)
    h = ext.ExtensionHost(tmp_path)
    add(h, "web:discord")
    manifest = src / "manifest.json"
    spec = json.loads(manifest.read_text(encoding="utf8"))
    for change in [dict(home="https://example.invalid"), dict(kind="agent"), dict(capabilities=["sync"]),
                   dict(script="run"), dict(runtime="python"), dict(id="web.telegram")]:
        manifest.write_text(json.dumps(dict(spec, **change)), encoding="utf8")
        with pytest.raises(ValueError):
            ext.package("web:discord")
        assert not call(h, "webPanels")["sites"]
    for path in ("web:../discord", "web:Discord", "web:discord?x", "web:", "web:https://discord.com"):
        with pytest.raises(ValueError):
            ext.package(path)
    fake = dict(spec, kind="messaging", runtime="python", capabilities=["sync"])
    fake.pop("home")
    manifest.write_text(json.dumps(fake), encoding="utf8")
    (src / "main.py").write_text("pass", encoding="utf8")
    with pytest.raises(ValueError):
        ext.package(str(src))

def test_brand_change_keeps_only_original_official_sites(tmp_path):
    h = ext.ExtensionHost(tmp_path)
    for site in ("discord", "telegram"):
        add(h, "web:"+site)
    state = h.load()
    import hashlib
    for site in ("discord", "telegram"):
        entry = state["entries"]["web."+site]
        original = (ext.SAMPLES/site/"manifest.json").read_bytes().replace(b"NovaHub", b"Nexus")
        entry.update(description=json.loads(original)["description"], digest=hashlib.sha256(original).hexdigest())
    h.save(state)
    assert call(h, "webPanels")["sites"] == ["discord", "telegram"]
    assert all("NovaHub" in e["description"] for e in call(h, "list")["extensions"])
    state["entries"]["web.discord"]["home"] = "https://invalid.example/"
    h.save(state)
    assert call(h, "webPanels")["sites"] == ["telegram"]
    for name in ("NovaHub", "NOVA DECK"):
        with pytest.raises(ValueError):
            call(h, "addSite", confirmed=True, name=name, home="https://chat.example.com/")
