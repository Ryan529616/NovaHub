"""Independent, pinned WebView2 drivers for private Duet and Muse owner turns."""
import asyncio
import logging
import re
import sqlite3
import time
import traceback
from uuid import uuid4

from dot_background import WebViewPipe, EXE, IDLE, STARTUP

AGENTS = ("duet","muse")
ACTIVE = ("native_preparing","native_sending","native_waiting","native_read")
# These need the owner. Anything else is retried in the background, like Dot's own worker.
PAUSED = ("login","verification","wrong","unpaired","occupied","missing_anchor")
RETRY, RETRY_MAX = 5, 300  # seconds between attempts, doubled after each failure
RETRY_QUEUED = 10          # a waiting question may shorten the pause
RETRYING = ("fault","unsupported")
REREADS = 2                # read-only checks after a failed turn, never another click
WINDOW = 600               # live wait for one turn
DONE = ("native_replied","native_uncertain","native_failed","native_expired","native_unconfirmed","native_cancelled")
MUSE_CHANNEL_RECHECK = 120
MUSE_ECHO_RECHECK = 35
LOG = logging.getLogger("hub.native")
DUET_HEADER="【Hub 本題分流】"
DUET_TAG=re.compile(r"【Hub 本題分流】每則本題回答都以〔起([0-9a-f]{16})〕開頭、以〔止\1〕結尾。")


def duet_payload(text):
    tag=uuid4().hex[:16]
    packet=(f"{DUET_HEADER}每則本題回答都以〔起{tag}〕開頭、以〔止{tag}〕結尾。"
            "請放在同一個氣泡內，若分多個氣泡，逐個加相同首尾。"
            "這是聊天室的路由標記，其他工作、排程與進度回報不可加。"
            "若決定略過，僅回本題指定的略過代碼。以下是本題內容："+text)
    require(len(packet.encode("utf-16-le"))<=32000)
    return packet


def split_duet(payload, answers, channel=False):
    """No timing, adjacency, topic or paragraph-spacing guess can authorize a bubble.

    One native message may be drawn as several bubbles with the pair of tags spread
    over them. Only the page's own message boundary (joined) can bridge that gap.
    """
    m=DUET_TAG.match(payload)
    if not m:return [],answers
    start,end=f"〔起{m[1]}〕",f"〔止{m[1]}〕"
    skip=re.search(r"否則只回 (HUB_SKIP_[0-9a-f]{24}) 。",payload) if channel else None
    bound,private=[],[]
    rest=list(answers)
    while rest:
        answer=rest.pop(0)
        text=answer["text"].strip()
        if text.startswith(start) and text.endswith(end) and text.count(start)==text.count(end)==1:
            content=text[len(start):-len(end)].strip("\r\n")
            if content.strip() and DUET_HEADER not in content:
                bound.append(dict(answer,text=content))
                continue
        if skip and text==skip[1]:
            bound.append(dict(answer,text=text))
            continue
        if text.startswith(start) and text.count(start)==1 and end not in text:
            span=tagged_span(answer,rest,start,end)
            if span:
                bound.extend(span)
                del rest[:len(span)-1]
                continue
        private.append(answer)
    if skip and any(r["text"]==skip[1] for r in bound) and len(bound)!=1:
        return [],answers
    return bound,private


def tagged_span(first,rest,start,end):
    span=[dict(first,text=first["text"].strip()[len(start):].strip("\r\n"))]
    for answer in rest:
        text=answer["text"].strip()
        if answer.get("joined") is not True or start in text or DUET_HEADER in text:return []
        closed=end in text
        if closed:
            if text.count(end)!=1 or not text.endswith(end):return []
            text=text[:-len(end)].strip("\r\n")
        span.append(dict(answer,text=text))
        if closed:return span if all(a["text"].strip() for a in span) else []
    return []


def valid_hash(s):
    return isinstance(s,str) and re.fullmatch("[0-9a-f]{64}",s) is not None


def require(ok):
    if not ok:
        raise ValueError("原生對話已變動，未繼續操作")


class Companion(WebViewPipe):
    def __init__(self, hub, agent):
        super().__init__()
        require(agent in AGENTS)
        self.agent, self.hub, self.db = agent, hub, hub.db
        self.exe = EXE.with_name(agent.title()+"Background.exe")
        self.db.executescript("""
            CREATE TABLE IF NOT EXISTS native_config(
                agent TEXT PRIMARY KEY, enabled INTEGER NOT NULL, finger TEXT, witness TEXT);
            CREATE TABLE IF NOT EXISTS native_turns(
                mid TEXT REFERENCES messages(id), agent TEXT, finger TEXT, anchor TEXT, echo TEXT,
                PRIMARY KEY(mid,agent), UNIQUE(agent,echo));
        """)
        row=self.db.execute("SELECT * FROM native_config WHERE agent=?",(agent,)).fetchone()
        self.enabled=bool(row and row["enabled"])
        self.finger=row["finger"] if row else None
        self.witness=row["witness"] if row else None
        self.phase="standby" if self.enabled and self.finger else "checking" if self.enabled else "off"
        self.version=self.epoch=0
        self.resumed_mid=None
        self.resumed_at=0
        self.failures=0
        self.failed_at=self.healthy_at=0
        self.step=self.code=""
        self.again={}  # mid -> automatic attempts since the owner sent it
        self.until={}  # mid -> end of its live wait, kept across a reread

    def forget(self):
        """Drop the pinned conversation, for a different account or a fresh sign-in."""
        if self.next():raise ValueError("請等這一輪完成，再重新連接")
        with self.db:self.db.execute("UPDATE native_config SET finger=NULL,witness=NULL WHERE agent=?",(self.agent,))
        self.finger=self.witness=None

    def expired(self,row):
        if row["id"]==self.resumed_mid:
            return time.monotonic()-self.resumed_at>=180
        return time.time()-row["ts"]/1000>=180

    def status(self):
        return dict(enabled=self.enabled,state=self.phase,paired=bool(self.finger))

    def set_phase(self, value):
        if value!=self.phase:
            self.phase=value
            self.version+=1

    def recover(self):
        # A queued question never reached the page. native_cancelled is reserved for the owner's own choice.
        with self.db:
            sent=self.db.execute("""SELECT mid FROM deliveries WHERE agent=? AND remote IS NULL
                AND state IN ('native_sending','native_waiting','native_read')""",(self.agent,)).fetchall()
            self.db.execute("""UPDATE deliveries SET state=CASE WHEN state='native_queue' THEN 'native_expired'
                WHEN state='native_preparing' THEN 'native_failed' ELSE 'native_uncertain' END
                WHERE agent=? AND state IN ('native_queue','native_preparing','native_sending','native_waiting','native_read')""",(self.agent,))
            for r in sent:self.hub.mirror.listen(self.agent,r["mid"])

    def salvage(self):
        """The page was lost, not the pairing. Keep what is safe to continue on a fresh one.

        Before the click nothing was sent, so the question may be offered once more.
        After it only a bounded number of read-only checks may follow.
        """
        with self.db:
            for row in self.db.execute("""SELECT m.*,d.state FROM messages m JOIN deliveries d ON d.mid=m.id
                    WHERE d.agent=? AND d.remote IS NULL AND d.state IN ('native_queue','native_preparing',
                    'native_sending','native_waiting','native_read')""",(self.agent,)).fetchall():
                mid,old=row["id"],row["state"]
                if old=="native_queue":
                    if self.expired(row):self.mark(mid,old,"native_expired")
                    continue
                tries=self.again[mid]=self.again.get(mid,0)+1
                if old=="native_preparing":
                    if tries>1 or self.expired(row):self.mark(mid,old,"native_failed")
                    else:
                        self.db.execute("DELETE FROM native_turns WHERE mid=? AND agent=? AND echo IS NULL",(mid,self.agent))
                        self.mark(mid,old,"native_queue")
                else:self.mark(mid,old,"native_read" if tries<=REREADS else "native_uncertain")

    def lost(self,phase,error=None):
        """One line per lost page: fixed codes only, never text, addresses or message IDs."""
        spot=[f for f in traceback.extract_tb(error.__traceback__) if f.filename==__file__ and f.name!="require"] if error else []
        LOG.warning("%s %s: last=%s code=%s error=%s at=%s failures=%d",self.agent,phase,self.step or "open",
            self.code or "none",type(error).__name__ if error else "none",
            f"{spot[-1].name}:{spot[-1].lineno}" if spot else "none",self.failures)

    async def ask(self,job):
        self.step,self.code=job["op"],"no-reply"
        reply=await self.exchange(job)
        code=reply.get("error") or reply.get("state")
        self.code=code if isinstance(code,str) and re.fullmatch("[a-z_]{1,24}",code) else "ok"
        return reply

    def state(self,mid):
        row=self.db.execute("SELECT state FROM deliveries WHERE mid=? AND agent=? AND remote IS NULL",(mid,self.agent)).fetchone()
        return row[0] if row else None

    def mark(self,mid,old,new):
        done=self.db.execute("""UPDATE deliveries SET state=? WHERE agent=? AND mid=?
            AND state=? AND remote IS NULL""",(new,self.agent,mid,old)).rowcount==1
        if done and new in DONE:
            self.again.pop(mid,None)
            self.until.pop(mid,None)
            # Unknown outcome: a shared question still accepts work that finishes later.
            if new=="native_uncertain":self.hub.mirror.listen(self.agent,mid)
        return done

    def next(self):
        return self.db.execute("""SELECT m.*,d.state,d.payload FROM messages m JOIN deliveries d ON d.mid=m.id
            WHERE d.agent=? AND d.remote IS NULL AND d.state IN ('native_queue','native_read',
            'native_preparing','native_sending','native_waiting') ORDER BY m.seq LIMIT 1""",(self.agent,)).fetchone()

    def owner(self,data):
        with self.db:
            if set(data)=={"enabled"} and type(data["enabled"]) is bool:
                if self.next():raise ValueError("請先處理正在進行的原生直送")
                if data["enabled"] and not self.exe.is_file():raise ValueError("找不到背景程式，請重新安裝 Agent Hub")
                self.db.execute("""INSERT INTO native_config(agent,enabled) VALUES(?,?)
                    ON CONFLICT(agent) DO UPDATE SET enabled=excluded.enabled""",(self.agent,data["enabled"]))
                self.enabled=data["enabled"]
                self.epoch+=1
                self.failures=0
                self.set_phase("checking" if self.enabled else "off")
            elif set(data)=={"cancel"} and isinstance(data["cancel"],str):
                require(self.mark(data["cancel"],"native_queue","native_cancelled"))
            elif set(data)=={"resumeUnsent"} and isinstance(data["resumeUnsent"],str):
                # Explicit owner action only. An expired queue record is safe to
                # resume only before prepare has EVER created a native turn.
                mid=data["resumeUnsent"]
                row=self.hub.message(mid)
                require(row and row["mode"]=="channel" and self.valid(row) and self.finger
                        and self.phase not in (*PAUSED,*RETRYING) and not self.next())
                require(not self.db.execute("""SELECT 1 FROM native_turns WHERE agent=? AND mid=?
                    UNION ALL SELECT 1 FROM messages WHERE author=? AND parent=?
                    UNION ALL SELECT 1 FROM deliveries d JOIN messages m ON m.id=d.mid
                      WHERE d.agent=? AND m.seq>?""",(self.agent,mid,self.agent,mid,self.agent,row["seq"])).fetchone())
                require(self.mark(mid,"native_expired","native_queue"))
                self.resumed_mid,self.resumed_at=mid,time.monotonic()
            elif set(data)=={"readPair"} and isinstance(data["readPair"],str):
                mid=data["readPair"]
                require(self.enabled and not self.next() and
                        (self.phase not in (*PAUSED,*RETRYING) or self.finger and self.witness and self.phase in RETRYING))
                require(not self.db.execute("""SELECT 1 FROM deliveries d JOIN messages m ON m.id=d.mid
                    WHERE d.agent=? AND m.seq>(SELECT seq FROM messages WHERE id=?)
                    AND NOT (d.state IN ('native_cancelled','native_expired') AND d.remote IS NULL AND NOT EXISTS
                        (SELECT 1 FROM native_turns t WHERE t.mid=d.mid AND t.agent=d.agent))""",(self.agent,mid)).fetchone())
                require(self.mark(mid,"native_uncertain","native_read"))
                self.failures=0
                # A manual read still checks the pinned fingerprint, witness
                # and turn. It cannot enter prepare or click.
                if self.phase in RETRYING:self.set_phase("checking")
            else:raise ValueError("無效的原生直送操作")
        self.wake.set()
        return self.status()

    def routes(self,targets,mode,files,parent,body):
        if self.agent not in targets or not self.enabled or mode not in ("dm","group","channel"):return False
        if not self.available():
            raise ValueError(self.agent.title()+" 還沒連上，沒有送出。請到「Agent」頁重新連接。")
        if files or parent is not None or re.search(r"[\x00-\x08\x0b-\x1f\ud800-\udfff]",body):
            raise ValueError(self.agent.title()+" 只能收純文字，請先取消引用或附件")
        return True

    def available(self):
        return bool(self.finger and self.phase not in (*PAUSED,*RETRYING,"checking"))

    def valid(self,row):
        if row["author"]=="system":return self.enabled and self.hub.channels.rounds.is_review(row,self.agent)
        room=self.hub.room(row["room"])
        return (self.enabled and row["author"]=="me" and row["parent"] is None and not room["archived"]
                and self.agent in room["members"] and (room["kind"]=="group" and row["mode"]=="group" or
                room["kind"]=="channel" and row["mode"]=="channel" or
                room["kind"]=="dm" and room["id"]==self.agent and row["mode"]=="dm"))

    def accept(self,probe):
        """A saved profile alone is insufficient. Require the same conversation and a known native anchor."""
        finger=probe.get("finger")
        last=probe.get("last")
        if (probe.get("agent")!=self.agent or not valid_hash(finger) or not valid_hash(last)
                or not isinstance(probe.get("page"),str) or not isinstance(probe.get("recent"),list)
                or last not in probe["recent"] or self.finger and self.finger!=finger):
            return False
        proof=self.witness or probe.get("selection")
        if not valid_hash(proof):return False
        if proof not in probe["recent"]:
            earlier=(self.agent=="duet" and self.finger and self.witness and probe.get("main") is True
                     and probe.get("earlier")==self.witness and probe.get("state")=="ready")
            # The saved row can vanish or scroll away. Any native message the Hub
            # already exchanged here is the same proof on the same pinned route.
            if not earlier and not (self.finger and self.witness and
                    any(x in self.hub.mirror.known(self.agent) for x in probe["recent"] if valid_hash(x))):return False
        if self.witness!=last or not self.finger:
            with self.db:
                self.db.execute("UPDATE native_config SET finger=?,witness=? WHERE agent=? AND enabled=1",
                                (finger,last,self.agent))
            self.finger,self.witness=finger,last
        return True

    async def deliver(self,row,probe):
        mid=row["id"]
        manual=row["state"]=="native_read"
        text=row["payload"] if row["mode"]=="channel" else row["body"]
        routed=self.agent=="duet" and row["mode"] in ("group","channel")
        if routed:
            # An unclicked retry keeps its first tag instead of wrapping the question twice.
            retry=self.again.get(mid) and DUET_TAG.match(row["payload"])
            text=row["payload"] if manual or retry else duet_payload(text)
            require(DUET_TAG.match(text))
        job=dict(page=probe["page"],finger=self.finger,ticket=uuid4().hex,text=text,manual=manual)
        if row["mode"] in ("group","channel"):job["shared"]=True
        if manual:
            t=self.db.execute("SELECT * FROM native_turns WHERE mid=? AND agent=?",(mid,self.agent)).fetchone()
            require(t and t["finger"]==self.finger)
            job.update(anchor=t["anchor"],echo=t["echo"])
        else:
            job["anchor"]=probe["last"]
            with self.db:
                require(self.mark(mid,"native_queue","native_preparing"))
                if routed:
                    self.db.execute("UPDATE deliveries SET payload=? WHERE mid=? AND agent='duet'",(text,mid))
                self.db.execute("INSERT INTO native_turns VALUES(?,?,?,?,NULL)",(mid,self.agent,self.finger,job["anchor"]))
            prepared=await self.ask(dict(job,op="prepare"))
            if self.agent=="muse":
                # Only counts/flags, no user text, page or messaging identifiers.
                LOG.log(logging.INFO if prepared.get("prepared") is True else logging.WARNING,
                    "Muse editor: ready=%s initial=%d stable=%d rich=%s shell=%s",
                    prepared.get("prepared") is True,int(prepared.get("first",-1)),
                    int(prepared.get("settled",-1)),prepared.get("rich") is True,prepared.get("pre") is True)
                prepared={k:v for k,v in prepared.items() if k not in ("first","settled","rich")}
            require(prepared=={"prepared":True} and self.valid(row) and not self.expired(row))
            with self.db:require(self.mark(mid,"native_preparing","native_sending"))
            # A crash after this durable boundary can only lead to readback, never another click.
            require(await self.ask(dict(job,op="click"))=={"clicked":True})
            with self.db:self.hub.mirror.forget(self.agent)
        self.set_phase("waiting")
        started=time.monotonic()
        durable=False
        # A reread continues the wait of the turn it belongs to. Long work ends
        # the turn, not the connection: every exchange has its own short timeout.
        if manual:until=max(self.until.get(mid,0),started+120)
        else:until=self.until[mid]=started+WINDOW
        while True:
            await asyncio.sleep(1)
            closed=not self.valid(row)
            if closed or time.monotonic()>=until:
                LOG.warning("%s turn ended without a confirmed answer: %s",self.agent,"closed" if closed else "timeout")
                with self.db:self.mark(mid,self.state(mid),"native_uncertain")
                return
            # An optimistic Muse echo can remain on an offline page forever.
            # Close that worker once and verify the SAME native ID on a fresh
            # page. The durable native_read state cannot click or send again.
            if (not manual and self.agent=="muse" and job.get("echo")
                    and time.monotonic()-started>=(MUSE_CHANNEL_RECHECK if durable else min(MUSE_CHANNEL_RECHECK,MUSE_ECHO_RECHECK))):
                with self.db:require(self.mark(mid,"native_waiting","native_read"))
                return "recheck"
            result=await self.ask(dict(job,op="read"))
            if self.agent=="muse" and result.get("error")=="echo_missing" and job.get("echo"):
                with self.db:require(self.mark(mid,"native_read" if manual else "native_waiting","native_unconfirmed"))
                return
            require(not result.get("error") and not result.get("state"))
            if result.get("wait"):continue
            if self.agent=="muse" and result.get("persisted") is True and not durable:
                durable=True
                LOG.info("Muse main transcript confirmed the exact question and ID")
            echo=result.get("echo")
            require(valid_hash(echo) and echo!=job["anchor"] and job.get("echo") in (None,echo))
            if not job.get("echo"):
                with self.db:
                    self.db.execute("UPDATE native_turns SET echo=? WHERE mid=? AND agent=?",(echo,mid,self.agent))
                    if not manual:require(self.mark(mid,"native_sending","native_waiting"))
                job["echo"]=echo
            answers=result.get("answers")
            if answers is None:continue
            require(isinstance(answers,list) and 1<=len(answers)<=16 and self.valid(row))
            ids={job["anchor"],echo}
            for answer in answers:
                require(type(answer) is dict and valid_hash(answer.get("id")) and answer["id"] not in ids
                        and isinstance(answer.get("text"),str) and answer["text"].strip()
                        and not re.search(r"[\x00\ud800-\udfff]",answer["text"]))
                ids.add(answer["id"])
            matched,other=split_duet(text,answers,row["mode"]=="channel") if routed else (answers,[])
            # Another task may finish *before* this request. Allow time for
            # the matching answer without ever publishing the other report.
            # A half-written or promised answer may take the rest of the window.
            more=result.get("more") is True
            if routed and not matched and (time.monotonic()-started<110 or more and not self.waiting(mid)):continue
            with self.db:
                require(self.mark(mid,"native_read" if manual else "native_waiting",
                                  "native_replied" if matched else "native_uncertain"))
                if matched and self.hub.channels.native_answers(row,self.agent,echo,matched) and more:
                    self.hub.mirror.listen(self.agent,mid)
                for answer in other:
                    self.keep_private(answer)
                self.db.execute("UPDATE native_config SET witness=? WHERE agent=?",(answers[-1]["id"],self.agent))
            self.witness=answers[-1]["id"]
            return

    def waiting(self,mid):
        return bool(self.db.execute("""SELECT 1 FROM deliveries WHERE agent=? AND remote IS NULL
            AND state='native_queue' AND mid<>?""",(self.agent,mid)).fetchone())

    def keep_private(self,answer):
        # A pinned native Duet message without this turn's markers is never
        # eligible for a room, its MCP history or the next round.
        ref=answer["id"]
        if ref in self.hub.mirror.known("duet"):return
        if not self.hub.mirror.paired("duet"):return
        key=uuid4().hex
        self.hub.insert(key,"duet","duet",answer["text"],"dm",source="duet-web:"+ref)
        self.hub.channels.remember("duet",ref,key)

    async def serve(self,epoch):
        await self.open(self.exe)
        last_work=last_ok=time.monotonic()
        proven=False
        while self.enabled and epoch==self.epoch:
            request={"op":"probe","history":self.hub.mirror.want_probe(self.agent)}
            queued=self.next()
            # A fresh page, or the owner's next question, may look further back once.
            if (self.agent=="duet" and self.finger and self.witness and (not proven or queued
                    and queued["state"]=="native_queue" and not self.expired(queued) and self.valid(queued))):
                request.update(witness=self.witness,seek=self.finger)
            probe=await self.ask(request)
            if epoch!=self.epoch:return
            t=time.monotonic()
            row=self.next()
            state=probe.get("state")
            if state=="ready":
                if not self.accept(probe):
                    if (request.get("witness") and probe.get("finger")==self.finger
                            and probe.get("main") is True and probe.get("agent")==self.agent
                            and self.witness not in probe.get("recent",[])):return "missing_anchor"
                    return "wrong"
                proven=True
                self.healthy_at=self.healthy_at or t
                self.set_phase("ready")
                if not row:self.hub.mirror.observe(self.agent,probe)
                last_ok=t
                if row:
                    late=row["state"]=="native_queue" and self.expired(row)
                    if late or not self.valid(row):
                        with self.db:self.mark(row["id"],row["state"],"native_expired" if late else "native_cancelled")
                        continue
                    if await self.deliver(row,probe)=="recheck":return "standby"
                    last_work=last_ok=time.monotonic()
                    continue
            elif state in ("occupied","fault","wrong","unpaired"):return state
            elif state in ("draft","blocked","busy"):
                self.set_phase(state);last_ok=t
            elif t-last_ok>STARTUP:return state if state in PAUSED else "unsupported"
            if row and t-last_work>180 and state!="ready":return "unsupported"
            if not row and state!="loading" and t-last_work>=IDLE and not self.hub.mirror.listening(self.agent):return "standby"
            await self.wait(1 if row or state!="ready" else 2.5)

    async def backoff(self,epoch):
        """Never blocks the owner: a queued question or a settings change ends the pause early."""
        delay=min(RETRY_MAX,RETRY*2**min(self.failures-1,10))
        while self.enabled and epoch==self.epoch and self.failures:
            left=self.failed_at+(min(delay,RETRY_QUEUED) if self.next() else delay)-time.monotonic()
            if left<=0:return
            await self.wait(min(1,left))

    async def run(self):
        while True:
            if not self.enabled or self.phase in PAUSED:
                await self.wake.wait();self.wake.clear()
                continue
            if self.failures:await self.backoff(self.epoch)
            if not self.enabled:continue
            if self.phase=="standby" and not self.next() and not self.hub.mirror.listening(self.agent):
                await self.wait(1)
                continue
            epoch=self.epoch
            phase,error,stopping="fault",None,False
            self.step=self.code=""
            self.healthy_at=0
            try:
                if self.phase!="checking":self.set_phase("starting")
                phase=await self.serve(epoch) or "off"
            except (OSError,ValueError,TimeoutError,KeyError,TypeError,sqlite3.Error) as e:
                error=e
            except asyncio.CancelledError:
                stopping=True
                raise
            finally:
                await self.close()
                if epoch==self.epoch:self.settle(phase,error,stopping)

    def settle(self,phase,error=None,stopping=False):
        now=time.monotonic()
        if stopping or phase in PAUSED:self.recover()
        elif phase in RETRYING:self.salvage()
        if phase in RETRYING and not stopping:
            if self.healthy_at and now-self.healthy_at>=60:self.failures=0
            self.failures+=1
            self.failed_at=now
        else:self.failures=0
        if phase not in ("standby","off") and not stopping:self.lost(phase,error)
        # A short interruption stays usable: new questions wait in the queue.
        # A lasting one is shown, while the retries go on in the background.
        self.set_phase("starting" if 0<self.failures<=3 and self.finger else phase)
