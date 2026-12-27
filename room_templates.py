"""How the agents of a room answer, and templates for new rooms. A template never holds people or messages."""
import json
import re

from hub import check, uid

LIMIT = 40
MODELS = ("model", "effort", "claudeModel", "claudeEffort", "neonEffort")


def initialize(db):
    db.executescript("""
        CREATE TABLE IF NOT EXISTS room_roles(room TEXT PRIMARY KEY REFERENCES rooms(id), role TEXT NOT NULL);
        CREATE TABLE IF NOT EXISTS room_templates(id TEXT PRIMARY KEY, data TEXT NOT NULL);
        """)


def clean_role(value):
    check(isinstance(value, str) and len(value) <= 600 and not re.search(
        r"[\x00-\x08\x0b-\x1f\x7f\u202a-\u202e\u2066-\u2069\ud800-\udfff]", value.replace("\r\n", "\n")), "回答方式最多 600 字")
    return value.replace("\r\n", "\n").strip()


def role_of(db, rid):
    row = db.execute("SELECT role FROM room_roles WHERE room=?", (rid,)).fetchone()
    return row[0] if row else ""


def keep_role(db, rid, role):
    if role:
        db.execute("INSERT OR REPLACE INTO room_roles VALUES(?,?)", (rid, role))
    else:
        db.execute("DELETE FROM room_roles WHERE room=?", (rid,))


def clean(rooms, raw):
    from rooms import label, validate
    check(isinstance(raw, dict) and {"name", "policy"} <= set(raw) <= {"name", "policy", "blocked", "role", *MODELS}, "範本的內容不對")
    blocked = validate(raw.get("blocked") or {}, rooms.own.keys())
    # A ban wins over a permission for the same tool. With both the room could not be made.
    policy = {a: [k for k in keys if k not in blocked.get(a, ())] for a, keys in rooms.valid(raw["policy"]).items()}
    check(all(isinstance(raw.get(k, ""), str) and len(raw.get(k, "")) <= 80 for k in MODELS), "範本的內容不對")
    return dict(name=label(raw["name"]), policy=policy, role=clean_role(raw.get("role") or ""),
                blocked={a: keys for a, keys in blocked.items() if a in policy and keys},
                **{k: raw[k] for k in MODELS if raw.get(k)})


def listing(rooms):
    """Tools that were removed or switched to asking since then drop out here, like they do in a room."""
    return [dict(clean(rooms, json.loads(row["data"])), id=row["id"])
            for row in rooms.db.execute("SELECT id,data FROM room_templates ORDER BY rowid")]


def change(rooms, d):
    db = rooms.db
    if d["action"] == "removeTemplate":
        check(set(d) == {"action", "id"} and isinstance(d["id"], str), "範本已經不在了")
        with db:
            check(db.execute("DELETE FROM room_templates WHERE id=?", (d["id"],)).rowcount, "範本已經不在了")
    else:
        check(set(d) in ({"action", "template"}, {"action", "template", "id"}), "範本的內容不對")
        data, key = json.dumps(clean(rooms, d["template"]), ensure_ascii=False), d.get("id")
        with db:
            if key is None:
                check(db.execute("SELECT count(*) FROM room_templates").fetchone()[0] < LIMIT, f"最多 {LIMIT} 個範本")
                db.execute("INSERT INTO room_templates VALUES(?,?)", (uid(), data))
            else:
                check(isinstance(key, str) and db.execute("UPDATE room_templates SET data=? WHERE id=?", (data, key)).rowcount, "範本已經不在了")
    return {"templates": listing(rooms)}
