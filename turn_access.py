"""A capability request belongs to one delivery, including its exact external inputs."""
import json
from agent_access import ALLOWED
import research
from hub import check

class TurnAccess:
    def __init__(self,rooms):
        self.rooms,self.db=rooms,rooms.db
        self.db.execute("""CREATE TABLE IF NOT EXISTS turn_requests(
            mid TEXT,agent TEXT,request TEXT NOT NULL,decision TEXT NOT NULL,links TEXT,
            PRIMARY KEY(mid,agent),FOREIGN KEY(mid,agent) REFERENCES deliveries(mid,agent))""")

    def parse(self,raw,policy):
        check(type(raw)==dict and len(raw)<=1,"每題請選一位使用額外能力的 Agent")
        for a,req in raw.items():
            check(a in policy and type(req)==dict and req and set(req)<=set(ALLOWED[a]),"能力不適用於該 Agent")
            for key,v in req.items():
                if key in research.ONLINE:research.validate(key,v)
                else:check(v is True and key not in policy[a],"請選未開放的能力")
        return raw

    def requests(self,mid):
        return {a:json.loads(raw) for a,raw in self.db.execute(
            "SELECT agent,request FROM turn_requests WHERE mid=? AND request!='{}'",(mid,))}

    def add(self,mid,a,request,waiting):
        if request:
            self.db.execute("INSERT INTO turn_requests VALUES(?,?,?,?,NULL)",
                (mid,a,json.dumps(request,sort_keys=True),"waiting" if waiting else "normal"))

    def approve(self,mid,a,decision):
        check(decision in ("review","share"),"請選擇本題回答如何分享")
        self.db.execute("""INSERT INTO turn_requests VALUES(?,?,'{}',?,NULL)
            ON CONFLICT(mid,agent) DO UPDATE SET decision=excluded.decision""",(mid,a,decision))

    def load(self,mid,a,policy):
        row=self.db.execute("SELECT request,decision FROM turn_requests WHERE mid=? AND agent=?",(mid,a)).fetchone()
        req,decision=(json.loads(row[0]),row[1]) if row else ({},"normal")
        check(decision in ("normal","share","review"),"此申請未獲核准")
        extra=set(req)-set(policy[a])
        return list(dict.fromkeys([*policy[a],*req])),req,decision,bool(extra or decision=="review")
