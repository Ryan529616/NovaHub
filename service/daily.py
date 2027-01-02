"""Owner-only desk. Item IDs reference local receipts, never drive a platform command."""
import base64
import json
import os
import re
import secrets
from own_tools import seal, unseal

LIMIT = 16 * 1024 * 1024
ACCOUNT_SITES = {
    "discord": "https://discord.com/app", "telegram": "https://web.telegram.org/k/",
    "instagram": "https://www.instagram.com/direct/inbox/",
    "messenger": "https://www.messenger.com/", "threads": "https://www.threads.com/",
}


def need(test, message="工作區資料有誤 / Invalid workspace data"):
    if not test:
        raise ValueError(message)


def validate(data):
    # All records come from explicit local actions. Reject unknown fields, code and nested objects.
    need(type(data) is dict and set(data) == {"cards", "spaces", "favorites", "prefs", "recipes", "profiles"})
    specs = {
        "spaces": (80, dict(id=48, name=72, note=1000)),
        "favorites": (36, dict(id=600, key=300)),
        "profiles": (150, dict(id=600, tone=500, fields=18, sample=1600)),
        "recipes": (50, dict(id=48, name=60, instruction=1200, provider=180, output=24, tools=1, input=100)),
        "cards": (800, dict(id=48, thread=600, key=300, source=48, title=120, text=16000,
                           tags=180, space=48, state=16, at=0, due=0, changed=0, filename=120,
                           file=2100000, kind=18, mine=1, seen=0)),
    }
    for group, (limit, fields) in specs.items():
        records = data[group]
        need(type(records) is list and len(records) <= limit, group+" 超過上限 / Too many entries")
        seen = set()
        for row in records:
            need(type(row) is dict and row.get("id") and set(row) <= set(fields))
            for field, value in row.items():
                size = fields[field]
                if size:
                    need(type(value) is str and len(value) <= size and not re.search(r"[\x00\ud800-\udfff]", value))
                else:
                    need(type(value) is int and 0 <= value < 253402300800000)
            need(row["id"] not in seen)
            seen.add(row["id"])
            if group == "cards":
                need(row.get("state") in ("saved", "reply", "waiting", "plan", "done"))
                need(row.get("kind") in ("message", "note", "link", "photo", "file", "task", "chat"))
                need(row.get("title") and isinstance(row.get("text"), str))
                if row.get("file"):
                    header, sep, body = row["file"].partition(",")
                    need(sep and header in ("data:image/png;base64", "data:image/jpeg;base64",
                         "data:image/webp;base64", "data:application/octet-stream;base64"))
                    need(0 < len(base64.b64decode(body, validate=True)) <= 1500000)
            if group in ("spaces", "recipes"):
                need(row.get("name", "").strip())
            if group == "recipes":
                need(row.get("instruction") and row.get("output") in ("draft", "summary", "save"))
    spaces = {s["id"] for s in data["spaces"]}
    need(all(not c.get("space") or c["space"] in spaces for c in data["cards"]))
    prefs = data["prefs"]
    need(isinstance(prefs, dict) and set(prefs) <= {"checkpoint", "focus", "until", "hotkey", "font", "scale", "order", "privacy", "compact"})
    for k in ("checkpoint", "until"):
        need(type(prefs.get(k, 0)) is int and 0 <= prefs.get(k, 0) < 253402300800000)
    for k in ("privacy", "compact"):
        need(type(prefs.get(k, False)) is bool)
    need(prefs.get("focus", "") in ("", "study", "work", "game", "quiet"))
    need(prefs.get("hotkey", "K") in ("K", "J", "N", "Space", "off"))
    need(prefs.get("scale", 100) in (90, 100, 110, 120))
    need(prefs.get("font", "") in ("", "system", "jhenghei", "serif"))
    order = prefs.get("order", [])
    need(isinstance(order, list) and len(order) <= 24 and all(isinstance(k, str) and
         re.fullmatch(r"discord|telegram|site-[0-9a-f]{16}", k) for k in order) and len(set(order)) == len(order))


def workspace(root, request):
    path = root / "daily-v1.bin"
    result = {"rev": "", "data": None}
    if path.exists():
        try:
            need(path.stat().st_size <= LIMIT)
            result = unseal(path.read_text("ascii"))
            validate(result["data"])
            need(isinstance(result["rev"], str))
        except Exception:
            raise ValueError("工作區無法解密，已保留原檔 / Cannot read the encrypted workspace") from None
    if request.get("op") == "desk":
        return result
    need(request.get("op") == "saveDesk" and request.get("rev") == result["rev"],
         "工作區已更新，請重新開啟 / Workspace changed. Reopen before saving.")
    validate(request.get("data"))
    rev = secrets.token_hex(16)
    value = seal({"rev": rev, "data": request["data"]})
    need(len(value) <= LIMIT, "工作區已滿，請減少附件 / Workspace full")
    root.mkdir(exist_ok=True, parents=True)
    temp = root / ("pending-" + rev)
    try:
        temp.write_text(value, encoding="ascii")
        os.replace(temp, path)
    finally:
        temp.unlink(missing_ok=True)
    return {"rev": rev}
