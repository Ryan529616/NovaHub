"""Receipts reference specific shared messages. Keystrokes never leave the client."""
import time
from hub import check,now
from agent_access import LABELS

class Presence:
    def __init__(self,rooms):
        self.rooms=rooms
        self.db=rooms.db
        self.typing={}
        self.version=0
        self.db.execute("""CREATE TABLE IF NOT EXISTS room_reads(
            mid TEXT REFERENCES messages(id), reader TEXT, at INTEGER NOT NULL,
            PRIMARY KEY(mid,reader))""")

    def expire(self):
        for k,deadline in list(self.typing.items()):
            if deadline<=time.monotonic():self.stop(*k)

    def stop(self,rid,actor):
        if self.typing.pop((rid,actor),None) is not None:self.version+=1

    def update(self,d,rid,person):
        actor=person["id"] if person else "me"
        check(set(d)<=({"action","read","typing"} if person else {"action","read","typing","room"}),"狀態欄位有誤")
        if "typing" in d:check(type(d["typing"]) is bool,"輸入狀態有誤")
        ids=d.get("read",[])
        check(type(ids) is list and len(ids)<=40 and all(type(k) is str and 0<len(k)<=80 for k in ids),"已讀範圍有誤")
        with self.db:
            for mid in set(ids):
                # A guest cannot acknowledge a hidden, unshared, or foreign message.
                self.db.execute("""INSERT OR IGNORE INTO room_reads(mid,reader,at)
                    SELECT id,?,? FROM messages m WHERE m.id=? AND room=? AND shown=1
                    AND author!=? AND mode='group' AND EXISTS
                    (SELECT 1 FROM audience WHERE mid=m.id AND (?='me' OR person=?))""",
                    (actor,now(),mid,rid,actor,actor,actor))
        if d.get("typing") is True:
            if (rid,actor) not in self.typing:self.version+=1
            self.typing[rid,actor]=time.monotonic()+5
        elif "typing" in d:self.stop(rid,actor)
        return {"ok":True}

    def decorate(self,data,rid,viewer):
        self.expire()
        names=self.rooms.names(rid,viewer=="me")
        active=self.rooms.active(rid)|{"me"}
        data["typing"]=[names[a] for room,a in self.typing if room==rid and a!=viewer and a in active]
        data["processing"]=[]
        msgs={m["id"]:m for m in data["messages"]}
        if not msgs:return
        placeholders=",".join("?" for _ in msgs)
        by_id={}
        for mid,person,stamp in self.db.execute(f"""SELECT mid,reader,at FROM room_reads
                WHERE mid IN ({placeholders}) ORDER BY at""",list(msgs)):
            if viewer=="me" or person in active:by_id.setdefault(mid,{})[person]=stamp
        audiences={}
        for mid,person in self.db.execute(f"SELECT mid,person FROM audience WHERE mid IN ({placeholders})",list(msgs)):
            if viewer=="me" or person in active:audiences.setdefault(mid,set()).add(person)
        for mid,author in self.db.execute(f"""SELECT id,author FROM messages WHERE mode='group' AND shown=1
                                         AND room=? AND id IN ({placeholders})""",[rid,*msgs]):
            m=msgs[mid]
            eligible=(audiences.get(mid,set())|{"me"})-{author}
            if viewer in eligible and mid in audiences and viewer not in by_id.get(mid,{}):m["canRead"]=True
            if viewer==author and eligible:
                received=by_id.get(mid,{})
                m["readBy"]=[dict(name=names[a],at=ts) for a,ts in received.items() if a in eligible]
                m["readTotal"]=len(eligible)
        for mid,a,state in self.db.execute(f"""SELECT mid,agent,state FROM deliveries WHERE mid IN ({placeholders})
                AND state IN ('preparing','working','desktop_waiting','dot_waiting','native_waiting')""",list(msgs)):
            if viewer=="me" and msgs[mid].get("mode")=="blind":continue
            if a in LABELS and LABELS[a] not in data["processing"]:data["processing"].append(LABELS[a])

