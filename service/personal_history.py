"""Import owner-selected files only. Do not extract archives, fetch media or read web profiles."""
import csv
import hashlib
import io
import json
import re
import time
import zipfile
from datetime import datetime, timezone

SITES = ("discord", "telegram")
LIMIT = 32 * 1024 * 1024
BAD = "請選擇 Discord 資料包 ZIP 或 Telegram Desktop 的 result.json / Unsupported export"
FULL = "紀錄超過本機容量，請改選較少對話 / Select fewer or smaller chats"


def need(condition, reason=BAD):
    if not condition:
        raise ValueError(reason)


def number(value):
    if type(value) in (int, str) and re.fullmatch(r"[1-9][0-9]{0,21}", str(value)):
        return str(value)
    return ""


def digest(*parts):
    # Source, owner, conversation and message scopes are never inferred from a name.
    return hashlib.sha256(json.dumps(parts, ensure_ascii=False).encode()).hexdigest()[:32]


def clean(value):
    return re.sub(r"[\x00-\x1f\x7f\u202a-\u202e\u2066-\u2069\ud800-\udfff]", "", value).strip()[:100] if isinstance(value, str) else ""


def when(raw):
    try:
        if isinstance(raw, str) and raw.isdecimal():
            ms = int(raw)*1000
        else:
            d = datetime.fromisoformat(str(raw).replace("Z", "+00:00"))
            ms = int((d if d.tzinfo else d.replace(tzinfo=timezone.utc)).timestamp()*1000)
        return ms if 0 < ms < 253402300800000 else 0
    except (ValueError, OSError, OverflowError):
        return 0


def add(result, name, owner, channel, lines):
    site = result["site"]
    ref = digest(site, owner, channel)
    key = "web-" + ref
    saved = {}
    for mid, text, at, mine, reply in lines:
        if not (mid and isinstance(text, str) and text.strip() and len(text) <= 16384 and at
                and not re.search(r"[\x00\ud800-\udfff]", text)):
            result["skipped"] += 1
            continue
        uid = "msg-" + digest(ref, mid)
        message = dict(key=uid, at=at, mine=mine, preview=text)
        if reply and reply != mid:
            message["replyTo"] = "msg-" + digest(ref, reply)
        if uid in saved:
            need(saved[uid] == message, "訊息識別衝突 / Conflicting message IDs")
            result["skipped"] += 1
        saved[uid] = message
        need(len(saved) <= 50000, FULL)
    if saved:
        need(key not in result["chats"])
        result["chats"][key] = dict(id=key, title=clean(name) or site.title()+" · "+channel[-5:],
                                    lines=sorted(saved.values(), key=lambda m: m["at"]))


def telegram(data, result, label):
    root = json.loads(data.decode("utf-8-sig"))
    need(isinstance(root, dict))
    chats = root.get("chats", {}).get("list") if "chats" in root else [root]
    need(isinstance(chats, list))
    account = number(root.get("personal_information", {}).get("user_id"))
    for chat in chats:
        if not isinstance(chat, dict) or chat.get("type") != "personal_chat":
            result["excluded"] += 1
            continue
        peer = number(chat.get("id"))
        rows = chat.get("messages")
        need(peer and isinstance(rows, list))
        users = {m.get("from_id") for m in rows if isinstance(m, dict) and m.get("type") == "message"
                 and re.fullmatch("user[1-9][0-9]{0,21}", str(m.get("from_id", "")))}
        others = users - {"user"+peer}
        owner = account or (next(iter(others))[4:] if len(others) == 1 else "")
        need(not owner or owner != peer)
        if not owner and rows:
            need(label, "此匯出檔缺少帳號識別，請填入固定的本機帳號代稱 / Enter a local account label")
        def lines():
            for m in rows:
                if not isinstance(m, dict) or m.get("type") != "message":
                    result["skipped"] += 1
                    continue
                sender = m.get("from_id")
                if sender not in ("user"+peer, "user"+owner if owner else "no-sender"):
                    result["skipped"] += 1
                    continue
                body = m.get("text")
                if isinstance(body, list):
                    body = "".join(v if isinstance(v, str) else v["text"] for v in body)
                yield (number(m.get("id")), body, when(m.get("date_unixtime") or m.get("date")),
                       sender != "user"+peer, number(m.get("reply_to_message_id")))
        add(result, chat.get("name"), owner or "label:"+label, peer, lines())


def discord(data, result, label):
    with zipfile.ZipFile(io.BytesIO(data)) as z:
        need(len(z.infolist()) <= 30000, FULL)
        files = {}
        consumed = 0
        for info in z.infolist():
            path = info.filename.lower().replace("\\", "/")
            if re.fullmatch(r"(?:[^/]+/)?(?:account/user\.json|messages/(?:index\.json|c?[0-9]+/(?:messages\.(?:json|csv)|channel\.json)))", path):
                path = path[path.index("messages/"):] if "messages/" in path else "account/user.json"
                need(path not in files and not info.flag_bits & 1)
                files[path] = info
        def read(path):
            nonlocal consumed
            info = files[path]
            consumed += info.file_size
            need(consumed <= LIMIT*2 and info.file_size <= LIMIT, FULL)
            return z.read(info).decode("utf-8-sig")
        owner = number(json.loads(read("account/user.json")).get("id")) if "account/user.json" in files else ""
        index = json.loads(read("messages/index.json")) if "messages/index.json" in files else {}
        for path in files:
            if not path.endswith("/channel.json"):
                continue
            meta = json.loads(read(path))
            cid = number(meta.get("id"))
            need(cid and cid == path.split("/")[1].lstrip("c"))
            participants = meta.get("recipients", [])
            if (str(meta.get("type")).lower() not in ("1", "dm", "direct_message")
                    or meta.get("guild") or meta.get("guild_id") or len(participants) > 2):
                result["excluded"] += 1
                continue
            title = clean(index.get(cid)) or clean(meta.get("name"))
            prefix = path.rsplit("/", 1)[0] + "/messages."
            if prefix+"json" in files:
                rows = json.loads(read(prefix+"json"))
                need(isinstance(rows, list))
            elif prefix+"csv" in files:
                rows = csv.DictReader(io.StringIO(read(prefix+"csv")))
            else:
                result["excluded"] += 1
                continue
            def lines():
                for row in rows:
                    item = {k.lower(): v for k, v in row.items()}
                    yield (number(item.get("id")), item.get("contents", item.get("content")),
                           when(item.get("timestamp")), True, "")
            add(result, title, owner or "channel:"+cid, cid, lines())


def parse(site, data, label=""):
    need(site in SITES and 0 < len(data) <= LIMIT)
    result = dict(site=site, skipped=0, excluded=0, chats={})
    try:
        (discord if site == "discord" else telegram)(data, result, clean(label))
    except (TypeError, KeyError, UnicodeError, AttributeError, zipfile.BadZipFile, RuntimeError,
            csv.Error, RecursionError, OSError, json.JSONDecodeError, OverflowError, NotImplementedError):
        raise ValueError(BAD) from None
    need(result["chats"], "沒有可匯入的一對一文字訊息 / No direct messages with text")
    need(len(result["chats"]) <= 3000, FULL)
    return result

def preview(batch):
    return dict(site=batch["site"], skipped=batch["skipped"], excluded=batch["excluded"],
                chats=[dict(id=c["id"], title=c["title"], count=len(c["lines"]),
                            sample=c["lines"][-1]["preview"][:90]) for c in batch["chats"].values()])


def merge(state, batch, selected):
    need(isinstance(selected, list) and 1 <= len(selected) <= 100 and all(isinstance(i, str) for i in selected))
    need(len(set(selected)) == len(selected))
    collection = state.setdefault("archives", {})
    added = duplicate = 0
    for key in selected:
        need(key in batch["chats"])
        picked = batch["chats"][key]
        existing = collection.setdefault(key, dict(site=batch["site"], title=picked["title"], lines=[]))
        need(existing["site"] == batch["site"])
        seen = {m["key"] for m in existing["lines"]}
        for item in picked["lines"]:
            if item["key"] in seen:
                duplicate += 1
                continue
            existing["lines"].append(item)
            added += 1
        existing["lines"].sort(key=lambda m: m["at"])
    need(len(collection) <= 200 and sum(len(c["lines"]) for c in collection.values()) <= 10000, FULL)
    return dict(added=added, duplicate=duplicate)


def excerpt(state, site, data):
    title = clean(data.get("title"))
    body = data.get("text")
    need(isinstance(body, str) and body.strip() and len(body) <= 4000 and not re.search(r"[\x00\ud800-\udfff]", body))
    need(type(data.get("mine")) is bool and data.get("confirmed") is True)
    key = data.get("thread")
    if key:
        chat = state.get("archives", {}).get(key)
        need(chat and chat["site"] == site)
        title = chat["title"]
    else:
        import secrets
        need(title)
        key = "web-" + secrets.token_hex(16)
    item = dict(key="msg-" + digest(key, body, data["mine"], "excerpt"), at=int(time.time()*1000),
                preview=body, mine=data["mine"], excerpt=True)
    return merge(state, dict(site=site, chats={key: dict(title=title, lines=[item])}), [key])


def forget(state, ids):
    for key in ids:
        state.get("archives", {}).pop(key, None)
    for person in state["people"].values():
        person["links"] = [l for l in person["links"] if l.get("archive") not in ids]
        if not any(l["id"] == person.get("preferred") for l in person["links"]):
            person.pop("preferred", None)
    state["people"] = {k: p for k, p in state["people"].items() if p["links"]}


def rows(state, enabled):
    return [dict(item, source=chat["site"], title=chat["title"], conversation=key, direct=True,
                 archivedWeb=True, individual=True, sourceAt=item["at"], exchangeId=item["key"])
            for key, chat in state.get("archives", {}).items() if chat["site"] in enabled
            for item in chat["lines"]]
