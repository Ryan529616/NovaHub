"""Fictional isolated data only."""
import pytest
from extension_host import ExtensionHost
from test_extensions import add, call


def desk():
    return dict(spaces=[dict(id="one", name="Picnic")], favorites=[], prefs=dict(hotkey="K"),
                profiles=[], recipes=[], cards=[dict(id="k", space="one", state="waiting",
                kind="message", text="fictional address", title="Retreat", at=1200)])


def test_desk_sealed_cas_and_corruption(tmp_path):
    service = ExtensionHost(tmp_path)
    assert call(service, "desk") == {"rev": "", "data": None}
    saved = call(service, "saveDesk", data=desk(), rev="")
    vault = service.root / "daily-v1.bin"
    assert b"fictional address" not in vault.read_bytes()
    assert not service.vault.exists()
    assert call(ExtensionHost(tmp_path), "desk") == dict(data=desk(), **saved)
    with pytest.raises(ValueError):
        call(service, "saveDesk", data=desk(), rev="")
    vault.write_text("damaged")
    with pytest.raises(ValueError):
        call(service, "saveDesk", data=desk(), **saved)
    assert vault.read_text() == "damaged"


@pytest.mark.parametrize("change", [
    {"state": "send"}, {"space": "elsewhere"}, {"due": True}, {"code": "never"},
    {"file": "data:text/html;base64,WA=="}, {"file": "data:image/jpeg;base64,INVALID?"},
])
def test_desk_rejects_malformed(tmp_path, change):
    service = ExtensionHost(tmp_path)
    value = desk()
    value["cards"][0].update(change)
    with pytest.raises(ValueError):
        call(service, "saveDesk", data=value, rev="")
    assert not (service.root / "daily-v1.bin").exists()


def test_market_and_isolated_accounts(tmp_path):
    service = ExtensionHost(tmp_path)
    c = call(service, "market")["catalog"]
    assert len(c) == 8 and not service.vault.exists()
    assert all(e["location"].startswith(("web:", "sample:")) for e in c)
    for label in ("private", "study"):
        call(service, "addAccount", platform="discord", label=label, confirmed=True)
    p = call(service, "webPanels")
    assert len(set(p["sites"])) == 2
    assert {r["home"] for r in p["custom"]} == {"https://discord.com/app"}
    assert all(r["accountFor"] == "discord" for r in p["custom"])
    for platform, label, approved in [("line", "bad", True), ("discord", "study", True), ("telegram", "a", False)]:
        with pytest.raises(ValueError):
            call(service, "addAccount", platform=platform, label=label, confirmed=approved)
    assert not call(service, "archiveRows")["rows"]
    assert not (service.root / "daily-v1.bin").exists()


def test_local_market_preview_never_starts_code(tmp_path):
    import shutil
    from extension_host import SAMPLES
    h = ExtensionHost(tmp_path)
    market = tmp_path/"catalog"
    shutil.copytree(SAMPLES/"notebook", market/"a")
    (market/"a"/"main.py").write_text('raise RuntimeError("must not run during inspection")')
    (market/"incomplete").mkdir()
    r = call(h, "localMarket", folder=str(market))
    assert r["skipped"] == 1 and r["catalog"][0]["id"] == "sample.notebook"
    assert not h.vault.exists()
    with pytest.raises(ValueError):
        call(h, "localMarket", folder="relative/path")
    add(h, "sample:notebook")
    provider = call(h, "providers")["providers"][0]
    instance = provider["instance"]
    call(h, "suggest", id=provider["id"], instance=instance, text="fictitious", confirmed=True)
    stats = call(h, "market")["usage"][instance]
    assert stats["count"] == 1 and stats["lastMs"] >= 0 and "fictitious" not in str(stats)
