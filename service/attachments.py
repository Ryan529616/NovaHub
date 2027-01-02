"""Room-bound files, never web-root files. A PDF is read by a separate short-lived process."""
import asyncio
import base64
import binascii
import hashlib
import re
import secrets
import subprocess
import sys
from dataclasses import dataclass
from pathlib import Path
from urllib.parse import quote

import imagesize
from cli import NO_WINDOW
from starlette.responses import Response

LIMIT=10*1024*1024
WIRE=14*1024*1024
TEXT=set("txt md csv tsv log json tex v sv svh vh py c cpp h js ts cir sp spice net vhd vhdl sdc tcl yaml yml".split())
IMAGES={"png":"PNG","jpg":"JPEG","jpeg":"JPEG","webp":"WEBP","gif":"GIF"}
CAP=2*1024**3

@dataclass
class File:
    name:str
    mime:str
    raw:bytes
    excerpt:str
    @property
    def signature(self): return hashlib.sha256(self.raw).hexdigest()

def init(db):
    db.executescript("""
      CREATE TABLE IF NOT EXISTS attachments(
        id TEXT PRIMARY KEY, scope TEXT NOT NULL, ref TEXT NOT NULL, name TEXT NOT NULL,
        mime TEXT NOT NULL, size INTEGER NOT NULL, signature TEXT NOT NULL, excerpt TEXT NOT NULL,
        content BLOB NOT NULL);
      CREATE INDEX IF NOT EXISTS file_index ON attachments(scope,ref);
    """)

def pdf_text(raw):
    import pypdf
    here=Path(__file__).resolve().parent
    try:
        p=subprocess.run([sys.executable,"-I",str(here/"pdftext.py"),str(Path(pypdf.__file__).resolve().parent.parent)],
            input=raw,stdout=subprocess.PIPE,stderr=subprocess.DEVNULL,timeout=15,creationflags=NO_WINDOW)
    except (OSError,subprocess.TimeoutExpired):raise ValueError("讀取 PDF 逾時，請改附文字或截圖") from None
    if p.returncode:raise ValueError("無法讀取 PDF，請確認檔案沒有損壞或密碼保護")
    return p.stdout.decode("utf-8","replace")

def extension(name):
    if not isinstance(name,str) or not re.fullmatch(r'[^\\/:*?"<>|\x00-\x1f\x7f\u202a-\u202e\u2066-\u2069\ud800-\udfff]{1,150}',name) or name.startswith("."):
        raise ValueError("請更換檔名")
    ext=name.rpartition(".")[2].lower()
    if ext not in IMAGES and ext not in TEXT and ext not in ("pdf","wav"):
        raise ValueError("不支援的附件類型")
    return ext

def parse(files,*,binary=False):
    if type(files)!=list or len(files)>3: raise ValueError("每則最多三個附件")
    result=[]
    total=0
    for item in files:
        if type(item)!=dict or set(item)!={"name","data"}: raise ValueError("無效附件")
        name=item["name"]
        ext=extension(name)
        if binary:
            raw=item["data"]
            if not isinstance(raw,bytes): raise ValueError("無效附件")
        else:
            try:
                if not isinstance(item["data"],str): raise ValueError()
                raw=base64.b64decode(item["data"],validate=True)
            except (binascii.Error, ValueError): raise ValueError("附件編碼錯誤") from None
        total+=len(raw)
        if not raw or total>LIMIT: raise ValueError("附件不可空白，每則合計最多 10 MB")
        if ext in IMAGES:
            imagesize.check(IMAGES[ext],raw)
            mime="image/"+IMAGES[ext].lower()
            excerpt=""
        elif ext=="wav":
            import struct
            if (len(raw)<46 or len(raw)>3840044 or len(raw)%2 or raw[:4]!=b"RIFF" or
                raw[8:16]!=b"WAVEfmt " or raw[36:40]!=b"data" or
                struct.unpack_from("<I",raw,4)[0]!=len(raw)-8 or
                struct.unpack_from("<IHHIIHH",raw,16)!=(16,1,1,16000,32000,2,16) or
                struct.unpack_from("<I",raw,40)[0]!=len(raw)-44):
                raise ValueError("語音請用 Hub 錄音，最長 120 秒")
            mime="audio/wav";excerpt=""
        elif ext=="pdf" and raw.startswith(b"%PDF-"):
            mime="application/pdf"
            excerpt=pdf_text(raw).strip()[:6000]
        elif ext in TEXT and b"\x00" not in raw:
            mime="text/plain"
            try: excerpt=raw.decode("utf-8-sig").strip()[:6000]
            except UnicodeError: raise ValueError("文字附件請儲存為 UTF-8") from None
        else: raise ValueError("請選靜態 PNG、JPG、WebP、GIF、PDF 或 UTF-8 文字與程式碼檔")
        result.append(File(name,mime,raw,excerpt.replace("\x00","")))
    return result

_slots=asyncio.Semaphore(2)

async def prepare(data,*,binary=False):
    if "files" not in data: return
    if _slots.locked(): raise ValueError("附件處理中，請稍後再試")
    async with _slots:
        data["files"]=await asyncio.to_thread(parse,data["files"],binary=binary)

def save(db,scope,ref,files):
    if not files: return
    size=sum(len(f.raw) for f in files)
    if db.execute("SELECT coalesce(sum(size),0) FROM attachments").fetchone()[0]+size>CAP:
        raise ValueError("附件儲存空間已滿")
    if type(scope)==int and db.execute("SELECT coalesce(sum(size),0) FROM attachments WHERE scope=?",
                                      (str(scope),)).fetchone()[0]+size>150*1024**2:
        raise ValueError("單堂附件總量已達 150 MB")
    for f in files:
        db.execute("INSERT INTO attachments VALUES(?,?,?,?,?,?,?,?,?)",
                   (secrets.token_hex(16),str(scope),str(ref),f.name,f.mime,len(f.raw),f.signature,f.excerpt,f.raw))

def match(db,scope,ref,files):
    old=db.execute("SELECT name,signature FROM attachments WHERE scope=? AND ref=? ORDER BY rowid",
                   (str(scope),str(ref)))
    return [(r[0],r[1]) for r in old]==[(f.name,f.signature) for f in files]

def listing(db,scope,ref):
    return [dict(r) for r in db.execute("SELECT id,name,mime,size,length(excerpt) AS chars FROM attachments "
                 "WHERE scope=? AND ref=? ORDER BY rowid",(str(scope),str(ref)))]

def download(db,scope,key):
    if not isinstance(key,str) or not re.fullmatch("[0-9a-f]{32}",key):
        raise ValueError("無效的附件")
    row=db.execute("SELECT name,mime,content FROM attachments WHERE scope=? AND id=?",(str(scope),key)).fetchone()
    if not row: return Response(status_code=404)
    return Response(row["content"],media_type=row["mime"],headers={
        "Content-Disposition":"attachment; filename*=UTF-8''"+quote(row["name"],safe=""),
        "Cache-Control":"no-store","X-Content-Type-Options":"nosniff"})
