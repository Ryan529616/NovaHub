"""Same-origin desktop adapter. The original chat/relay databases are never opened by this module."""
import asyncio
import json
import secrets
import sqlite3
import threading
from starlette.responses import JSONResponse
from .serve import Store, Invalid, digest

class CommunityOwner:
    def __init__(self, directory, *, native=False, name=lambda: ''):
        self.directory=directory
        self.name=name
        self.named='我'
        self.native=native
        self.guard=threading.Lock()
        self.store=None
        self.namespace=secrets.token_urlsafe(32)

    def dispatch(self, tab, body):
        if self.store is None:
            with self.guard:
                if self.store is None:
                    self.directory.mkdir(mode=0o700,parents=True,exist_ok=True)
                    s=Store(self.directory/'community.sqlite3',self.native,desktop=True)
                    with s.tx() as db:
                        if not db.execute('SELECT 1 FROM users WHERE space IS NULL').fetchone():
                            startup=s.owner(db,True)
                            db.execute('DELETE FROM sessions WHERE hash=?',(digest(startup['token']),))
                    self.store=s
        name=self.name() or '我'
        if name!=self.named:
            with self.guard:
                self.follow(name)
        return self.store.api(self.namespace+tab, body, local_owner=True)

    def follow(self, name):
        """The name from Agent Hub's settings is also used here, unless the owner picked another one for this space."""
        with self.store.tx() as db:
            row=db.execute('SELECT id,name FROM users WHERE space IS NULL').fetchone()
            if row and row['name']==self.named and not db.execute(
                    'SELECT 1 FROM users WHERE name=? AND id<>?',(name,row['id'])).fetchone():
                db.execute('UPDATE users SET name=? WHERE id=?',(name,row['id']))
                for r in db.execute('SELECT doc FROM spaces s JOIN membership m ON s.id=m.sid WHERE m.person=?',(row['id'],)).fetchall():
                    self.store.save(db,json.loads(r[0]))
        self.named=name

    async def __call__(self, req):
        if (req.headers.get('origin')!='http://'+req.headers.get('host','')
                or req.headers.get('x-agent-hub')!='1' or req.headers.get('authorization')
                or req.headers.get('content-type','').split(';')[0]!='application/json'):
            return JSONResponse({'error':'denied'},403)
        raw=bytearray()
        async for part in req.stream():
            raw.extend(part)
            if len(raw)>1450000:
                return JSONResponse({'error':'limit'},413)
        try:
            tab=req.headers.get('x-community-window','')
            if not (12<=len(tab)<=64 and tab.isascii()):
                return JSONResponse({'error':'denied'},403)
            data=json.loads(raw)
            if not isinstance(data,dict):
                raise Invalid('invalid')
            result=await asyncio.to_thread(self.dispatch,tab,data)
            return JSONResponse(result)
        except Invalid as exc:
            return JSONResponse({'error':str(exc)},exc.status)
        except (ValueError,TypeError,KeyError,AttributeError,RecursionError,OverflowError):
            return JSONResponse({'error':'invalid'},400)
        except sqlite3.Error:
            return JSONResponse({'error':'busy'},503)

