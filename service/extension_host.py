"""Desktop owner extension host. Trusted local programs, never an OS sandbox.

A reviewed package is exactly two files. A one-shot JSON-RPC worker only receives
the operation and data for the selected extension. No cookies, tools, other
accounts, native inbox previews or guest routes are passed to the worker.
"""
import asyncio
import base64
import imagesize
import personal_history as ph
import daily
import threading
import contextlib
import hashlib
import json
import os
from pathlib import Path
import re
import secrets
import shutil
import subprocess
import sys
import tempfile
import time
import unicodedata

from own_tools import KEEP, seal, unseal
from settings import ROOT

BUILTINS = ("postcard", "pocket", "notebook", "node-echo", "lagoon", "parcel")
SDK = Path(__file__).resolve().parent  # hub_sdk.py, for the extensions written in Python
SAMPLES = ROOT / "extensions"
WEB_SITES = {
    "discord": ("Discord", "https://discord.com/app"),
    "telegram": ("Telegram", "https://web.telegram.org/k/"),
}
SOURCES = {"instagram", "line", "messenger", "threads"}
CAPABILITIES = {"messaging": {"sync", "sendText", "sendRich", "sendFiles"}, "agent": {"reply"}}
SCRIPTS = {"python": "main.py", "node": "main.mjs"}
WIRE = 1024 * 1024
TIMEOUT = 12
INVALID = "Invalid extension data / 擴充資料格式錯誤"
CHANGED = "The extension changed. Review it again / 擴充內容已改變，請重新檢查"
STALE = "Review expired or changed / 確認內容已改變或過期"
BUSY = "Extension operation in progress / 擴充仍在執行"
WRONG = "Account or recipient changed / 帳號或收件人已變更，請重新核對"
UNKNOWN = "Unconfirmed. Check the original chat before trying again / 結果未確認，請先到原平台核對"
FAILED = "Extension did not return a valid result / 擴充執行失敗或回應無效"


def require(ok, message=INVALID):
    if not ok:
        raise ValueError(message)


def ident(value, n=160):
    require(isinstance(value, str) and 0 < len(value) <= n and value == value.strip()
            and not re.search(r"[\x00-\x1f\x7f\u202a-\u202e\u2066-\u2069\ud800-\udfff]", value))
    return value


def text(value):
    require(isinstance(value, str) and value.strip() and len(value) <= 4000
            and not re.search(r"[\0\ud800-\udfff]", value))
    return value


def read_file(path, limit):
    require(path.is_file() and not path.is_symlink() and not path.is_junction())
    with path.open("rb") as file:
        data = file.read(limit + 1)
    require(0 < len(data) <= limit)
    return data


def web_package(site):
    # A bundled document is data only. No arbitrary URL, worker or injected
    # script is accepted, even if an external package copies this manifest.
    require(site in WEB_SITES)
    name, home = WEB_SITES[site]
    raw = read_file(SAMPLES / site / "manifest.json", 16384)
    try:
        spec = json.loads(raw.decode("utf8"))
    except (ValueError, RecursionError):
        raise ValueError(INVALID) from None
    require(isinstance(spec, dict) and set(spec) == {
        "schema", "id", "name", "version", "kind", "runtime", "description", "capabilities", "home"})
    require(type(spec["schema"]) is int and spec["schema"] == 1 and spec["id"] == "web." + site
            and spec["name"] == name and spec["home"] == home and spec["kind"] == "web"
            and spec["runtime"] == "webview2" and spec["capabilities"] == ["openOfficial"])
    require(re.fullmatch(r"[0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5}", ident(spec["version"])))
    ident(spec["description"], 180)
    return dict(spec, location="web:" + site, sample=False, digest=hashlib.sha256(raw).hexdigest())


def matches_panel(entry, site):
    spec = web_package(site)
    if all(entry.get(k) == v for k, v in spec.items()):
        return True
    # Existing previews pinned the same official manifest before the name change.
    # Accept only those exact old bytes and the corresponding unchanged fields.
    previous = {"discord": "aa8bc707d9051a9454ca0759288cf295fb4c247fd14ba0a3ebc10029ed8cff1e",
                "telegram": "0173309eb9d1eb6fd7ad2fbcdacb00078bf9905ea376eb935d2761ae0dfb3c75"}
    if entry.get("digest") != previous[site]:
        return False
    raw = read_file(SAMPLES / site / "manifest.json", 16384)
    legacy = raw.replace(b"NovaHub", b"Nexus")
    if hashlib.sha256(legacy).hexdigest() != previous[site]:
        return False
    spec.update(description=json.loads(legacy)["description"], digest=previous[site])
    return all(entry.get(k) == v for k, v in spec.items())


def custom_site(data):
    from urllib.parse import urlsplit
    name = ident(data.get("name"), 30)
    icon = ident(data.get("icon") or name[0], 6)
    require(name.casefold() not in ("discord", "telegram", "nexus", "agent hub", "novahub", "nova deck"))
    raw = ident(data.get("home"), 300)
    hint = "請使用公開網站的 HTTPS 網址，不含登入資訊、參數或連接埠 / Enter a public HTTPS address"
    require(re.fullmatch(r"https://[a-zA-Z0-9.-]+(?:/[\w./~-]*)?", raw, re.ASCII), hint)
    url = urlsplit(raw)
    host = url.hostname
    require(host and len(host) <= 253 and "." in host and not host.endswith(
        (".local", ".localhost", ".arpa", ".internal", ".lan", ".test", ".invalid", ".onion"))
        and re.fullmatch("[a-z]{2,63}", host.split(".")[-1])
        and all(re.fullmatch("[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?", p)
                and not p.startswith("xn--") for p in host.split("."))
        and ".." not in url.path and "//" not in url.path, hint)
    require(host not in ("discord.com", "web.telegram.org"), "請改用內建擴充 / Use the bundled site")
    return dict(name=name, icon=icon, home="https://"+host+(url.path or "/"))


def custom_panels(entries):
    sites = []
    for key, entry in entries.items():
        if entry["kind"] != "web" or not entry["enabled"] or not re.fullmatch("web.site-[a-f0-9]{16}", key):
            continue
        try:
            if entry.get("accountFor"):
                platform = entry["accountFor"]
                if platform in daily.ACCOUNT_SITES and entry["home"] == daily.ACCOUNT_SITES[platform]:
                    sites.append(dict(site=key[4:], accountFor=platform, name=entry["name"],
                                      icon=entry["icon"], home=entry["home"]))
            else:
                sites.append(dict(site=key[4:], **custom_site(entry)))
        except ValueError:
            continue
    return sites


def web_panels(entries):
    sites = []
    for site in WEB_SITES:
        entry = entries.get("web." + site)
        if not entry or not entry["enabled"] or entry.get("kind") != "web":
            continue
        try:
            if matches_panel(entry, site):
                sites.append(site)
        except (OSError, ValueError):
            continue
    custom = custom_panels(entries)
    return dict(sites=sites+[s["site"] for s in custom], custom=custom) if custom else dict(sites=sites)


def package(location):
    require(isinstance(location, str) and len(location) <= 1024)
    if location.startswith("web:"):
        return web_package(location[4:]), None
    builtin = location.removeprefix("sample:") if location.startswith("sample:") else None
    if builtin is not None:
        require(builtin in BUILTINS)
        root = SAMPLES / builtin
    else:
        root = Path(location)
        require(root.is_absolute() and not root.drive.startswith("\\") and not root.is_symlink()
                and not root.is_junction(), "Choose a local folder / 請使用本機絕對路徑")
        root = root.resolve(strict=True)
        require(not root.drive.startswith("\\"))
    raw = read_file(root / "manifest.json", 16384)
    try:
        spec = json.loads(raw.decode("utf-8-sig"))
    except (ValueError, RecursionError):
        raise ValueError(INVALID) from None
    require(isinstance(spec, dict) and set(spec) == {
        "schema", "id", "name", "version", "kind", "runtime", "description", "capabilities"})
    require(type(spec["schema"]) is int and spec["schema"] == 1)
    require(re.fullmatch(r"[a-z][a-z0-9.-]{1,60}", ident(spec["id"])))
    require(re.fullmatch(r"[0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5}", ident(spec["version"])))
    ident(spec["name"], 48)
    ident(spec["description"], 280)
    require(spec["id"] not in {"web." + site for site in WEB_SITES})
    kind, runtime, caps = ident(spec["kind"]), ident(spec["runtime"]), spec["capabilities"]
    require(kind in CAPABILITIES and runtime in SCRIPTS)
    require(isinstance(caps, list) and all(isinstance(x, str) for x in caps)
            and len(caps) == len(set(caps)) and set(caps) <= CAPABILITIES[kind]
            and ("sync" if kind == "messaging" else "reply") in caps)
    require("sendFiles" not in caps or "sendRich" in caps)
    require("sendRich" not in caps or "sendText" in caps)
    script = read_file(root / SCRIPTS[runtime], 512 * 1024)
    digest = hashlib.sha256(raw + b"\x00" + script).hexdigest()
    return dict(spec, location=location, digest=digest, sample=builtin is not None), script


async def invoke(entry, method, params, root):
    require(entry["kind"] in CAPABILITIES)
    info, script = package(entry["location"])
    require(info["digest"] == entry["digest"], CHANGED)
    token = secrets.token_hex(16)
    raw = json.dumps(dict(jsonrpc="2.0", id=token, method=method, params=params),
                     ensure_ascii=False, separators=(",", ":")).encode("utf-8")
    require(len(raw) < WIRE)
    env = {k: v for k, v in os.environ.items() if k.upper() in KEEP}
    with tempfile.TemporaryDirectory(dir=root, prefix="run-") as run:
        file = Path(run) / SCRIPTS[info["runtime"]]
        file.write_bytes(script)
        if info["runtime"] == "python":
            # The installer includes its own Python and SDK. Ignore user site and PYTHONPATH.
            args = [sys.executable, "-I", "-B", "-X", "utf8", "-c",
                    "import runpy,sys;sys.path.insert(0,sys.argv[1]);runpy.run_path(sys.argv[2],run_name='__main__')",
                    str(SDK), str(file)]
        else:
            exe = shutil.which("node.exe")
            require(exe and Path(exe).is_absolute(), "Node.js is required / 此擴充需另有 Node.js")
            args = [exe, str(file)]
        proc = await asyncio.create_subprocess_exec(
            *args, cwd=run, env=env, stdin=asyncio.subprocess.PIPE, stdout=asyncio.subprocess.PIPE,
            stderr=asyncio.subprocess.DEVNULL, limit=WIRE, creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
        try:
            async with asyncio.timeout(TIMEOUT):
                proc.stdin.write(raw + b"\n")
                await proc.stdin.drain()
                proc.stdin.close()
                line = await proc.stdout.readuntil(b"\n")
                require(not await proc.stdout.read(1) and await proc.wait() == 0, FAILED)
                reply = json.loads(line.decode("utf-8"))
                require(isinstance(reply, dict) and reply.get("jsonrpc") == "2.0" and reply.get("id") == token
                        and set(reply) == {"jsonrpc", "id", "result"} and isinstance(reply["result"], dict), FAILED)
                return reply["result"]
        except (TimeoutError, asyncio.IncompleteReadError, asyncio.LimitOverrunError, RecursionError,
                json.JSONDecodeError, UnicodeError):
            raise ValueError(FAILED) from None
        finally:
            if proc.returncode is None:
                with contextlib.suppress(ProcessLookupError):
                    proc.kill()
                with contextlib.suppress(TimeoutError):
                    await asyncio.wait_for(proc.wait(), 2)


def photo(value):
    require(isinstance(value, str) and 0 < len(value) <= 350000)
    header, _, payload = value.partition(",")
    require(header in ("data:image/png;base64", "data:image/jpeg;base64"))
    try:
        raw = base64.b64decode(payload, validate=True)
        require(len(raw) <= 256 * 1024)
        imagesize.check("PNG" if "png" in header else "JPEG", raw)
    except (ValueError, IndexError):
        raise ValueError(INVALID) from None
    return value


def document(value):
    # Only bounded inline content. A worker cannot refer to a URL or a path on the owner's PC.
    require(isinstance(value, dict) and set(value) == {"name", "data"})
    name = ident(value["name"], 96)
    # Any name a person gives a file, except what is a path, a device or invisible to the eye.
    require(re.fullmatch(r'[^\\/:*?"<>|.][^\\/:*?"<>|]*\.(?:pdf|txt|md)', name, re.I)
            and not any(unicodedata.category(c) in ("Cc", "Cf", "Cn", "Co", "Cs", "Zl", "Zp") for c in name)
            and not re.fullmatch(r"(?:con|nul|aux|prn|conin\$|conout\$|com[\d¹²³]|lpt[\d¹²³]) *\..*", name, re.I))
    data = value["data"]
    require(isinstance(data, str) and 0 < len(data) <= 349528)
    try:
        raw = base64.b64decode(data, validate=True)
        require(0 < len(raw) <= 262144 and base64.b64encode(raw).decode("ascii") == data)
        if name.lower().endswith(".pdf"):
            require(raw.startswith(b"%PDF-") and b"%%EOF" in raw[-1024:])
        else:
            require("\x00" not in raw.decode("utf8"))
    except (ValueError, UnicodeError):
        raise ValueError(INVALID) from None
    return dict(name=name, data=data)


def content(m):
    result = {}
    if m.get("image") is not None:
        result["image"] = photo(m["image"])
    if m.get("file") is not None:
        require("image" not in result)
        result["file"] = document(m["file"])
    result["text"] = "" if result and m.get("text", "") == "" else text(m.get("text"))
    if m.get("replyTo") is not None:
        result["replyTo"] = ident(m["replyTo"])
    return result


def validate_sync(result, previous):
    account = ident(result.get("accountId"))
    label = ident(result.get("account"), 80)
    require(not previous or previous["id"] == account, WRONG)
    source = result.get("chats")
    require(isinstance(source, list) and len(source) <= 100)
    seen, chats = set(), []
    for chat in source:
        require(isinstance(chat, dict) and type(chat.get("direct")) is bool)
        key = ident(chat.get("id"))
        require(key not in seen)
        seen.add(key)
        messages = chat.get("messages")
        require(isinstance(messages, list) and len(messages) <= 100)
        ids, history = set(), []
        for m in messages:
            require(isinstance(m, dict) and type(m.get("mine")) is bool)
            mid = ident(m.get("id"))
            require(mid not in ids and type(m.get("at")) is int and 0 < m["at"] <= 253402300799999)
            ids.add(mid)
            item = dict(id=mid, at=m["at"], mine=m["mine"], **content(m))
            require(item.get("replyTo") != mid)
            if "delivery" in m:
                require(m["mine"] and m["delivery"] in ("accepted", "delivered", "read"))
                item["delivery"] = m["delivery"]
            history.append(item)
        chats.append(dict(id=key, title=ident(chat.get("title"), 100), direct=chat["direct"], messages=history))
    return dict(id=account, name=label), chats


def merge_history(old, new):
    messages = {m["id"]: m for m in old}
    for m in new:
        prior = messages.get(m["id"])
        if prior:
            require(prior["mine"] == m["mine"], WRONG)
            stages = [None, "accepted", "delivered", "read"]
            if stages.index(prior.get("delivery")) > stages.index(m.get("delivery")):
                m = dict(m, delivery=prior["delivery"])
        messages[m["id"]] = m
    return sorted(messages.values(), key=lambda m: m["at"])[-300:]


def visible(entry):
    safe = {k: entry[k] for k in ("id", "instance", "name", "description", "version", "kind", "runtime",
                                   "capabilities", "enabled", "send", "sample", "digest", "pending")}
    if entry["kind"] == "web":
        safe.update(home=entry["home"], icon=entry.get("icon"))
        if entry["id"] in ("web.discord", "web.telegram"):
            safe["description"] = safe["description"].replace("Nexus", "NovaHub")
    if not entry["enabled"] and entry["pending"]:
        safe["pending"] = {"request": entry["pending"]["request"]}
    if entry["enabled"]:
        safe.update(account=entry["account"], chats=entry["chats"], history=entry["history"])
    return safe


def fingerprint(review):
    # Match on the reviewed identity and exact content, never a display name alone.
    values = [review["instance"], review["account"]["id"], review["chat"], review["text"]]
    if "replyTo" in review or "image" in review:
        values.extend([review.get("replyTo"), review.get("image")])
    if "file" in review:
        values.extend([review.get("replyTo"), review["file"]])
    return hashlib.sha256(json.dumps(values, ensure_ascii=False).encode()).hexdigest()


def uid():
    return secrets.token_hex(16)


def chat_of(entry, key):
    return next((c for c in entry["chats"] if c["id"] == key and c["direct"] and not c.get("missing")), None)


class ExtensionHost:
    def __init__(self, folder):
        self.root = Path(folder) / "extensions-v1"
        self.vault = self.root / "workspace.bin"
        self.tickets = {}
        self.busy = False
        self.usage = {}
        self.desk_lock = threading.Lock()

    async def timed(self, entry, method, params, root):
        start = time.monotonic()
        try:
            return await invoke(entry, method, params, root)
        finally:
            stats = self.usage.setdefault(entry["instance"], dict(count=0, lastMs=0))
            stats["lastMs"] = round((time.monotonic() - start) * 1000)
            stats["count"] += 1

    def load(self):
        if not self.vault.exists():
            return dict(version=1, entries={}, people={})
        try:
            state = unseal(read_file(self.vault, 24000000).decode("ascii"))
            require(state["version"] == 1 and isinstance(state["entries"], dict) and isinstance(state["people"], dict))
            return state
        except Exception:
            raise ValueError("Encrypted workspace unavailable / 無法讀取已加密的擴充資料，已保留原檔") from None

    def save(self, state):
        self.root.mkdir(exist_ok=True, parents=True)
        tmp = self.root / ("pending-" + uid())
        try:
            data = seal(state)
            require(len(data) <= 24000000, "Extension storage full / 擴充儲存空間已滿")
            tmp.write_text(data, encoding="ascii")
            os.replace(tmp, self.vault)
        finally:
            tmp.unlink(missing_ok=True)

    def issue(self, op, details):
        key = uid()
        self.tickets[key] = (time.monotonic() + 120, op, details)
        return key

    def take(self, op, key):
        ticket = self.tickets.pop(ident(key), None)
        require(ticket and ticket[0] >= time.monotonic() and ticket[1] == op, STALE)
        return ticket[2]

    def view(self, state):
        return dict(webSites=web_panels(state["entries"])["sites"], extensions=[visible(v) for v in state["entries"].values()],
                    people=list(state["people"].values()))

    def desk(self, data):
        # An encrypted attachment write must not block the startup site catalog.
        with self.desk_lock:
            try:
                return daily.workspace(self.root, data)
            except (OSError, UnicodeError, RecursionError):
                raise ValueError(FAILED) from None

    async def request(self, data):
        if data.get("op") in ("desk", "saveDesk"):
            return await asyncio.to_thread(self.desk, data)
        require(not self.busy, BUSY)
        self.busy = True
        try:
            self.tickets = {k: v for k, v in self.tickets.items() if v[0] >= time.monotonic()}
            require(len(self.tickets) < 64 or data.get("op") not in ("inspect", "prepare"), BUSY)
            return await self._request(data)
        except (OSError, UnicodeError, RecursionError):
            raise ValueError(FAILED) from None
        finally:
            self.busy = False

    async def _request(self, data):
        op = ident(data.get("op"))
        state = self.load()
        entries = state["entries"]
        if op == "market":
            catalog = []
            for location in ["web:"+v for v in WEB_SITES] + ["sample:"+v for v in BUILTINS]:
                spec, _ = package(location)
                catalog.append({k: spec[k] for k in ("id","name","version","kind","description","capabilities","location")})
            return dict(catalog=catalog, usage={e["instance"]:self.usage[e["instance"]]
                        for e in entries.values() if e["instance"] in self.usage})
        if op == "localMarket":
            # Only user-selected local folders, one level deep. Never execute previews.
            root = Path(ident(data.get("folder"), 1024))
            require(root.is_absolute() and not root.drive.startswith("\\") and not root.is_junction()
                    and not root.is_symlink() and root.is_dir(), "請選擇本機目錄 / Local directory only")
            folder = root.resolve(strict=True)
            require(not folder.drive.startswith("\\"))
            catalog, skipped = [], 0
            for i, child in enumerate(folder.iterdir()):
                require(i < 200, "資料夾項目過多 / Choose a smaller catalog")
                if child.is_symlink() or child.is_junction() or not child.is_dir():
                    continue
                try:
                    spec, _ = package(str(child))
                    catalog.append({k: spec[k] for k in ("id","name","version","kind","description","capabilities","location")})
                except (ValueError, OSError):
                    skipped += 1
            return dict(catalog=catalog, skipped=skipped)
        if op in ("addSite", "addAccount"):
            require(data.get("confirmed") is True and len(entries) < 24)
            if op == "addAccount":
                platform = ident(data.get("platform"))
                require(platform in daily.ACCOUNT_SITES)
                label = ident(data.get("label"), 24)
                name = platform.title()+" · "+label
                require(not any(e["name"].casefold() == name.casefold() for e in entries.values()), "帳號名稱重複 / Label in use")
                site = dict(name=name, home=daily.ACCOUNT_SITES[platform], icon=label[0], accountFor=platform)
            else:
                site = custom_site(data)
                require(not any(e.get("home") == site["home"] for e in entries.values()), "已加入此網址 / Already added")
            key = "web.site-" + uid()[:16]
            entries[key] = dict(**site, id=key, instance=uid(), enabled=True, version="1.0.0", sample=False,
                                capabilities=["openOfficial"], runtime="webview2", description=site["home"],
                                kind="web", digest="", pending=None, send=False, history=[], chats=[], account=None)
            self.save(state)
            return self.view(state)
        if op in ("archiveRows", "previewHistory", "importHistory", "dropHistory", "saveExcerpt", "cancelHistory"):
            available = web_panels(entries)["sites"]
            if op == "archiveRows":
                return dict(rows=ph.rows(state, available))
            if op == "cancelHistory":
                self.take("history", data.get("ticket"))
                return dict(ok=True)
            site = ident(data.get("site"))
            require(site in ph.SITES and site in available, "請先啟用對應的網頁擴充 / Enable the web connector")
            entry = entries["web."+site]
            if op == "previewHistory":
                require(isinstance(data.get("_raw"), bytes))
                batch = await asyncio.to_thread(ph.parse, site, data["_raw"], data.get("label"))
                self.tickets = {k: v for k, v in self.tickets.items() if v[1] != "history"}
                batch["instance"] = entry["instance"]
                return dict(ticket=self.issue("history", batch), **ph.preview(batch))
            require(data.get("confirmed") is True)
            if op == "importHistory":
                batch = self.take("history", data.get("ticket"))
                require(batch["site"] == site and batch["instance"] == entry["instance"], STALE)
                result = ph.merge(state, batch, data.get("selected"))
            elif op == "saveExcerpt":
                result = ph.excerpt(state, site, data)
            else:
                key = ident(data.get("thread"))
                require(state.get("archives", {}).get(key, {}).get("site") == site, STALE)
                ph.forget(state, {key})
                self.tickets = {k: v for k, v in self.tickets.items() if v[1] != "history"}
                result = dict(ok=True)
            self.save(state)
            return result
        if op == "webPanels":
            return web_panels(entries)
        if op == "list":
            return self.view(state)
        if op == "providers":
            return dict(providers=[dict(id=e["id"], name=e["name"], instance=e["instance"], sample=e["sample"])
                                   for e in entries.values() if e["enabled"] and e["kind"] == "agent"])
        if op == "cancel":
            self.take("send", data.get("ticket"))
            return self.view(state)
        if op == "inspect":
            known = None
            if data.get("path") is None:
                known = entries.get(ident(data.get("id")))
                require(known and known["instance"] == data.get("instance") and known.get("location"), STALE)
            spec, _ = package(known["location"] if known else data["path"])
            old = entries.get(spec["id"])
            if known:
                require(old is known, "This folder now holds another extension / 這個資料夾已換成別的擴充")
            if old:
                self.replaceable(old, spec)
                return dict(review=dict(spec, replaces=dict(version=old["version"], send=old["send"])),
                            ticket=self.issue("install", spec))
            return dict(review=spec, ticket=self.issue("install", spec))
        if op == "install":
            spec = self.take("install", data.get("ticket"))
            require(data.get("trusted") is True, "Review required / 請確認可信任此程式")
            old = entries.get(spec["id"])
            if old:
                self.replaceable(old, spec)
            else:
                require(len(entries) < 24)
            current, _ = package(spec["location"])
            require(current == spec, CHANGED)
            if old:
                # The chats, account and links are the owner's. Sending was granted to the earlier code.
                old.update(spec, send=False)
                self.tickets = {k: t for k, t in self.tickets.items() if t[2].get("instance") != old["instance"]}
            else:
                entries[spec["id"]] = dict(spec, instance=uid(), enabled=True, send=False,
                                           pending=None, account=None, chats=[], history=[])
        elif op in {"link", "unlink", "deletePerson", "prefer", "renamePerson"}:
            self.people(state, data)
        else:
            entry = entries.get(ident(data.get("id")))
            require(entry and entry["instance"] == data.get("instance"), STALE)
            if op in {"enable", "grant", "remove", "resolve"}:
                self.manage(state, entry, data)
            else:
                require(entry["enabled"], "Disabled / 擴充已停用")
                if op == "suggest":
                    require(entry["kind"] == "agent" and "reply" in entry["capabilities"]
                            and data.get("confirmed") is True, STALE)
                    answer = await self.timed(entry, "agent.reply", dict(text=text(data.get("text")), history=[]), self.root)
                    return dict(suggestion=text(answer.get("text")), instance=entry["instance"])
                if op == "ask":
                    require(entry["kind"] == "agent" and "reply" in entry["capabilities"])
                    prompt = text(data.get("text"))
                    thread = entry["history"]
                    result = await self.timed(entry, "agent.reply", dict(text=prompt, history=thread[-12:]), self.root)
                    thread.extend([dict(id=uid(), text=prompt, mine=True, at=int(time.time()*1000)),
                                   dict(id=uid(), text=text(result.get("text")), mine=False, at=int(time.time()*1000))])
                    entry["history"] = thread[-100:]
                else:
                    require(entry["kind"] == "messaging" and "sync" in entry["capabilities"])
                    if op == "sync":
                        await self.sync(entry)
                    elif op == "prepare":
                        return self.prepare(entry, data)
                    elif op == "send":
                        await self.send(state, entry, data)
                    else:
                        raise ValueError(INVALID)
        self.save(state)
        return self.view(state)

    @staticmethod
    def replaceable(old, spec):
        # Only the same extension from the same place takes over what Hub has kept for it.
        require(old.get("location") == spec["location"] and old["kind"] == spec["kind"],
                "Already installed / 已經安裝此擴充")
        require(any(old.get(k) != v for k, v in spec.items()), "No changes / 內容沒有改變，不需要更新")
        require(not old["pending"], UNKNOWN)

    def manage(self, state, entry, data):
        op = data["op"]
        if op == "resolve":
            require(entry["pending"] and data.get("request") == entry["pending"]["request"]
                    and data.get("checked") is True, STALE)
            entry["pending"] = None
        elif op == "remove":
            require(data.get("confirmed") is True and not entry["pending"], UNKNOWN)
            if entry["kind"] == "web":
                ph.forget(state, {k for k, c in state.get("archives", {}).items() if c["site"] == entry["id"][4:]})
            del state["entries"][entry["id"]]
            for person in state["people"].values():
                person["links"] = [l for l in person["links"] if l.get("instance") != entry["instance"]]
                if not any(l["id"] == person.get("preferred") for l in person["links"]):
                    person.pop("preferred", None)
            state["people"] = {key: p for key, p in state["people"].items() if p["links"]}
        else:
            value = data.get("enabled")
            require(type(value) is bool)
            if op == "enable":
                entry["enabled"] = value
                entry["send"] = False
            else:
                require(entry["enabled"] and entry["kind"] == "messaging" and "sendText" in entry["capabilities"])
                entry["send"] = value
        self.tickets = {k: t for k, t in self.tickets.items() if t[2].get("instance") != entry["instance"]}

    async def sync(self, entry):
        result = await self.timed(entry, "messaging.sync", {}, self.root)
        account, chats = validate_sync(result, entry["account"])
        old = {c["id"]: c for c in entry["chats"]}
        for chat in chats:
            previous = old.get(chat["id"])
            if previous:
                require(previous["direct"] == chat["direct"], WRONG)
                chat["messages"] = merge_history(previous["messages"], chat["messages"])
        present = {c["id"] for c in chats}
        chats.extend(dict(c, missing=True) for c in old.values() if c["id"] not in present)
        require(len(chats) <= 200, "Too many saved chats / 已達對話上限")
        entry["account"], entry["chats"] = account, chats

    def prepare(self, entry, data):
        require(entry["send"] and "sendText" in entry["capabilities"] and not entry["pending"], UNKNOWN)
        chat = chat_of(entry, ident(data.get("chat")))
        require(chat and entry["account"] and data.get("accountId") == entry["account"]["id"]
                and data.get("title") == chat["title"], WRONG)
        review = dict(instance=entry["instance"], name=entry["name"], account=entry["account"],
                      chat=chat["id"], title=chat["title"], **content(data))
        if "file" in review:
            require("sendFiles" in entry["capabilities"])
        if "image" in review or "replyTo" in review:
            require("sendRich" in entry["capabilities"])
        if "replyTo" in review:
            quoted = next((m for m in chat["messages"] if m["id"] == review["replyTo"]), None)
            require(quoted is not None, STALE)
            review["quote"] = content(quoted)
        # A revision supersedes every prior preview for this installation.
        self.tickets = {k: t for k, t in self.tickets.items() if t[2].get("instance") != entry["instance"]}
        recent = entry.get("receipts", {}).get(fingerprint(review), 0)
        review["duplicate"] = time.time() - recent < 300
        review["expires"] = int(time.time()) + 120
        return dict(review=review, ticket=self.issue("send", review))

    async def send(self, state, entry, data):
        review = self.take("send", data.get("ticket"))
        require(entry["send"] and "sendText" in entry["capabilities"] and not entry["pending"]
                and review["instance"] == entry["instance"] and data.get("confirmed") is True, STALE)
        require(not review["duplicate"] or data.get("repeat") is True, "Recent duplicate / 這則訊息剛送過")
        await self.sync(entry)
        require(time.time() <= review["expires"], STALE)
        chat = chat_of(entry, review["chat"])
        require(chat and entry["account"] == review["account"] and chat["title"] == review["title"], WRONG)
        if "replyTo" in review:
            quoted = next((m for m in chat["messages"] if m["id"] == review["replyTo"]), None)
            require(quoted and content(quoted) == review["quote"], STALE)
        payload = content(review)
        require("file" not in payload or "sendFiles" in entry["capabilities"])
        rich = "replyTo" in payload or "image" in payload or "file" in payload
        require(not rich or "sendRich" in entry["capabilities"])
        request = uid()
        # Persist before handing off. A crash, stale response or timeout must not cause an automatic replay.
        entry["pending"] = dict(request=request, title=chat["title"], chat=chat["id"], **payload)
        self.save(state)
        try:
            result = await self.timed(entry, "messaging.sendRich" if rich else "messaging.sendText",
                                  dict(requestId=request, accountId=entry["account"]["id"],
                                       chatId=chat["id"], **payload), self.root)
            require(result.get("requestId") == request and result.get("accountId") == entry["account"]["id"]
                    and result.get("chatId") == chat["id"] and result.get("status") == "accepted")
            mid = ident(result.get("messageId"))
            existing = next((m for m in chat["messages"] if m["id"] == mid), None)
            require(not existing or existing["mine"] and content(existing) == payload)
            if not existing:
                chat["messages"] = merge_history(chat["messages"], [
                    dict(id=mid, at=int(time.time()*1000), mine=True, accepted=True, delivery="accepted", **payload)])
            now = time.time()
            entry["receipts"] = {k: at for k, at in entry.get("receipts", {}).items() if now - at < 300}
            entry["receipts"][fingerprint(review)] = now
            entry["pending"] = None
        except (ValueError, OSError, RecursionError):
            raise ValueError(UNKNOWN) from None

    def people(self, state, data):
        # Native previews never leave the desktop UI. The vault stores only
        # opaque receipt keys chosen by the user, not the corresponding text.
        people = state["people"]
        person = people.get(ident(data["person"])) if data.get("person") else None
        if data.get("person"):
            require(person, STALE)
        if data["op"] == "renamePerson":
            require(person and data.get("confirmed") is True)
            person["name"] = ident(data.get("name"), 48)
            return
        if data["op"] == "prefer":
            require(person and any(l["id"] == data.get("link") for l in person["links"]), STALE)
            person["preferred"] = data["link"]
            return
        if data["op"] == "deletePerson":
            require(person and data.get("confirmed") is True)
            del people[person["id"]]
            return
        if data["op"] == "unlink":
            require(person and any(l["id"] == data.get("link") for l in person["links"]), STALE)
            person["links"] = [l for l in person["links"] if l["id"] != data["link"]]
            if person.get("preferred") == data["link"]:
                person.pop("preferred")
            if not person["links"]:
                del people[person["id"]]
            return
        if not person:
            require(len(people) < 200)
            person = dict(id=uid(), name=ident(data.get("name"), 48), links=[])
            people[person["id"]] = person
        require(data.get("confirmed") is True)
        if data.get("archive"):
            key = ident(data["archive"])
            site = ident(data.get("source"))
            require(site in web_panels(state["entries"])["sites"]
                    and state.get("archives", {}).get(key, {}).get("site") == site, STALE)
            require(not any(l.get("archive") == key for p in people.values() for l in p["links"]),
                    "此對話已綁定 / Already linked")
            target = dict(id=uid(), source=site, archive=key)
        elif data.get("source"):
            source = ident(data["source"])
            keys = data.get("keys")
            require(source in SOURCES and isinstance(keys, list) and 1 <= len(keys) <= 512)
            require(all(re.fullmatch(r"(?:inbox-[a-f0-9]{32}|"+source+r"-\d{1,10}-\d{1,20})", ident(k)) for k in keys))
            require(len(keys) == len(set(keys)))
            target = dict(id=uid(), source=source, keys=keys)
            anchors = set(keys)
            matches = [(owner, link) for owner in people.values() for link in owner["links"]
                       if link.get("source") == source and not anchors.isdisjoint(link["keys"])]
            if matches:
                require(len(matches) == 1 and matches[0][0] is person, "Conflicting contact links / 這些來訊的聯絡人連結有衝突")
                matches[0][1]["keys"] = keys
                return
        else:
            entry = state["entries"].get(ident(data.get("id")))
            require(entry and entry["instance"] == data.get("instance") and entry["enabled"]
                    and entry["kind"] == "messaging" and entry["account"]
                    and entry["account"]["id"] == data.get("accountId"), WRONG)
            chat = chat_of(entry, ident(data.get("chat")))
            require(chat and chat["title"] == data.get("title"), WRONG)
            for owner in people.values():
                require(not any(link.get("instance") == entry["instance"] and link.get("chat") == chat["id"]
                                for link in owner["links"]), "Already linked / 此對話已綁定")
            target = dict(id=uid(), instance=entry["instance"], accountId=entry["account"]["id"],
                          chat=chat["id"], title=chat["title"])
        require(len(person["links"]) < 20)
        person["links"].append(target)
