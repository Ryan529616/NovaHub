"""Room/actor scoped binary uploads. Staging is private, bounded and independent of chat events."""
import asyncio
import hashlib
import json
import re
import secrets
import sqlite3
import time
from starlette.requests import ClientDisconnect
from starlette.responses import JSONResponse
import attachments

MIN = 16 * 1024
MAX = 256 * 1024
TTL = 4 * 3600
CAP = 128 * 1024 * 1024


def require(ok, message):
    if not ok:
        raise ValueError(message)


def ident(v):
    require(isinstance(v, str) and re.fullmatch("[a-f0-9]{32}",v), "無效的上傳識別碼")
    return v


def sha(raw):
    return hashlib.sha256(raw).hexdigest()


def manifest(files):
    require(type(files) is list and 1 <= len(files) <= 3,"每則限 1 到 3 個附件")
    out = []
    for f in files:
        require(type(f) is dict and set(f)=={"name","size","sha256"},"無效附件")
        attachments.extension(f["name"])
        require(type(f["size"]) is int and 0 < f["size"] <= attachments.LIMIT and
                type(f["sha256"]) is str and re.fullmatch("[0-9a-f]{64}",f["sha256"]),"附件長度或校驗碼有誤")
        out.append(f)
    require(sum(f["size"] for f in out) <= attachments.LIMIT,"每則合計最多 10 MB")
    return json.dumps(out,sort_keys=True,ensure_ascii=False)


class MissingUpload(LookupError):
    pass


class Uploads:
    def __init__(self, hub):
        self.hub = hub
        self.db = sqlite3.connect(hub.folder/"pending-uploads.sqlite3",timeout=2)
        self.db.row_factory = sqlite3.Row
        self.db.executescript("""
        PRAGMA foreign_keys=ON;
        PRAGMA journal_mode=WAL;
        CREATE TABLE IF NOT EXISTS batches (
          batch TEXT PRIMARY KEY, room TEXT NOT NULL, actor TEXT NOT NULL, mid TEXT NOT NULL,
          spec TEXT NOT NULL, size INTEGER NOT NULL, expires INTEGER NOT NULL,
          UNIQUE(room,actor,mid));
        CREATE TABLE IF NOT EXISTS parts (
          batch TEXT NOT NULL REFERENCES batches ON DELETE CASCADE, idx INTEGER NOT NULL,
          pos INTEGER NOT NULL, body BLOB NOT NULL, PRIMARY KEY(batch,idx,pos));
        """)
        self.next_gc = 0
        self.expire()
        self.slots = asyncio.Semaphore(10)
        self.active = set()

    def expire(self):
        now = int(time.time())
        if now >= self.next_gc:
            with self.db:
                self.db.execute("DELETE FROM batches WHERE expires<=?",(now,))
            self.next_gc = now+60

    def lookup(self,room,actor,batch):
        row=self.db.execute("SELECT * FROM batches WHERE batch=? AND room=? AND actor=? AND expires>?",
                            (ident(batch),room,actor,int(time.time()))).fetchone()
        if not row:
            raise MissingUpload
        return row

    def drop(self, batch):
        with self.db:
            self.db.execute("DELETE FROM batches WHERE batch=?",(batch,))

    def offsets(self,batch,count):
        sizes=[0]*count
        for idx,n in self.db.execute("SELECT idx,sum(length(body)) FROM parts WHERE batch=? GROUP BY idx",(batch,)):
            sizes[idx]=n
        return sizes

    def begin(self,room,actor,mid,files):
        spec=manifest(files)
        ident(mid)
        actual=mid if actor=="me" else sha((actor+mid).encode())[:32]
        posted=self.hub.message(actual)
        record=self.db.execute("SELECT * FROM batches WHERE room=? AND actor=? AND mid=?",
                               (room,actor,mid)).fetchone()
        if posted:
            # A lost final response must never produce another post or another agent call.
            stored=self.hub.db.execute("SELECT name,size,signature FROM attachments WHERE scope=? AND ref=? ORDER BY rowid",
                                       (room,actual))
            require(posted["room"]==room and posted["author"]==actor and
                    [tuple(x) for x in stored]==[(f["name"],f["size"],f["sha256"]) for f in files],
                    "訊息識別碼已使用")
            if record: self.drop(record["batch"])
            return {"posted":True}
        now=int(time.time())
        if record and record["expires"]<=now:
            self.drop(record["batch"])
            record=None
        if record:
            require(record["spec"]==spec,"檔案內容已變更，請重新選擇")
            batch=record["batch"]
        else:
            size=sum(f["size"] for f in files)
            usage=self.db.execute("SELECT coalesce(sum(size),0),count(*),count(CASE WHEN actor=? THEN 1 END) FROM batches",
                                  (actor,)).fetchone()
            require(usage[0]+size<=CAP and usage[1]<128 and usage[2]<6,"暫存已滿，請取消未完成的上傳或稍後再試")
            batch=secrets.token_hex(16)
            with self.db:
                self.db.execute("INSERT INTO batches VALUES(?,?,?,?,?,?,?)",(batch,room,actor,mid,spec,size,now+TTL))
        return {"batch":batch,"offsets":self.offsets(batch,len(files)),"maxChunk":MAX}

    def append(self,room,actor,batch,idx,pos,checksum,body):
        rec=self.lookup(room,actor,batch)
        files=json.loads(rec["spec"])
        require(0<=idx<len(files) and 0<=pos<files[idx]["size"],"附件位置錯誤")
        end=pos+len(body)
        require(0<len(body)<=MAX and end<=files[idx]["size"] and
                (len(body)>=MIN or end==files[idx]["size"]),"分塊長度不符")
        require(sha(body)==checksum,"分塊校驗失敗")
        cursor=self.offsets(batch,len(files))[idx]
        if pos<cursor:
            old=self.db.execute("SELECT body FROM parts WHERE batch=? AND idx=? AND pos=?",(batch,idx,pos)).fetchone()
            require(old is not None and old[0]==body,"分塊與已收到的內容不同")
            return {"offset":cursor}
        if pos!=cursor:
            return {"offset":cursor}
        with self.db:
            self.db.execute("INSERT INTO parts VALUES(?,?,?,?)",(batch,idx,pos,body))
            self.db.execute("UPDATE batches SET expires=? WHERE batch=?",(int(time.time())+TTL,batch))
        return {"offset":end}

    async def prepare(self,data,room,actor):
        """Pass the original validators verified bytes. No parse before every part is acknowledged."""
        if "upload" not in data:
            await attachments.prepare(data)
            return None
        require("files" not in data,"不可混用附件格式")
        batch=ident(data.pop("upload"))
        rec=self.lookup(room,actor,batch)
        require(rec["mid"]==ident(data.get("id")),"上傳與訊息不符")
        if batch in self.active:
            raise BlockingIOError
        self.active.add(batch)
        try:
            files=[]
            for idx,f in enumerate(json.loads(rec["spec"])):
                parts=self.db.execute("SELECT body FROM parts WHERE batch=? AND idx=? ORDER BY pos",(batch,idx))
                body=b"".join(p[0] for p in parts)
                require(len(body)==f["size"],"尚未上傳完成，請續傳")
                if sha(body)!=f["sha256"]:
                    with self.db:
                        self.db.execute("DELETE FROM parts WHERE batch=? AND idx=?",(batch,idx))
                    raise ValueError("整檔校驗失敗，請重傳此檔")
                files.append(dict(name=f["name"],data=body))
            data["files"]=files
            await attachments.prepare(data,binary=True)
            return batch
        finally:
            self.active.discard(batch)

    async def endpoint(self,req,rooms=None):
        """Guest identity and room come exclusively from the existing ticket."""
        h=req.headers
        def scope():
            if rooms is not None:
                a=h.get("authorization","")
                if not a.startswith("Bearer "): raise PermissionError
                p=rooms.auth(a[7:])
                return p["room"],p["id"]
            if h.get("authorization"): raise PermissionError
            room=self.hub.room(h.get("x-upload-room",""))
            require(not room["archived"] and room["kind"]!="channel","此處無法上傳")
            return room["id"],"me"
        try:
            self.expire()
            who=scope()
            kind=h.get("content-type","").split(";")[0]
            require(kind in ("application/json","application/octet-stream"),"無效上傳格式")
            limit=MAX if kind=="application/octet-stream" else 8192
            if self.slots.locked():
                return JSONResponse({"error":"請稍後續傳"},429)
            async with self.slots,asyncio.timeout(65):
                raw=bytearray()
                async for chunk in req.stream():
                    require(len(raw)+len(chunk)<=limit,"上傳區塊過大")
                    raw.extend(chunk)
                if scope()!=who: raise PermissionError
                if kind=="application/octet-stream":
                    idx,pos=h.get("x-file-index",""),h.get("x-file-offset","")
                    require(re.fullmatch("[0-2]",idx) and re.fullmatch("[0-9]{1,8}",pos),"上傳位置錯誤")
                    return JSONResponse(self.append(*who,h.get("x-upload-id"),int(idx),int(pos),
                                                    h.get("x-chunk-sha256"),bytes(raw)))
                d=json.loads(raw)
                require(type(d) is dict,"上傳格式錯誤")
                if d.get("op")=="begin" and set(d)=={"op","id","files"}:
                    return JSONResponse(self.begin(*who,d["id"],d["files"]))
                if d.get("op")=="cancel" and set(d)=={"op","batch"}:
                    rec=self.lookup(*who,d["batch"])
                    self.drop(rec["batch"])
                    return JSONResponse({"cancelled":True})
                raise ValueError("未知上傳動作")
        except PermissionError:
            return JSONResponse({"error":"請確認加入資格"},403)
        except MissingUpload:
            return JSONResponse({"error":"暫存已失效，請重試"},404)
        except (ClientDisconnect,TimeoutError):
            return JSONResponse({"error":"上傳中斷，請續傳"},408)
        except (RecursionError,UnicodeError,json.JSONDecodeError):
            return JSONResponse({"error":"無效的上傳請求"},400)
        except ValueError as e:
            return JSONResponse({"error":str(e)[:100]},400)
