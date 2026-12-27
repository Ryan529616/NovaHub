"""Single-owner chat store: rooms, messages and what happened to each delivery."""
import asyncio
import json
import re
import sqlite3
import attachments
from uploads import Uploads
from dot_direct import DotDirect
from native_history import Mirror
from native_companion import Companion, AGENTS as NATIVE_AGENTS
from channels import Channels
from faces import Faces
from own_tools import OwnTools
from settings import DATA, PORT, ROOT, Settings
import time
from uuid import uuid4

AGENTS = {"dot": ("Dot", "ChatGPT"), "duet": ("Duet", "Claude"), "muse": ("Muse", "Meta")}
NAMES = {a: v[0] for a, v in AGENTS.items()}
MENTION = re.compile(r"(?<![a-z0-9_.+@＠-])[@＠]([a-z][a-z0-9_-]*)", re.I)


def check(condition, message):
    if not condition:
        raise ValueError(message)


def mention_targets(body, members, rights=None, labels=None):
    """Resolve once, against this room. A wildcard never grants a denied agent."""
    rights = rights or {}
    tags = list(dict.fromkeys(s.lower() for s in MENTION.findall(body)))
    explicit = [a for a in tags if a != "all" and (labels is None or a in labels)]
    check(all(a in members for a in explicit), "提及的 Agent 未加入本房")
    check(not any(rights.get(a) == "deny" for a in explicit), "房主尚未開放你向這位 Agent 提問")
    if "all" not in tags:
        return explicit
    allowed = [a for a in dict.fromkeys(members) if rights.get(a) != "deny"]
    check(allowed, "本房沒有可提問的 Agent")
    return allowed


def uid():
    return uuid4().hex


def now():
    return int(time.time()*1000)


class Hub:
    def __init__(self, folder):
        self.folder = folder
        self.settings = Settings(folder)
        self.faces = Faces(folder)
        self.own = OwnTools(self.settings)
        self.lock = asyncio.Lock()
        self.db = db = sqlite3.connect(folder/"hub.sqlite3")
        db.row_factory = sqlite3.Row
        attachments.init(db)
        db.executescript("""
        PRAGMA journal_mode=WAL;
        PRAGMA foreign_keys=ON;
        CREATE TABLE IF NOT EXISTS hub_prefs(room TEXT PRIMARY KEY REFERENCES rooms(id) ON DELETE CASCADE,mute INTEGER DEFAULT 0);
        CREATE TABLE IF NOT EXISTS rooms(
          id TEXT PRIMARY KEY, name TEXT NOT NULL, kind TEXT NOT NULL,
          members TEXT NOT NULL, archived INTEGER DEFAULT 0, seen INTEGER DEFAULT 0);
        CREATE TABLE IF NOT EXISTS room_trash(
          room TEXT PRIMARY KEY REFERENCES rooms(id), deleted_at INTEGER NOT NULL,
          was_archived INTEGER NOT NULL CHECK(was_archived IN (0,1)));
        CREATE TABLE IF NOT EXISTS changes_applied(name TEXT PRIMARY KEY);
        CREATE TABLE IF NOT EXISTS messages(
          seq INTEGER PRIMARY KEY, id TEXT UNIQUE, room TEXT REFERENCES rooms,
          author TEXT, body TEXT, mode TEXT, parent TEXT, ts INTEGER,
          shown INTEGER DEFAULT 1, source TEXT UNIQUE);
        CREATE INDEX IF NOT EXISTS room_messages ON messages(room,seq);
        CREATE TABLE IF NOT EXISTS deliveries(
          mid TEXT REFERENCES messages(id), agent TEXT, payload TEXT, remote TEXT,
          state TEXT, PRIMARY KEY(mid,agent), UNIQUE(agent,remote));
        """)
        with db:
            for a in AGENTS:
                db.execute("INSERT OR IGNORE INTO rooms(id,name,kind,members) VALUES(?,?,?,?)",
                           (a, NAMES[a], "dm", json.dumps([a])))
            for rid, name, kind in [("lounge", "自由討論", "group"), ("sandbox", "本機試聊", "demo")]:
                if rid=="lounge" and db.execute("SELECT 1 FROM changes_applied WHERE name='removed-default-lounge'").fetchone():
                    continue
                db.execute("INSERT OR IGNORE INTO rooms(id,name,kind,members) VALUES(?,?,?,?)",
                           (rid, name, kind, json.dumps(list(AGENTS))))

        self.channels = Channels(self)
        self.direct = DotDirect(self)
        self.companions = {a:Companion(self,a) for a in NATIVE_AGENTS}
        self.mirror = Mirror(self)
        self.uploads = Uploads(self)

    def room(self, rid):
        r = self.db.execute("SELECT * FROM rooms WHERE id=?", (rid,)).fetchone()
        check(r is not None, "找不到聊天室")
        return dict(r) | {"members": json.loads(r["members"])}

    def edit(self, data):
        rid = data.get("room")
        old = self.room(rid) if rid else None
        check(not old or old["kind"] == "group", "私訊與試聊無法修改")
        check(not old or not self.db.execute("SELECT 1 FROM room_trash WHERE room=?",(rid,)).fetchone(),
              "聊天室已移到垃圾桶，請先還原。")
        name, members = data.get("name"), data.get("members")
        check(isinstance(name, str) and 0 < len(name.strip()) <= 36, "名稱長度須為 1 到 36 字")
        check(isinstance(members, list) and all(isinstance(a,str) and a in AGENTS for a in members)
              and len(set(members)) == len(members), "成員清單有誤")
        rid = rid or uid()
        with self.db:
            self.db.execute("""INSERT INTO rooms(id,name,kind,members,archived) VALUES(?,?,'group',?,?)
                 ON CONFLICT(id) DO UPDATE SET name=excluded.name,members=excluded.members,
                 archived=excluded.archived""",
                 (rid, name.strip(), json.dumps(members), int(bool(data.get("archived")))))
        return {"id":rid}

    def message(self, mid):
        return self.db.execute("SELECT * FROM messages WHERE id=?", (mid,)).fetchone()

    def insert(self, mid, room, author, body, mode, parent=None, shown=True, source=None):
        self.db.execute("""INSERT INTO messages(id,room,author,body,mode,parent,ts,shown,source)
                         VALUES(?,?,?,?,?,?,?,?,?)""",
                        (mid,room,author,body,mode,parent,now(),int(shown),source))

    def post(self, data):
        r = self.room(data.get("room"))
        check(r["kind"] != "channel", "共享頻道只接受貼文")
        check(not r["archived"], "請先還原聊天室")
        mid, body = data.get("id"), data.get("body")
        files=data.get("files",[])
        if files and isinstance(body,str) and not body.strip(): body="〔附件〕"
        check(isinstance(mid,str) and re.fullmatch("[0-9a-f]{32}",mid), "缺少訊息識別碼")
        check(isinstance(body,str) and 0 < len(body.strip()) <= 8000, "訊息長度須為 1 到 8,000 字")
        body = body.strip()
        parent = data.get("parent")
        mode = "dm" if r["kind"]=="dm" else data.get("mode","group")
        check(mode in (["dm"] if r["kind"]=="dm" else ["group","blind"]), "未知發言模式")
        prev = self.message(mid)
        if prev:
            check(attachments.match(self.db,r["id"],mid,files),"附件與先前訊息不符")
            check((prev["room"],prev["author"],prev["body"],prev["mode"],prev["parent"]) ==
                  (r["id"],"me",body,mode,parent), "這個識別碼已使用")
            return self.result(mid)
        members = r["members"]
        targets = members if mode=="dm" else mention_targets(body,members)
        check(mode!="blind" or len(targets)>=2, "獨立回答請至少 @ 兩位成員")
        quote = ""
        if parent is not None:
            p = self.message(parent)
            check(p and p["room"] == r["id"] and (p["shown"] or p["author"]=="me"), "無法跨房間或引用未揭曉的回答")
            check(mode!="blind" or p["author"]=="me", "獨立回答只可引用自己的問題")
            quote = f"引用 {NAMES.get(p['author'],self.settings.name)} 的訊息（只供參考）\n{p['body'][:3200]}\n\n"
        # No background transcript is forwarded. Only an explicit quote can cross a private boundary.
        payload = quote + body
        if mode=="blind":
            question = MENTION.sub("",body).strip()
            check(question or files, "請輸入要獨立回答的問題")
            payload = "請獨立作答，不要查詢其他人的意見。\n" + quote + question
        demo = r["kind"]=="demo"
        direct = not demo and self.direct.routes(targets,mode,files,parent,body)
        native = self.native_targets(targets,mode,files,parent,body) if not demo else set()
        if not demo:self.connected(targets,native|({"dot"} if direct else set()),mode)
        with self.db:
            self.insert(mid,r["id"],"me",body,mode,parent,mode!="blind")
            attachments.save(self.db,r["id"],mid,files)
            for a in targets:
                self.db.execute("INSERT INTO deliveries VALUES(?,?,?,NULL,?)",
                                (mid,a,payload,"demo" if demo else "dot_queue" if a=="dot" else "native_queue"))
                if demo:
                    self.insert(uid(),r["id"],a,f"本機回送 · {NAMES[a]}\n{payload}",mode,mid,mode!="blind")
        return self.result(mid)

    def result(self, mid):
        # Tells the page to look after a private connection. Without it Duet would look like a normal send.
        row = self.db.execute("SELECT state FROM deliveries WHERE mid=? AND agent='duet'",(mid,)).fetchone()
        return {"id":mid,"duetNative":True} if row and row[0].startswith("native_") else {"id":mid}

    def connected(self, targets, ready, mode="group"):
        missing = [NAMES[a] for a in targets if a in NAMES and a not in ready]
        check(not missing or mode!="blind", "獨立回答只能問 Codex、Claude Code 和 Neon")
        check(not missing, "、".join(missing)+" 還沒連接，請先到「Agent」頁登入並連接。")

    def native_targets(self,targets,mode,files,parent,body):
        return {a for a,c in self.companions.items() if c.routes(targets,mode,files,parent,body)}

    def reveal(self, data):
        mid = data.get("id")
        msg = self.message(mid)
        check(msg and msg["mode"]=="blind" and msg["author"]=="me", "找不到這輪問題")
        with self.db:
            self.db.execute("UPDATE messages SET shown=1 WHERE id=? OR (parent=? AND author!='me')", (mid,mid))
        return {"id":mid}

    async def sync(self):
        async with self.lock:
            self.channels.rounds.advance()

    def state(self, rid, before=0):
        # Stale bookmarks and other open clients still need the current navigation
        # list after a room disappears, but must not receive its transcript.
        if rid in AGENTS:
            # Older messages read from the provider's own page arrive later than newer ones.
            rows=self.db.execute("""SELECT * FROM messages WHERE room=?
                AND (?=0 OR (ts,seq)<(SELECT ts,seq FROM messages WHERE room=? AND seq=?))
                AND NOT EXISTS(SELECT 1 FROM room_trash WHERE room=?)
                ORDER BY ts DESC,seq DESC LIMIT 101""",(rid,before,rid,before,rid)).fetchall()
        else:
            rows = self.db.execute("""SELECT * FROM messages WHERE room=? AND (?=0 OR seq<?)
                                 AND NOT EXISTS(SELECT 1 FROM room_trash t WHERE t.room=messages.room)
                                 ORDER BY seq DESC LIMIT 101""",(rid,before,before)).fetchall()
        items = []
        for m in reversed(rows[:100]):
            item = dict(m)
            source=item.pop("source") or ""
            if source.startswith(("native-old:","native-new:")):item["nativeOrigin"]=True
            if item.get("nativeOrigin") and ":estimated:" in source:item["estimatedTime"]=True
            item["status"] = dict(self.db.execute("SELECT agent,state FROM deliveries WHERE mid=?",
                                                 (m["id"],)).fetchall())
            if m["mode"]=="channel":
                info=self.channels.rounds.info(m["id"])
                if info:item["discussion"]=info
            if m["parent"]:
                p = self.message(m["parent"])
                if p["author"]=="me" or p["shown"]:
                    item["quote"] = {"author":p["author"], "body":p["body"][:180]}
            if m["author"]!="me" and not m["shown"]:
                item["body"] = None
            if m["author"]=="me":
                item["files"]=attachments.listing(self.db,rid,m["id"])
            items.append(item)
        rooms = []
        for row in self.db.execute("""SELECT r.*, (SELECT COUNT(*) FROM messages m WHERE m.room=r.id
                  AND m.author!='me' AND m.seq>r.seen AND coalesce(m.source,'') NOT GLOB 'native-old:*'
                  AND coalesce(m.source,'') NOT GLOB 'channel-round:*') AS unread,
                  (SELECT MAX(ts) FROM messages m WHERE m.room=r.id) AS latest, (SELECT coalesce(max(seq),0) FROM messages m WHERE m.room=r.id) AS lastSeq
                  , c.description, c.participation,c.round_limit AS roundLimit FROM rooms r LEFT JOIN shared_channels c ON r.id=c.room
                  WHERE NOT EXISTS(SELECT 1 FROM room_trash t WHERE t.room=r.id) ORDER BY r.rowid"""):
            item = dict(row) | {"members":json.loads(row["members"])}
            if row["kind"]=="dm":
                # The owner sidebar shows one line. Concealed answers stay concealed.
                last = self.db.execute("""SELECT id,author,substr(body,1,240) AS body,
                    CASE WHEN source GLOB 'native-*:*:estimated:*' THEN NULL ELSE ts END AS ts FROM messages
                    WHERE room=? AND (author='me' OR shown)
                    ORDER BY messages.ts DESC,seq DESC LIMIT 1""",(row["id"],)).fetchone()
                item["last"] = dict(last) if last else None
            rooms.append(item)
        agents = {a:{"name":v[0],"vendor":v[1]} for a,v in AGENTS.items()}
        agents["dot"]["direct"]=self.direct.status()
        for a,driver in self.companions.items():agents[a]["native"]=driver.status()
        for a,status in self.mirror.status.items():agents[a]["history"]=status
        return {"rooms":rooms,"messages":items,"more":len(rows)>100,"agents":agents,"settings":self.settings.view(),"pictures":self.faces.view()}

    def search(self, q):
        check(0 < len(q.strip())<=200,"搜尋內容太長或空白")
        return [dict(row) for row in self.db.execute("""SELECT m.id,m.room,m.seq,m.body,m.ts,m.author,r.name
              FROM messages m JOIN rooms r ON m.room=r.id WHERE (m.shown OR m.author='me')
              AND NOT EXISTS(SELECT 1 FROM room_trash t WHERE t.room=r.id)
              AND r.kind!='demo' AND instr(lower(m.body),lower(?))>0 ORDER BY m.seq DESC LIMIT 80""",(q.strip(),))]

    def close(self):
        self.uploads.db.close()
        self.db.close()

