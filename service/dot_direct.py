"""Owner-only, single-flight bridge to a pinned Dot web conversation."""
import re
from dot_background import Background
import secrets
import time
from uuid import uuid4

HASH = re.compile("[a-f0-9]{64}")
STABLE_SECONDS = 12
READY = ("ready","busy","visible","draft","blocked")


def require(ok):
    if not ok:
        raise ValueError("Dot 直送狀態已改變，請重新檢查")


def digest(x):
    return isinstance(x,str) and bool(HASH.fullmatch(x))


class DotDirect:
    def __init__(self,hub):
        self.hub,self.db=hub,hub.db
        self.db.executescript("""
        CREATE TABLE IF NOT EXISTS dot_direct_config(id INTEGER PRIMARY KEY CHECK(id=1), enabled INTEGER NOT NULL);
        CREATE TABLE IF NOT EXISTS dot_direct_turns(
          mid TEXT PRIMARY KEY REFERENCES messages(id), ticket TEXT UNIQUE, page TEXT,
          anchor TEXT NOT NULL, echo TEXT UNIQUE, deadline INTEGER NOT NULL, manual INTEGER NOT NULL);
        """)
        # The conversation the owner signed in to. Set once, by the first page read after they connect.
        self.pin_file=hub.folder/"dot-conversation.sha256"
        self.pin=self.pin_file.read_text(encoding="ascii").strip() if self.pin_file.is_file() else ""
        self.pairing=False
        self.last_seen=0
        self.last_state="offline"
        self.page=None
        self.version=0
        self.sample={}
        self.background=Background(self)

    @property
    def enabled(self):
        return bool(self.db.execute("SELECT 1 FROM dot_direct_config WHERE enabled=1").fetchone())

    def status(self):
        bg=self.background
        state=self.last_state if time.monotonic()-self.last_seen<15 else "offline"
        if bg.enabled and bg.phase in ("standby","wrong"):state=bg.phase
        return {"enabled":self.enabled,"state":state,"background":bg.enabled,"worker":bg.phase,"paired":bool(self.pin)}

    def available(self):
        return self.status()['state'] in (*READY,"standby")

    def routes(self,targets,mode,files,parent,body):
        if "dot" not in targets or mode not in ("dm","group","channel") or not self.enabled:return False
        if not self.available():
            raise ValueError("Dot 還沒連上，沒有送出。請到「Agent」頁重新連接。")
        if files or parent is not None:
            raise ValueError("傳給 Dot 只能是純文字，請先取消引用或附件。")
        if re.search(r"[\x00-\x08\x0b-\x1f\ud800-\udfff]",body):raise ValueError("無法原樣傳送這段文字")
        return True

    def state(self,mid):
        row=self.db.execute("SELECT state FROM deliveries WHERE mid=? AND agent='dot' AND remote IS NULL",(mid,)).fetchone()
        return row[0] if row else None

    def mark(self,mid,state):
        self.db.execute("UPDATE deliveries SET state=? WHERE agent='dot' AND mid=? AND remote IS NULL",(state,mid))
        # Unknown outcome: a shared question still accepts work that finishes later.
        if state=="dot_uncertain":self.hub.mirror.listen("dot",mid)

    def recover(self):
        with self.db:
            sent=self.db.execute("""SELECT mid FROM deliveries WHERE agent='dot' AND remote IS NULL
                AND state IN ('dot_sending','dot_waiting','dot_read')""").fetchall()
            self.db.execute("""UPDATE deliveries SET state=CASE state WHEN 'dot_queue' THEN 'dot_expired'
                WHEN 'dot_preparing' THEN 'dot_draft' ELSE 'dot_uncertain' END
                WHERE agent='dot' AND state IN ('dot_queue','dot_preparing','dot_sending','dot_waiting','dot_read')""")
            for r in sent:self.hub.mirror.listen("dot",r["mid"])

    def forget(self):
        """Drop the pinned conversation, for a different account or a fresh sign-in."""
        if self.active() or self.background.queued():raise ValueError("請等這一輪 Dot 完成，再重新連接")
        self.pin_file.unlink(missing_ok=True)
        self.pin=""

    def tick(self):
        if self.last_state!="offline" and time.monotonic()-self.last_seen>=15:
            self.last_state="offline"
            self.version+=1
        now=int(time.time())
        with self.db:
            if self.page and time.monotonic()-self.last_seen>35:
                t=self.active()
                if t:self.mark(t["mid"],"dot_draft" if t["state"]=="dot_preparing" else "dot_uncertain")
                self.page=None
            for row in self.db.execute("""SELECT d.mid,d.state FROM deliveries d JOIN messages m ON d.mid=m.id
                    LEFT JOIN dot_direct_turns t ON d.mid=t.mid WHERE d.agent='dot' AND
                    ((d.state='dot_queue' AND m.ts<?) OR (d.state IN
                    ('dot_preparing','dot_sending','dot_waiting','dot_read') AND t.deadline<?))""",((now-180)*1000,now)).fetchall():
                self.mark(row[0],{"dot_queue":"dot_expired","dot_preparing":"dot_draft"}.get(row[1],"dot_uncertain"))

    def active(self):
        return self.db.execute("""SELECT t.*,d.state FROM dot_direct_turns t JOIN deliveries d ON t.mid=d.mid
             WHERE d.agent='dot' AND d.remote IS NULL AND d.state IN ('dot_preparing','dot_sending','dot_waiting','dot_read')""").fetchone()

    def valid(self,mid):
        m=self.hub.message(mid)
        if m and m["author"]=="system":return self.hub.channels.rounds.is_review(m,"dot")
        if not m or m["author"]!="me" or m["mode"] not in ("dm","group","channel") or m["parent"] is not None:return False
        r=self.hub.room(m["room"])
        return not r["archived"] and "dot" in r["members"] and (r["id"]=="dot" or r["kind"]==m["mode"])

    def text(self,mid):
        m=self.hub.message(mid)
        if m["mode"]!="channel":return m["body"]
        return self.db.execute("SELECT payload FROM deliveries WHERE mid=? AND agent='dot'",(mid,)).fetchone()[0]

    def owner(self,data):
        self.tick()
        with self.db:
            if set(data)=={"background"}:
                self.background.select(data["background"])
            elif set(data)=={"enabled"} and type(data["enabled"]) is bool:
                if self.active():raise ValueError("請等這一輪 Dot 完成，再切換直送")
                if data["enabled"] and self.status()["state"] not in (*READY,"standby"):
                    raise ValueError("請確認已連上配對的私人 Dot")
                if not data["enabled"]:
                    self.db.execute("UPDATE deliveries SET state='dot_cancelled' WHERE agent='dot' AND state='dot_queue'")
                self.db.execute("INSERT OR REPLACE INTO dot_direct_config VALUES(1,?)",(data["enabled"],))
            elif set(data)=={"cancel"} and isinstance(data["cancel"],str):
                require(self.state(data["cancel"])=="dot_queue")
                self.mark(data["cancel"],"dot_cancelled")
            elif set(data)=={"readPair"} and isinstance(data["readPair"],str):
                mid=data["readPair"]
                require(self.enabled and self.status()["state"] in (*READY,"standby") and not self.active() and self.valid(mid)
                        and self.state(mid)=="dot_uncertain")
                newer=self.db.execute("""SELECT 1 FROM deliveries d JOIN messages m ON m.id=d.mid WHERE agent='dot'
                  AND d.state GLOB 'dot_*' AND m.seq>(SELECT seq FROM messages WHERE id=?) LIMIT 1""",(mid,)).fetchone()
                if newer:raise ValueError("只能核對最新一輪 Dot 直送")
                require(self.db.execute("""UPDATE dot_direct_turns SET manual=1,ticket=?,page=?,deadline=? WHERE mid=?""",
                        (uuid4().hex,self.page,int(time.time())+120,mid)).rowcount==1)
                self.mark(mid,"dot_read")
            else:raise ValueError("無效的 Dot 直送設定")
        return self.status()

    def step(self,data):
        self.tick()
        page=data.get("page")
        require(isinstance(page,str) and re.fullmatch("[0-9a-f-]{36}",page) and digest(data.get("finger")))
        if self.pairing and not self.pin and data.get("op")=="poll" and data.get("state") in READY:
            self.pin_file.write_text(data["finger"],encoding="ascii")
            self.pin,self.pairing=data["finger"],False
        if not digest(self.pin) or not secrets.compare_digest(self.pin,data["finger"]):
            if self.status()["state"] in ("offline","wrong"):
                if self.last_state!="wrong":self.version+=1
                self.last_state="wrong"
                self.last_seen=time.monotonic()
            return {"state":"wrong"}
        with self.db:
            if data.get("op")=="poll":return self.poll(data,page)
            t=self.active()
            require(self.enabled and t and t["page"]==page and data.get("ticket")==t["ticket"])
            mid=t["mid"]
            require(self.valid(mid))
            if data.get("op")=="arm":
                require(t["state"]=="dot_preparing")
                self.mark(mid,"dot_sending")
                self.hub.mirror.forget("dot")
                self.db.execute("UPDATE dot_direct_turns SET deadline=? WHERE mid=?",(int(time.time())+600,mid))
                return {"ok":True}
            res=data.get("result")
            require(data.get("op")=="result" and type(res) is dict)
            if res.get("error") or res.get("state")=="offline":
                self.mark(mid,"dot_draft" if t["state"]=="dot_preparing" or res.get("error")=="draft" else "dot_uncertain")
                return {"ok":False}
            require(t["state"] in ("dot_sending","dot_waiting","dot_read"))
            if res=={"clicked":True}:
                if t["state"]=="dot_sending":self.sample={"ticket":t["ticket"],"clicked":time.monotonic()}
                return {"ok":True}
            echo=res.get("echo")
            require(digest(echo) and echo!=t["anchor"] and t["echo"] in (None,echo))
            if not t["echo"]:
                require(not self.db.execute("SELECT 1 FROM dot_direct_turns WHERE echo=?",(echo,)).fetchone())
                self.db.execute("UPDATE dot_direct_turns SET echo=? WHERE mid=?",(echo,mid))
                if not t["manual"]:self.mark(mid,"dot_waiting")
            answers=res.get("answers")
            if answers is None:
                if self.sample.get("ticket")==t["ticket"]:
                    self.sample["checks"]=self.sample.get("checks",0)+1
                    progress=res.get("progress")
                    if progress is not None:
                        require(type(progress) is dict and digest(progress.get("id"))
                                and progress["id"] not in (echo,t["anchor"])
                                and isinstance(progress.get("text"),str) and 0<len(progress["text"])<=160
                                and self.hub.message(mid)["mode"] in ("group","channel"))
                        self.sample["progress"]=progress
                        self.sample.pop("stable",None)
                return {"ok":True}
            require(isinstance(answers,list) and 1<=len(answers)<=16 and all(type(a) is dict for a in answers))
            # For a fast answer that never displayed a generation indicator, require a
            # second independent read of the final ID on the same page. A preceding
            # progress bubble must have been observed separately, including its ID.
            if t["manual"]==2:
                earlier=self.sample.get("progress")
                if not (self.sample.get("ticket")==t["ticket"]
                        and (len(answers)==1 or len(answers)==2 and earlier and answers[0]==earlier)
                        and answers[-1].get("id")==self.sample.get("last")):
                    self.mark(mid,"dot_uncertain")
                    return {"ok":False}
            msg=self.hub.message(mid)
            for a in answers:
                require(type(a) is dict and digest(a.get("id")) and a["id"] not in (echo,t["anchor"])
                        and isinstance(a.get("text"),str) and a["text"].strip() and "\x00" not in a["text"]
                        and not re.search(r"[\ud800-\udfff]",a["text"]))
                source="dot-web:"+a["id"]
                require(not self.db.execute("SELECT 1 FROM messages WHERE source=?",(source,)).fetchone())
            require(len({a["id"] for a in answers})==len(answers))
            if self.hub.channels.native_answers(msg,"dot",echo,answers):
                self.mark(mid,"dot_replied")
                if res.get("more") is True:self.hub.mirror.listen("dot",mid)
            return {"ok":True}

    def fast_check(self,t,state,last):
        # Dot sometimes commits a short message between two activity samples.
        # Only follow a click acknowledged in this process, never a historical turn.
        s=self.sample
        if s.get("ticket")!=t["ticket"] or t["manual"]==1:return
        if t["manual"]==2:
            if last!=s["last"] or state!="ready":self.mark(t["mid"],"dot_uncertain")
            return
        now=time.monotonic()
        if state=="busy":s["busy"]=True
        if state in ("draft","visible","blocked"):s["interrupted"]=True
        if t["echo"] and last==t["echo"]:s["saw_echo"]=True
        if t["state"]!="dot_waiting" or not t["echo"] or state!="ready" or last in (t["anchor"],t["echo"]):
            s.pop("stable",None)
            return
        if s.get("last")!=last:
            s.update(last=last,stable=now,checks=0)
            return
        if now-s.setdefault("stable",now)<STABLE_SECONDS or s.get("checks",0)<3:return
        # A long-running question must still be the latest confirmed self row
        # before a new Dot response appears. Pending alone is insufficient then.
        if s.get("interrupted") or not (s.get("saw_echo") or s.get("busy") and now-s["clicked"]<=75):
            self.mark(t["mid"],"dot_uncertain")
            return
        s["ticket"]=uuid4().hex
        self.db.execute("UPDATE dot_direct_turns SET ticket=?,manual=2,deadline=? WHERE mid=?",
                        (s["ticket"],int(time.time())+50,t["mid"]))
        self.mark(t["mid"],"dot_read")

    def poll(self,data,page):
        state=data.get("state")
        require(state in READY and digest(data.get("last")))
        if self.page!=page and self.status()["state"] in READY:return {"state":"wrong"}
        if state!=self.last_state:self.version+=1
        self.page,self.last_seen,self.last_state=page,time.monotonic(),state
        # Connecting is the owner's choice to send here. Switching it off stays off across restarts.
        if not self.db.execute("SELECT 1 FROM dot_direct_config").fetchone():
            self.db.execute("INSERT INTO dot_direct_config VALUES(1,1)")
        if not self.enabled:return {"state":"off"}
        t=self.active()
        if t:
            if t["manual"]==1 and t["page"] is None and self.background.enabled:
                self.db.execute("UPDATE dot_direct_turns SET page=? WHERE mid=?",(page,t["mid"]))
                t=self.active()
            if t["page"]!=page or not self.valid(t["mid"]):
                self.mark(t["mid"],"dot_draft" if t["state"]=="dot_preparing" else "dot_uncertain")
                return {"state":"wait"}
            if t["state"]=="dot_preparing":return {"state":"wait"}
            self.fast_check(t,state,data["last"])
            t=self.active()
            if not t:return {"state":"wait"}
            return dict(op="read",ticket=t["ticket"],anchor=t["anchor"],echo=t["echo"],manual=bool(t["manual"]),
                        shared=self.hub.message(t["mid"])["mode"] in ("group","channel"),
                        text=self.text(t["mid"]))
        if state!="ready":return {"state":"wait"}
        m=self.db.execute("""SELECT m.id,m.body FROM deliveries d JOIN messages m ON m.id=d.mid
            WHERE d.agent='dot' AND d.state='dot_queue' AND d.remote IS NULL ORDER BY m.seq LIMIT 1""").fetchone()
        if not m:return {"state":"idle"}
        mid=m["id"]
        if not self.valid(mid):
            self.mark(mid,"dot_cancelled")
            return {"state":"wait"}
        ticket=uuid4().hex
        self.db.execute("INSERT INTO dot_direct_turns VALUES(?,?,?,?,NULL,?,0)",
                        (mid,ticket,page,data["last"],int(time.time())+18))
        self.mark(mid,"dot_preparing")
        return dict(op="prepare",ticket=ticket,anchor=data["last"],text=self.text(mid))

