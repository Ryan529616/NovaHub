"""Import only verified, already-loaded private conversations. No network client or sends."""
import asyncio
import contextlib
import hashlib
import json
from pathlib import Path
import re
import sqlite3
import time
from uuid import uuid4
from channels import PASS, PREFIX
from cli import NO_WINDOW
from native_companion import DUET_HEADER, split_duet

AGENTS = ("dot", "duet", "muse")
READER = Path(__file__).resolve().parent / "NativeHistory" / "HistoryReader.exe"
INTERVAL = 300
SCREEN_SETTLE = 12
LISTEN = 1800         # seconds a shared question may still collect its agent's later work
LISTEN_ANSWERED = 600 # shorter once some of that work has arrived
MARKED = re.compile(r"^〔起([0-9a-f]{16})〕|〔止[0-9a-f]{16}〕$")
HASH = re.compile("[a-f0-9]{64}")
PENDING = ("dot_queue","dot_preparing","dot_sending","dot_waiting","dot_read",
           "native_queue","native_preparing","native_sending","native_waiting","native_read")


def millis():
    return int(time.time()*1000)


def signature(value):
    return hashlib.sha256(json.dumps(value,ensure_ascii=False,separators=(",",":")).encode()).hexdigest()


def valid_text(t):
    return isinstance(t,str) and 0<len(t)<=65536 and t.strip() and not re.search(r"[\x00\ud800-\udfff]",t)


def card_boundary(a,row,tail):
    # A separately verified question/answer already binds this view. A Duet
    # card may carry an accessible link label and object placeholders. Use an
    # exact, long, ordered suffix only to locate the known boundary, never to
    # confirm a report, replace a stored body or import the card itself.
    if (a!="duet" or tail["author"]!=a or row["role"]!="agent"
            or not row.get("anchorOnly") or "\ufffc" not in row["body"]):return False
    old="".join(x for x in tail["body"] if x.isalnum())
    raw="".join(x for x in row["body"] if x.isalnum())
    return len(old)>=100 and 0<=len(raw)-len(old)<=8 and raw.endswith(old)


class Mirror:
    def __init__(self, hub):
        self.hub, self.db = hub, hub.db
        self.db.executescript("""
        CREATE TABLE IF NOT EXISTS native_mirror(
          agent TEXT, ref TEXT, mid TEXT, PRIMARY KEY(agent,ref));
        CREATE TABLE IF NOT EXISTS native_watermark(
          agent TEXT PRIMARY KEY, started INTEGER, latest INTEGER);
        CREATE TABLE IF NOT EXISTS native_open(
          agent TEXT PRIMARY KEY, mid TEXT NOT NULL, until REAL NOT NULL);
        CREATE INDEX IF NOT EXISTS room_timeline ON messages(room,ts,seq);
        """)
        self.status = {a:{"count":n,"state":"paused"} for a,n in self.db.execute(
            "SELECT room,count(*) FROM messages WHERE source GLOB 'native-*:*' GROUP BY room") if a in AGENTS}
        self.version = 0
        self.event = asyncio.Event()
        self.pending = set()
        self.due = {}
        self.sample = {}
        self.next_probe = {}

    def paired(self, a):
        if a not in AGENTS:return None
        r=self.db.execute("""SELECT kind,members,archived FROM rooms WHERE id=?
            AND NOT EXISTS(SELECT 1 FROM room_trash WHERE room=?)""",(a,a)).fetchone()
        if not r or r["kind"]!="dm" or r["archived"] or json.loads(r["members"])!=[a]:return None
        if a=="dot":
            d=self.hub.direct
            return d.pin if d.enabled and d.background.enabled and d.pin else None
        c=self.hub.companions[a]
        return c.finger if c.enabled and c.witness else None

    def busy(self,a):
        return bool(self.db.execute("SELECT 1 FROM deliveries WHERE agent=? AND state IN ("+
            ",".join("?"*len(PENDING))+") LIMIT 1",(a,*PENDING)).fetchone())

    def listen(self,a,mid):
        """Keep the latest shared question open for work its agent finishes later.

        This only lets an awake page stay awake and be read. It never sends anything.
        """
        row=self.db.execute("""SELECT m.ts,r.kind FROM messages m JOIN rooms r ON r.id=m.room WHERE m.id=?""",(mid,)).fetchone()
        if a not in AGENTS or not row or row["kind"] not in ("group","channel"):return
        # Duet's own tags identify a late answer. The others need their question's native ID.
        if a!="duet" and not self.db.execute("SELECT 1 FROM "+("dot_direct_turns WHERE mid=?" if a=="dot"
                else "native_turns WHERE mid=? AND agent='muse'")+" AND echo IS NOT NULL",(mid,)).fetchone():return
        until=row["ts"]/1000+LISTEN
        if until>time.time():self.db.execute("INSERT OR REPLACE INTO native_open VALUES(?,?,?)",(a,mid,until))

    def forget(self,a):
        # A newer question to the same agent owns whatever that agent says next.
        self.db.execute("DELETE FROM native_open WHERE agent=?",(a,))

    def listening(self,a):
        r=self.db.execute("SELECT mid FROM native_open WHERE agent=? AND until>?",(a,time.time())).fetchone()
        return r["mid"] if r else None

    def report(self,a,state,**info):
        old=self.status.get(a,{})
        self.status[a]=dict(old,state=state,checked=millis(),**info)
        self.version+=1

    def known(self,a):
        # Keep a tombstone when a source group is purged. Never resurrect its text in a DM.
        found={r[0]:r[1] for r in self.db.execute("SELECT ref,mid FROM native_mirror WHERE agent=?",(a,))}
        if a=="dot":
            echoes=self.db.execute("SELECT echo,mid FROM dot_direct_turns WHERE echo IS NOT NULL")
        else:
            echoes=self.db.execute("SELECT echo,mid FROM native_turns WHERE agent=? AND echo IS NOT NULL",(a,))
        found.update(echoes)
        for s,mid in self.db.execute("SELECT source,id FROM messages WHERE source GLOB ?",(a+"-web:*",)):
            found[s.split(":",1)[1]]=mid
        return found

    def validated(self,a,data,screen):
        rows=data.get("rows")
        if not isinstance(rows,list) or not 1<=len(rows)<=500:raise ValueError()
        if screen:rows=[dict(r) if isinstance(r,dict) else r for r in rows]
        seen=set()
        for r in rows:
            if not isinstance(r,dict) or r.get("role") not in ("me","agent") or not valid_text(r.get("body")):
                raise ValueError()
            if screen:
                r["key"]="screen-"+signature([a,r["role"],r["body"]])
                r["ts"]=None
            k=r.get("key")
            if not screen and (not isinstance(k,str) or not HASH.fullmatch(k) or k in seen):raise ValueError()
            t=r.get("ts")
            if t is not None and (type(t)!=int or not 946684800000<t<=millis()+300000):raise ValueError()
            seen.add(k)
        return rows

    def screen_match(self,a,rows,known):
        # Accessibility IDs change on re-render. Require a unique, already delivered
        # provider-attested question AND answer in the owner's DM, in that order.
        for q,r in reversed(list(zip(rows,rows[1:]))):
            if q.get("anchorOnly") or r.get("anchorOnly"):continue
            if q["role"]!="me" or r["role"]!="agent" or len(q["body"])<20:continue
            if sum(x["key"]==q["key"] for x in rows)!=1 or sum(x["key"]==r["key"] for x in rows)!=1:continue
            match=self.db.execute("""SELECT m.id,n.id FROM messages m JOIN messages n ON n.room=m.room
               WHERE m.room=? AND n.room=? AND m.author='me' AND n.author=? AND m.body=? AND n.body=?
               AND ((n.parent=m.id AND n.source GLOB ?) OR (
                  m.source GLOB 'native-*:*' AND n.source GLOB 'native-*:*'
                  AND m.source NOT GLOB '*:screen-*' AND n.source NOT GLOB '*:screen-*'
                  AND (n.ts,n.seq)>(m.ts,m.seq) AND NOT EXISTS(
                    SELECT 1 FROM messages b WHERE b.room=m.room AND (b.ts,b.seq)>(m.ts,m.seq)
                    AND (b.ts,b.seq)<(n.ts,n.seq))))""",(a,a,a,q["body"],r["body"],a+"-web:*")).fetchall()
            if len(match)==1 and all(mid in known.values() for mid in match[0]):
                known[q["key"]],known[r["key"]]=match[0]
                return True
        # Long chats evict the originally pinned exchange from the rendered page.
        # Continue only from a unique contiguous run already verified locally.
        # Never bootstrap a view using an unconfirmed MCP claim.
        if len(rows)<5:return False
        records=self.db.execute("""SELECT id,author,body,source FROM messages
            WHERE room=? ORDER BY ts DESC,seq DESC LIMIT 500""",(a,)).fetchall()
        history=list(reversed(records))
        verified=set(known.values())
        def pair(m):
            if m["id"] not in verified or not (m["source"] or "").startswith("native-"):return None
            return ("me" if m["author"]=="me" else "agent",m["body"])
        prev=[pair(m) for m in history]
        visible=[None if r.get("anchorOnly") else (r["role"],r["body"]) for r in rows]
        for start in range(len(rows)-5,-1,-1):
            run=visible[start:start+5]
            if None in run or len(set(run))!=5 or len({r[0] for r in run})!=2:continue
            if sum(len(r[1]) for r in run)<200:continue
            if sum(visible[i:i+5]==run for i in range(len(visible)-4))!=1:continue
            if sum(prev[i:i+5]==run for i in range(len(prev)-4))==1:return True
        return False

    def continuations(self,a,rows,known,held,screen):
        """A provider article can expand after the worker recorded its first bubble.
        Attach only a continuous chain of native IDs inside that exact article.
        No guessing from time, screen text or the most recently active room.
        """
        extra={}
        if screen or a!="duet":return extra
        for i,row in enumerate(rows):
            if not i or i in held or row["role"]!="agent" or row["key"] in known:continue
            previous=rows[i-1]["key"]
            if row.get("continues")!=previous or i-1 in held:continue
            if i-1 in extra:
                extra[i]=extra[i-1]
                continue
            if previous not in known:continue
            origin=self.db.execute("""SELECT q.* FROM messages x JOIN messages q ON x.parent=q.id
                JOIN deliveries d ON d.mid=q.id AND d.agent=x.author
                JOIN native_turns t ON t.mid=q.id AND t.agent=d.agent
                JOIN rooms r ON r.id=q.room
                WHERE x.id=? AND x.author=? AND x.room=q.room AND
                (q.author='me' OR (q.author='system' AND q.mode='channel' AND
                 EXISTS(SELECT 1 FROM channel_rounds cr WHERE cr.mid=q.id AND cr.number>1 AND cr.root=q.parent)))
                AND instr(d.payload,?)<>1 AND x.source=? AND x.body=? AND d.state='native_replied' AND t.echo IS NOT NULL
                AND t.finger=? AND r.kind IN ('group','channel') AND q.mode=r.kind""",
                (known[previous],a,DUET_HEADER,a+"-web:"+previous,rows[i-1]["body"],self.paired(a))).fetchone()
            if not origin:continue
            room=self.hub.room(origin["room"])
            if room["archived"] or a not in room["members"]:
                held.add(i)
            else:extra[i]=origin
        return extra

    def question(self,a,where,value):
        """A shared question this agent received. Its room decides whether it may still be answered."""
        q=self.db.execute("""SELECT q.*,d.payload,d.state delivery FROM messages q
            JOIN deliveries d ON d.mid=q.id AND d.agent=? AND d.remote IS NULL JOIN rooms r ON r.id=q.room
            WHERE """+where+""" AND r.kind IN ('group','channel') AND q.mode=r.kind
            AND (q.author='me' OR (q.author='system' AND q.mode='channel' AND
              EXISTS(SELECT 1 FROM channel_rounds cr WHERE cr.mid=q.id AND cr.number>1 AND cr.root=q.parent)))
            AND d.state IN ('dot_replied','dot_uncertain','native_replied','native_uncertain')""",(a,value)).fetchone()
        if not q:return None,False
        room=self.hub.room(q["room"])
        return q,not room["archived"] and a in room["members"]

    def later(self,a,rows,known,held,screen):
        """Work finished after its turn was closed. Returns {row index: (question, text)}.

        Duet: only the exact tags of a question the Hub sent. Dot and Muse: only an unbroken
        run of their own native messages after the one question that is still open. Anything
        after another message of the owner, or after a gap, stays private.
        """
        found={}
        if a=="duet":
            fresh=[i for i,r in enumerate(rows) if r["role"]=="agent" and r["key"] not in known]
            marks={i:m for i in fresh if (m:=MARKED.search(rows[i]["body"].strip()))}
            answers=[dict(id=i,text=rows[i]["body"],joined=i>0 and i-1 in fresh and
                rows[i].get("continues")==rows[i-1]["key"]) for i in fresh]
            for tag in {m[1] for m in marks.values() if m[1]} if not screen else ():
                q,ok=self.question(a,"instr(d.payload,?)=1",f"{DUET_HEADER}每則本題回答都以〔起{tag}〕開頭")
                if ok:
                    for x in split_duet(q["payload"],answers,q["mode"]=="channel")[0]:
                        if not PASS.fullmatch(x["text"]):found[x["id"]]=(q,x["text"])
            # Transport marks never belong in the private chat, whoever they were meant for.
            for i in fresh:
                if i not in found and (i in marks or i-1 in held and rows[i].get("continues")==rows[i-1]["key"]):held.add(i)
            return found
        mid=None if screen else self.listening(a)
        q,ok=self.question(a,"q.id=?",mid) if mid else (None,False)
        if not ok:return found
        own={mid,*(r[0] for r in self.db.execute("SELECT id FROM messages WHERE parent=? AND author=?",(mid,a)))}
        run=False
        for i,r in enumerate(rows):
            if r["key"] in known:run=known[r["key"]] in own
            elif run:
                run=(r["role"]=="agent" and i not in held and r.get("prev")==rows[i-1]["key"]
                     and not PASS.fullmatch(r["body"].strip()))
                if run:found[i]=(q,r["body"])
        return found

    def merge(self,a,data,screen=False,*,source_name=None):
        pin=self.paired(a)
        if not pin or self.busy(a) or not isinstance(data,dict):return "paused"
        if not screen and data.get("finger")!=pin:return "unpaired"
        rows=self.validated(a,data,screen)
        known=self.known(a)
        refs=[r["key"] for r in rows]
        if screen:
            if not self.screen_match(a,rows,known):return "unverified"
            # Desktop formatting can differ from web formatting. Once the timeline has
            # a baseline, only append past a unique, exact match to its latest bubble.
            if self.db.execute("SELECT 1 FROM native_watermark WHERE agent=?",(a,)).fetchone():
                tail=self.db.execute("""SELECT id,author,body FROM messages WHERE room=?
                    ORDER BY ts DESC,seq DESC LIMIT 1""",(a,)).fetchone()
                matches=[i for i,r in enumerate(rows) if tail and
                    ((not r.get("anchorOnly") and r["body"]==tail["body"] and
                    ("me" if r["role"]=="me" else a)==tail["author"]) or card_boundary(a,r,tail))]
                if len(matches)!=1:return "unverified"
                rows=rows[matches[0]:]
                if rows[0].get("anchorOnly"):
                    rows[0]=dict(key="boundary-"+tail["id"],role="agent",body=tail["body"],ts=None,boundary=True)
                known[rows[0]["key"]]=tail["id"]
            rows=[r for r in rows if not r.get("anchorOnly")]
        elif a!="dot":
            c=self.hub.companions[a]
            if c.witness not in refs and not any(k in known for k in refs):return "unverified"
        watermark=self.db.execute("SELECT * FROM native_watermark WHERE agent=?",(a,)).fetchone()
        now=millis()
        # Use only trustworthy times for first-import notifications. For rendered rows
        # with no timestamp, interpolate display order around an existing Hub turn.
        anchored={}
        mapped={}
        held=set()
        extra={i:(q,rows[i]["body"]) for i,q in self.continuations(a,rows,known,held,screen).items()}
        late=self.later(a,rows,known,held,screen)
        extra.update(late)
        suppress=False
        lost={x[0] for x in self.db.execute("""SELECT d.payload FROM deliveries d JOIN messages m
            ON d.mid=m.id WHERE agent=? AND d.state='native_unconfirmed' AND m.room!=?""",(a,a))}
        for i,r in enumerate(rows):
            key=r["key"]
            if r["role"]=="me":
                suppress=(r["body"].startswith((PREFIX,DUET_HEADER)) or r["body"] in lost)
            # A private import must never duplicate transport wrappers, skips or an
            # unresolved channel exchange. The worker records confirmed replies.
            if key not in known and i not in extra and (suppress or PASS.fullmatch(r["body"].strip())):
                held.add(i)
            if i in held or i in extra:continue
            who="me" if r["role"]=="me" else a
            mid=known.get(key)
            if mid:
                old=self.db.execute("SELECT author,ts,source FROM messages WHERE id=?",(mid,)).fetchone()
                # The outgoing review is a system divider in Hub and an owner
                # echo on the pinned page. Never import it as a private message.
                marker=old and old["author"]=="system" and (old["source"] or "").startswith("channel-round:")
                if old and old["author"]!=who and not (who=="me" and marker):raise ValueError()
                mapped[i]=mid
                if old:anchored[i]=old["ts"]
                continue
            if screen and refs.count(key)>1:
                held.add(i)
                continue
            # Legacy desktop/mailbox copies have no native ID. Never merge two distinct
            # confirmed IDs just because their bodies are identical.
            hits=self.db.execute("""SELECT m.id,m.ts,m.source FROM messages m WHERE m.author=? AND m.body=?
                AND (m.room=? OR EXISTS(SELECT 1 FROM deliveries d WHERE d.agent=? AND d.mid=coalesce(m.parent,m.id)))""",
                (who,r["body"],a,a)).fetchall()
            if not screen:
                hits=[x for x in hits if (x["id"] not in known.values() or
                    (x["source"] or "").endswith(":screen-"+signature([a,r["role"],r["body"]]))) and
                    (not r.get("ts") or abs(x["ts"]-r["ts"])<=600000 or ":screen-" in (x["source"] or ""))]
            if hits:
                if len(hits)==1:
                    mapped[i]=hits[0]["id"]
                    anchored[i]=hits[0]["ts"]
                else:held.add(i)
        if not anchored and not any(r.get("ts") for r in rows):return "unverified"
        # An unresolved group delivery must not turn into a visible private reply.
        # Its own late answer, found above, is what resolves it.
        settled={q["id"] for q,_ in late.values()}
        unresolved=any(r["mid"] not in settled for r in self.db.execute("""SELECT d.mid FROM deliveries d
            JOIN messages m ON m.id=d.mid WHERE d.agent=?
            AND d.state IN ('dot_uncertain','native_uncertain') AND m.room!=?""",(a,a)))
        if unresolved and not late:return "uncertain"
        added=0
        latest=watermark["latest"] if watermark else 0
        with self.db:
            for i,r in enumerate(rows):
                if i in held or unresolved and i not in extra:continue
                key=r["key"]
                mid=mapped.get(i)
                if i in extra:
                    parent,text=extra[i]
                    mid=uuid4().hex
                    self.hub.insert(mid,parent["room"],a,text,parent["mode"],parent["id"],source=a+"-web:"+key)
                    anchored[i]=now
                if not mid:
                    left=max((p for p in anchored if p<i),default=None)
                    right=min((p for p in anchored if p>i),default=None)
                    ts=r.get("ts")
                    if not ts:
                        if right is not None:
                            ts=anchored[right]-(right-i)
                            if left is not None:ts=max(ts,anchored[left])
                        elif left is not None:ts=max(anchored[left]+1,now-len(rows)+i)
                        else:
                            held.add(i)
                            continue
                    fresh=bool(watermark and (r.get("ts") and ts>max(watermark["started"],latest)
                        or not r.get("ts") and right is None and left is not None and anchored[left]>=latest))
                    source=("native-new:" if fresh else "native-old:")+a+(":" if r.get("ts") else ":estimated:")+key
                    mid=uuid4().hex
                    self.db.execute("""INSERT INTO messages(id,room,author,body,mode,ts,shown,source)
                        VALUES(?,?,?,?,'dm',?,1,?)""",(mid,a,"me" if r["role"]=="me" else a,r["body"],ts,source))
                    added+=1
                    anchored[i]=ts
                if not r.get("boundary"):
                    self.db.execute("INSERT OR IGNORE INTO native_mirror VALUES(?,?,?)",(a,key,mid))
            for mid in settled:
                for prefix in ("dot","native"):
                    self.db.execute("UPDATE deliveries SET state=? WHERE mid=? AND agent=? AND state=?",
                        (prefix+"_replied",mid,a,prefix+"_uncertain"))
                self.db.execute("UPDATE native_open SET until=min(until,?) WHERE agent=? AND mid=?",
                    (time.time()+LISTEN_ANSWERED,a,mid))
            high=max([latest,*anchored.values()])
            if not unresolved and (not watermark or high>latest):
                self.db.execute("""INSERT INTO native_watermark VALUES(?,?,?) ON CONFLICT(agent)
                    DO UPDATE SET latest=excluded.latest""",(a,now,high))
        if unresolved:return "uncertain"
        self.report(a,"partial",added=added,held=len(held),matched=len(mapped),synced=now,
            source=source_name or ("desktop" if screen else "worker"),
            cachedAt=data.get("cachedAt") if source_name=="muse_app" else None,
            count=self.db.execute("SELECT count(*) FROM messages WHERE room=? AND source GLOB 'native-*:*'",(a,)).fetchone()[0])
        return "partial"

    def want_probe(self,a):
        if self.next_probe.get(a,0)>time.monotonic() or self.busy(a):return None
        return self.paired(a)

    def observe(self,a,probe):
        # Only call from a pinned, idle WebView already opened for a normal delivery.
        # Never launch one, navigate, poll a relay, or move the provider's read cursor.
        data=probe.get("history")
        if not data or probe.get("state")!="ready" or self.busy(a):return
        try:
            value=signature(data)
            prev,since=self.sample.get(a,(None,0))
            if value!=prev:
                self.sample[a]=(value,time.monotonic())
            elif time.monotonic()-since>=12:
                state=self.merge(a,dict(data,finger=probe.get("finger")))
                if state!="partial":self.report(a,state)
                self.next_probe[a]=time.monotonic()+30
        except (TypeError,ValueError,sqlite3.Error,KeyError,OverflowError):
            self.report(a,"unverified")

    def request(self,a=None):
        for name in (AGENTS if a is None else (a,)):
            if name in AGENTS and self.due.get(name,0)<=time.monotonic():
                self.pending.add(name)
                self.event.set()

    async def read(self,a,*,desktop=False,snapshot=False):
        args=(["--snapshot"] if snapshot else ["--desktop"] if desktop else []) if a=="muse" else []
        p=await asyncio.create_subprocess_exec(str(READER),a.title(),*args,stdin=asyncio.subprocess.DEVNULL,
            stdout=asyncio.subprocess.PIPE,stderr=asyncio.subprocess.DEVNULL,limit=2**23,creationflags=NO_WINDOW)
        try:
            async with asyncio.timeout(16):
                raw=await p.stdout.readline()
                await p.wait()
                return json.loads(raw)
        finally:
            if p.returncode is None:
                with contextlib.suppress(ProcessLookupError):p.kill()
                await p.wait()

    async def desktop(self,a,pin,driver):
        packet=await self.read(a,desktop=True)
        if packet.get("state")!="screen":
            return packet["state"] if packet.get("state") in ("no_view","closed","minimized","other_view","changing","unsupported") else "unverified"
        # Re-read only this native view. A source switch during the settle period
        # must never compare an offline cache with an accessibility snapshot.
        await asyncio.sleep(SCREEN_SETTLE)
        if self.busy(a) or driver.proc is not None:return "busy"
        if self.paired(a)!=pin:return "paused"
        if packet!=await self.read(a,desktop=True):return "changing"
        if self.paired(a)!=pin or self.busy(a) or driver.proc is not None:return "paused"
        return self.merge(a,packet["data"],screen=True)

    async def check(self,a):
        pin=self.paired(a)
        if not pin:return "paused"
        driver=self.hub.direct.background if a=="dot" else self.hub.companions[a]
        # Only the pinned page can prove which question a later answer belongs to.
        if self.busy(a) or driver.proc is not None or self.listening(a):return "busy"
        try:
            snapshot_ok=False
            if a=="muse":
                packet=await self.read(a,snapshot=True)
                if packet.get("state")=="snapshot":
                    data=packet["data"]
                    if self.paired(a)!=pin or self.busy(a) or driver.proc is not None:return "paused"
                    # One stable, complete version of the main-chat file. The worker
                    # checks identity and rejects any replacement during its read.
                    if type(data.get("cachedAt"))!=int or data["cachedAt"]>millis()+300000:return "unverified"
                    if data.get("rows"):
                        status=self.merge(a,data,source_name="muse_app")
                        if status!="partial":return status
                        snapshot_ok=True
                        if self.status[a]["added"]:return status
                elif packet.get("state")=="changing":return "changing"
            result=await self.desktop(a,pin,driver)
            if snapshot_ok and result not in ("busy","paused","partial"):
                self.report(a,"partial",desktopState=result)
                return "partial"
            if a!="muse" or result not in ("no_view","closed","minimized","other_view","unsupported"):
                return result
            # No accessible desktop. A cache hit does not imply a fresh cloud check.
            async with driver.profile_lock:
                if self.busy(a) or driver.proc is not None:return "busy"
                if self.paired(a)!=pin:return "paused"
                packet=await self.read(a)
            if packet.get("state")!="offline" or packet.get("served")!=1 or packet.get("hidden") is not True:
                return "unverified"
            if not packet.get("data"):return result
            if self.paired(a)!=pin or self.busy(a):return "paused"
            status=self.merge(a,packet["data"],source_name="web_cache")
            if status=="partial":self.report(a,"cache",desktopState=result)
            return status
        except (OSError,ValueError,KeyError,AttributeError,TypeError,TimeoutError,sqlite3.Error,OverflowError):
            return "unverified"

    async def run(self):
        async def one(a):
            self.due[a]=time.monotonic()+20
            self.next_probe.pop(a,None)
            state=await self.check(a)
            if state!="partial":self.report(a,state)
        while True:
            self.request()
            deadline=time.monotonic()+INTERVAL
            while time.monotonic()<deadline:
                self.event.clear()
                batch,self.pending=self.pending,set()
                if batch:await asyncio.gather(*(one(a) for a in batch))
                with contextlib.suppress(TimeoutError):
                    await asyncio.wait_for(self.event.wait(),max(0,deadline-time.monotonic()))

