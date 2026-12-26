"""Owner-created channels. Only fresh, authenticated owner posts may open a round."""
import hashlib
import json
import re
import unicodedata
from urllib.parse import urlsplit
from uuid import uuid4
from channel_rounds import DiscussionRounds, round_limit

READERS = ("dot", "duet", "muse")
MODES = ("passive", "mention", "all", "free")
TAG = re.compile(r"(?<![a-z0-9_.+@＠-])[@＠]([a-z][a-z0-9_-]*)", re.I)
PREFIX = "【Agent Hub 共享頻道｜"
PASS = re.compile(r"^HUB_SKIP_[a-f0-9]{24}$")


def recipients(mode, members, text):
    if mode=="passive":return [],False
    if mode=="all":return members,False
    tags={tag.lower() for tag in TAG.findall(text)}
    if tags:
        if tags.difference(members,{"all"}):
            raise ValueError("提及的 Agent 不在此頻道。請檢查 @ 名稱，或改用 @all。")
        return [a for a in members if a in tags or "all" in tags],False
    return (members,True) if mode=="free" else ([],False)


def participation(data, default="passive"):
    mode=data.get("participation",default)
    if mode not in MODES:raise ValueError("請選擇頻道參與模式")
    return mode


def field(value, size, required=False):
    if not isinstance(value, str) or len(value) > size or "\0" in value or (required and not value.strip()):
        raise ValueError(f"欄位格式錯誤或長度超過 {size} 字")
    return value.strip()


def norm(s):
    return unicodedata.normalize("NFKC", s).casefold().strip()


def digest(s):
    return hashlib.sha256(s.encode()).hexdigest()


class Channels:
    def __init__(self, hub):
        self.hub, self.db = hub, hub.db
        self.db.executescript("""
        CREATE TABLE IF NOT EXISTS shared_channels(
            room TEXT PRIMARY KEY REFERENCES rooms(id), label TEXT UNIQUE NOT NULL,
            description TEXT NOT NULL, participation TEXT NOT NULL DEFAULT 'passive');
        CREATE TABLE IF NOT EXISTS channel_posts(
            mid TEXT PRIMARY KEY REFERENCES messages(id), room TEXT NOT NULL REFERENCES shared_channels(room),
            actor TEXT NOT NULL, dedup TEXT NOT NULL, fingerprint TEXT NOT NULL,
            title TEXT NOT NULL, url TEXT NOT NULL, note TEXT NOT NULL,
            UNIQUE(room,actor,dedup));
        """)
        if "participation" not in {r[1] for r in self.db.execute("PRAGMA table_info(shared_channels)")}:
            self.db.execute("ALTER TABLE shared_channels ADD COLUMN participation TEXT NOT NULL DEFAULT 'passive'")
        self.rounds=DiscussionRounds(self)

    def _create(self, rid, name, description, mode="passive", cap=1):
        with self.db:
            self.db.execute("INSERT INTO rooms(id,name,kind,members) VALUES(?,?,'channel',?)",
                            (rid, name, json.dumps(READERS)))
            self.db.execute("INSERT INTO shared_channels(room,label,description,participation,round_limit) VALUES(?,?,?,?,?)",
                            (rid, norm(name), description,mode,cap))
        return {"id": rid}

    def available(self,reader=None):
        return self.db.execute("""SELECT c.room AS id, r.name, c.label, c.description,r.members,c.participation,c.round_limit AS roundLimit
            FROM shared_channels c JOIN rooms r ON c.room=r.id
            WHERE r.kind='channel' AND NOT r.archived AND (? IS NULL OR EXISTS (SELECT 1 FROM json_each(r.members) WHERE value=?)) ORDER BY r.rowid""",(reader,reader)).fetchall()

    def resolve(self, channel, reader=None):
        key = norm(field(channel, 80, True)).removeprefix("#").strip()
        for row in self.available(reader):
            if key in (row["id"], row["label"]):
                return row
        raise ValueError("找不到共享頻道，請確認名稱")

    def owner(self, data):
        if data.get("action") in ("update","remove"):
            rid=data.get("room")
            if type(rid)!=str:raise ValueError("請選擇頻道")
            row=self.db.execute("""SELECT r.*,c.participation,c.round_limit,coalesce(max(m.seq),0) AS head FROM rooms r
                 JOIN shared_channels c ON r.id=c.room LEFT JOIN messages m ON r.id=m.room
                 WHERE r.id=? AND r.kind='channel' GROUP BY r.id""",(rid,)).fetchone()
            if not row or data.get("lastSeq")!=row["head"]:raise ValueError("頻道已更新，請再次確認")
            if data.get("previousMode",row["participation"])!=row["participation"]:
                raise ValueError("參與模式已變更，請重新開啟頻道設定")
            if data.get("previousLimit",row["round_limit"])!=row["round_limit"]:
                raise ValueError("交叉討論設定已更改，請重新開啟頻道設定")
            if data["action"]=="remove" or data.get("archived") or data.get("members")!=json.loads(row["members"]):
                if self.db.execute("""SELECT 1 FROM deliveries d JOIN messages m ON m.id=d.mid
                        WHERE m.room=? AND d.state IN ('dot_queue','dot_preparing','dot_sending',
                        'dot_waiting','dot_read','native_queue','native_preparing','native_sending',
                        'native_waiting','native_read') LIMIT 1""",(rid,)).fetchone():
                    raise ValueError("請等這輪直送完成後再移除成員或封存頻道")
            if data["action"]=="remove":
                if not row["archived"] or data.get("confirm")!=row["name"]:
                    raise ValueError("請先封存頻道並確認名稱")
                with self.db:
                    mids="SELECT id FROM messages WHERE room=?"
                    for table in ("dot_direct_turns","native_turns","deliveries"):
                        self.db.execute(f"DELETE FROM {table} WHERE mid IN ({mids})",(rid,))
                    self.db.execute("DELETE FROM channel_posts WHERE room=?",(rid,))
                    self.db.execute("DELETE FROM messages WHERE room=?",(rid,))
                    self.db.execute("DELETE FROM shared_channels WHERE room=?",(rid,))
                    self.db.execute("DELETE FROM rooms WHERE id=?",(rid,))
                return {}
            name=field(data.get("name"),36,True)
            members=data.get("members")
            if (type(members)!=list or not all(x in READERS for x in members) or
                len(set(members))!=len(members) or type(data.get("archived"))!=bool or
                not name.isprintable() or norm(name).startswith(('#','channel-')) or
                self.db.execute("SELECT 1 FROM shared_channels WHERE room!=? AND label=?",(rid,norm(name))).fetchone()):
                raise ValueError("請核對名稱、成員及封存狀態")
            mode=participation(data,row["participation"])
            cap=round_limit(data,row["round_limit"])
            with self.db:
                self.rounds.configure(rid,cap,data["archived"] or members!=json.loads(row["members"]) or mode!=row["participation"])
                self.db.execute("UPDATE shared_channels SET label=?,description=?,participation=?,round_limit=? WHERE room=?",
                    (norm(name),field(data.get('description',''),120),mode,cap,rid))
                self.db.execute("UPDATE rooms SET name=?,members=?,archived=? WHERE id=?",
                    (name,json.dumps(members),data["archived"],rid))
            return {"id":rid}
        if data.get("action") == "create" and set(data) <= {"action", "name", "description","participation","roundLimit"}:
            name = field(data.get("name"), 36, True)
            key = norm(name)
            if (key.startswith(("#", "channel-")) or not name.isprintable()
                    or self.db.execute("SELECT 1 FROM shared_channels WHERE label=?",(key,)).fetchone()):
                raise ValueError("頻道名稱重複或含保留字元")
            return self._create("channel-" + uuid4().hex, name, field(data.get("description", ""), 120),participation(data),round_limit(data))
        if data.get("action") == "post" and set(data)-{"participation","members","roundLimit"} == {"action", "room", "text", "id"}:
            return self.post("me", data["room"], data["text"], idempotency_key=field(data["id"], 128, True),expected=data)
        raise ValueError("不支援的頻道操作")

    def post(self, actor, channel, text, title="", url="", idempotency_key="",*,expected=None):
        cfg = self.resolve(channel)
        rid, mode, members = cfg["id"],cfg["participation"],json.loads(cfg["members"])
        notified=[]
        text, title, url = field(text, 8000, True), field(title, 180), field(url, 2048)
        if url:
            link = urlsplit(url)
            if (link.scheme not in ("http", "https") or not link.hostname or link.username is not None
                    or re.search(r'[\s\\<>"]', url)):
                raise ValueError("請提供不含帳密的 HTTP 或 HTTPS 來源連結")
        fingerprint = digest(json.dumps([title, url, text]))
        key = field(idempotency_key, 128)
        dedup = "id:" + digest(key) if key else "body:" + fingerprint
        with self.db:
            prev = self.db.execute("""SELECT mid,fingerprint FROM channel_posts
                WHERE room=? AND actor=? AND dedup=?""", (rid, actor, dedup)).fetchone()
            if prev:
                if prev["fingerprint"] != fingerprint:
                    raise ValueError("重送識別碼已用於不同內容，未重複發布")
                mid = prev["mid"]
            else:
                if expected is not None and (expected.get("participation","passive")!=mode or expected.get("members",members)!=members
                        or round_limit(expected)!=cfg["roundLimit"]):
                    raise ValueError("頻道參與模式、輪數或成員已更改，請重新整理後再傳送")
                mid = uuid4().hex
                body = "\n\n".join(s for s in (title, text, url) if s)
                self.hub.insert(mid, rid, actor, body, "channel")
                self.db.execute("INSERT INTO channel_posts VALUES(?,?,?,?,?,?,?,?)",
                                (mid, rid, actor, dedup, fingerprint, title, url, text))
                if actor=="me":
                    targets,optional=recipients(mode,members,text)
                    cross=cfg["roundLimit"]>1 and len(targets)>1
                    if cross:self.rounds.begin(mid,cfg["roundLimit"])
                    for a in targets:
                        if self.enqueue(cfg,mid,a,body,optional,independent=cross):notified.append(a)
        return {"channel": rid, "post_id": mid, "duplicate": bool(prev), "notified": notified}

    def enqueue(self,cfg,mid,a,body,optional,*,independent=False,review=None):
        # First round carries only the owner's question. Reviews receive a
        # bounded snapshot of peers' replies from the immediately prior round.
        choice=("有值得補充的觀點才回答，否則只回 HUB_SKIP_"+uuid4().hex[:24]+" 。" if optional else "請直接回答。")
        prefix=(PREFIX+cfg["name"]+"】"+choice+"只在本輪回覆，勿聯絡其他 Agent 或轉發。")
        if review:
            payload=prefix+review
        elif independent:
            payload=prefix+"第一輪請先獨立作答，不查閱本題的其他回答。原文："+body
        else:
            payload=prefix+"原文："+body
        if len(payload.encode("utf-16-le"))>32000 or re.search(r"[\x00-\x08\x0b-\x1f]",payload):
            raise ValueError("頻道提問過長或含有無法傳送的控制字元")
        try:
            driver=self.hub.direct if a=="dot" else self.hub.companions[a]
            direct=driver.routes([a],"channel",[],None,payload)
            state=("dot_queue" if a=="dot" else "native_queue") if direct else "channel_unavailable"
        except ValueError:
            # One agent that is not connected must not hold up the others.
            state="channel_unavailable"
        self.db.execute("INSERT INTO deliveries VALUES(?,?,?,NULL,?)",(mid,a,payload,state))
        return state!="channel_unavailable"

    def skip(self,mid,a,answers):
        if len(answers)!=1 or not PASS.fullmatch(answers[0]["text"].strip()):return False
        d=self.db.execute("""SELECT d.payload,m.body FROM deliveries d JOIN messages m ON d.mid=m.id
               WHERE d.mid=? AND d.agent=? AND m.mode='channel' AND m.author IN ('me','system')""",(mid,a)).fetchone()
        if not d or "否則只回 "+answers[0]["text"].strip()+" 。" not in d["payload"][:-len(d["body"])]:return False
        self.db.execute("UPDATE deliveries SET state='channel_pass' WHERE mid=? AND agent=?",(mid,a))
        return True

    def remember(self,a,ref,mid):
        if ref:self.db.execute("INSERT OR IGNORE INTO native_mirror VALUES(?,?,?)",(a,ref,mid))

    def native_answers(self,msg,a,echo,answers):
        mid=msg["id"]
        channel=msg["mode"]=="channel"
        if channel:
            self.remember(a,echo,mid)
            if self.skip(mid,a,answers):
                self.remember(a,answers[0]["id"],"skipped-"+mid)
                return False
        for answer in answers:
            rid=uuid4().hex
            self.hub.insert(rid,msg["room"],a,answer["text"],msg["mode"],mid,source=a+"-web:"+answer["id"])
            if channel:self.remember(a,answer["id"],rid)
        return True
