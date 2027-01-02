"""Only fictional exports and isolated owner vaults."""
import io
import json
import zipfile
import pytest

import personal_history as ph
import extension_host as ext
from test_extensions import call, add


def discord(legacy=False):
    buf = io.BytesIO()
    with zipfile.ZipFile(buf, "w") as z:
        z.writestr("Account/user.json", '{"id":"19","email":"never import"}')
        z.writestr("Messages/index.json", '{"101":"Kai"}')
        z.writestr("Messages/c101/channel.json", '{"type":"DM","id":"101","recipients":["19","20"]}')
        z.writestr("Messages/c102/channel.json", '{"type":3,"id":"102","recipients":["19","20","21"]}')
        z.writestr("Messages/c102/messages.json", '{"secret":"never import"}')
        if legacy:
            z.writestr("Messages/c101/messages.csv", 'ID,Timestamp,Contents,Attachments\n210,2026-10-01 10:01:01,"My coffee, please",\n')
        else:
            z.writestr("Messages/c101/messages.json", json.dumps([dict(ID=210, Contents="My coffee, please",
                Timestamp="2026-10-01 10:01:01", Attachments="never import")]))
        z.writestr("../../secret", "never import")
    return buf.getvalue()


def tg(account="19"):
    return json.dumps(dict(personal_information=dict(user_id=account), chats=dict(list=[
        dict(name="Kai", type="personal_chat", id=20, messages=[
            dict(id=4, type="message", from_id="user20", date_unixtime="1762000000",
                 text=["Can we ", dict(type="bold", text="meet?")]),
            dict(id=5, type="message", from_id="user"+account, date_unixtime="1762000300",
                 reply_to_message_id=4, text="Coffee on Friday"),
            dict(id=6, type="service", text="never import")]),
        dict(name="Kai", type="private_group", id=21, messages=[])]))).encode()


def commit(h, site, data):
    p = call(h, "previewHistory", site=site, _raw=data)
    assert p["excluded"] == 1 and len(p["chats"]) == 1
    key = p["chats"][0]["id"]
    args = dict(site=site, selected=[key], ticket=p["ticket"], confirmed=True)
    result = call(h, "importHistory", **args)
    with pytest.raises(ValueError):
        call(h, "importHistory", **args)
    return key, result["added"]


def test_personal_history_and_links(tmp_path):
    h = ext.ExtensionHost(tmp_path)
    d = add(h, "web:discord")
    add(h, "web:telegram")
    p = call(h, "previewHistory", site="discord", _raw=discord())
    assert not call(h, "archiveRows")["rows"]
    call(h, "cancelHistory", ticket=p["ticket"])
    dc, n = commit(h, "discord", discord())
    assert n == 1 and commit(h, "discord", discord(True)) == (dc, 0)
    tel, n = commit(h, "telegram", tg())
    assert tel != dc and n == 2 and commit(h, "telegram", tg())[1] == 0
    rows = call(ext.ExtensionHost(tmp_path), "archiveRows")["rows"]
    assert len(rows) == 3 and rows[0]["mine"] and not rows[1]["mine"] and rows[2]["mine"]
    assert rows[1]["preview"] == "Can we meet?" and rows[2]["replyTo"] == rows[1]["key"]
    assert "never import" not in json.dumps(rows)
    assert "Coffee" not in json.dumps(call(h, "list")) and b"Coffee" not in h.vault.read_bytes()
    assert commit(h, "telegram", tg("27"))[0] != tel
    person = call(h, "link", archive=tel, source="telegram", confirmed=True, name="Kai")["people"][0]
    call(h, "link", archive=dc, source="discord", confirmed=True, person=person["id"])
    with pytest.raises(ValueError):
        call(h, "link", archive=tel, source="telegram", confirmed=True, name="Other")
    assert len(call(h, "list")["people"][0]["links"]) == 2
    call(h, "enable", **d, enabled=False)
    assert all(r["source"] != "discord" for r in call(h, "archiveRows")["rows"])
    call(h, "enable", **d, enabled=True)
    call(h, "dropHistory", site="telegram", thread=tel, confirmed=True)
    assert len(call(h, "list")["people"][0]["links"]) == 1
    call(h, "remove", **d, confirmed=True)
    assert not call(h, "list")["people"]


def test_manual_save_and_wrong_scope(tmp_path):
    h = ext.ExtensionHost(tmp_path)
    add(h, "web:discord")
    add(h, "web:telegram")
    data = dict(site="discord", title="Kai", text="Selected", mine=False)
    with pytest.raises(ValueError):
        call(h, "saveExcerpt", **data)
    call(h, "saveExcerpt", **data, confirmed=True)
    thread = call(h, "archiveRows")["rows"][0]["conversation"]
    assert call(h, "saveExcerpt", **data, thread=thread, confirmed=True)["duplicate"] == 1
    with pytest.raises(ValueError):
        call(h, "saveExcerpt", **dict(data, site="telegram"), thread=thread, confirmed=True)
    with pytest.raises(ValueError):
        call(h, "dropHistory", site="telegram", thread=thread, confirmed=True)
    for site, data in [("telegram", b"bad"), ("discord", b"fake zip"), ("custom", tg())]:
        with pytest.raises(ValueError):
            ph.parse(site, data)


def test_user_site_is_pinned_and_never_executable(tmp_path):
    h = ext.ExtensionHost(tmp_path)
    params = dict(name="Calendar", icon="C", home="https://calendar.example.com/app/")
    with pytest.raises(ValueError):
        call(h, "addSite", **params)
    for bad in ("javascript:test", "https://127.0.0.1", "https://local/", "https://a.local", "http://example.com",
                "https://chat.example.com/?token=x", "https://x@discord.com/", "https://user.example.com:8500",
                "https://example.com/../", "https://example.com/#session", "https://discord.com/app"):
        with pytest.raises(ValueError):
            call(h, "addSite", **dict(params, home=bad), confirmed=True)
    x = call(h, "addSite", **params, confirmed=True)["extensions"][0]
    s = call(ext.ExtensionHost(tmp_path), "webPanels")
    assert s["sites"] == [x["id"][4:]] and s["custom"][0]["home"] == params["home"]
    who = dict(id=x["id"], instance=x["instance"])
    with pytest.raises(ValueError):
        call(h, "sync", **who)
    call(h, "enable", **who, enabled=False)
    assert not call(h, "webPanels")["sites"]
    call(h, "remove", **who, confirmed=True)
    assert not call(h, "list")["extensions"]
