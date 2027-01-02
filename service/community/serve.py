"""Run NovaHub Community on loopback. Uses Python 3.11+ and compiled Vue assets."""
import argparse
import base64
import re
import contextlib
import hashlib
import json
import mimetypes
import os
import secrets
import sqlite3
import sys
import time
import urllib.request
import webbrowser
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
from urllib.parse import urlsplit
if __package__:
    from . import social
    from . import providers
    from .native import OriginalHub
    from .spaces import Invalid, check, change, field, find, uid, space, note, layout, now
else:
    import social
    import providers
    from native import OriginalHub
    from spaces import Invalid, check, change, field, find, uid, space, note, layout, now

ROOT=Path(__file__).resolve().parent

def digest(raw):
    return hashlib.sha256(raw.encode()).hexdigest()

def encode(data):
    return json.dumps(data,ensure_ascii=False,separators=(',',':'))

class Model:
    """Owner-configured Chat Completions endpoint. No redirects, history or tools."""
    def __init__(self):
        self.url=os.environ.get('COMMUNITY_CHAT_URL','')
        self.name=os.environ.get('COMMUNITY_MODEL','')
        self.key=os.environ.get('COMMUNITY_API_KEY','')
        if self.url:
            u=urlsplit(self.url)
            check((u.scheme=='https' or (u.scheme=='http' and u.hostname in ('127.0.0.1','localhost','::1')))
                  and u.hostname and not u.username and not u.password and self.name,'model')
    def complete(self,a,body):
        payload=dict(model=self.name,messages=[dict(role='system',content=a['description']),dict(role='user',content=body)])
        headers={'Content-Type':'application/json'}
        if self.key:
            headers['Authorization']='Bearer '+self.key
        request=urllib.request.Request(self.url,encode(payload).encode(),headers)
        class NoRedirect(urllib.request.HTTPRedirectHandler):
            def redirect_request(self,*args):
                return None
        with urllib.request.build_opener(NoRedirect).open(request,timeout=40) as res:
            reply=json.loads(res.read(1024*1024))['choices'][0]['message']['content']
            return field(reply,16000)

class Store:
    def __init__(self,filename,hub=False,*,desktop=False):
        self.desktop=desktop
        self.native=OriginalHub() if hub else None
        self.filename=filename
        self.model=Model()
        with self.tx() as db:
            db.executescript("""
            CREATE TABLE IF NOT EXISTS media(id TEXT PRIMARY KEY, space TEXT NOT NULL, jpeg BLOB NOT NULL);
            CREATE TABLE IF NOT EXISTS spaces(id TEXT PRIMARY KEY, doc TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS users(id TEXT PRIMARY KEY, name TEXT NOT NULL, space TEXT);
            CREATE TABLE IF NOT EXISTS sessions(hash TEXT PRIMARY KEY, person TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS invites(hash TEXT PRIMARY KEY, space TEXT, expiry INTEGER NOT NULL);
            CREATE TABLE IF NOT EXISTS requests(person TEXT, nonce TEXT, PRIMARY KEY(person,nonce));
            """)
            social.migrate(db)
            providers.init(db)
            if self.desktop:
                db.execute('CREATE TABLE IF NOT EXISTS desktop_samples(sid TEXT PRIMARY KEY)')
                # Mark only seeded, unshared previews. Preserve all their source rows.
                for r in db.execute("""SELECT doc FROM spaces s WHERE s.id NOT IN (SELECT sid FROM desktop_samples)
                                      AND (SELECT COUNT(*) FROM membership m WHERE m.sid=s.id)=1
                                      AND NOT EXISTS(SELECT 1 FROM invites i WHERE i.space=s.id)""").fetchall():
                    info=json.loads(r[0])
                    if not info.get('examples') or info['rev']>2:continue
                    bots={a['id'] for a in info['examples']+info['agents']}
                    if all(m['author'] in bots for c in info['channels'] for m in c['messages']):
                        db.execute('INSERT OR IGNORE INTO desktop_samples VALUES (?)',(info['id'],))

    @contextlib.contextmanager
    def tx(self):
        with contextlib.closing(sqlite3.connect(self.filename,timeout=8)) as db:
            db.row_factory=sqlite3.Row
            with db:
                db.execute('BEGIN IMMEDIATE')
                yield db

    def session(self,db,pid):
        token=secrets.token_urlsafe(32)
        db.execute('INSERT INTO sessions VALUES (?,?)',(digest(token),pid))
        return dict(token=token)

    def owner(self,db,create=False):
        row=db.execute('SELECT * FROM users WHERE space IS NULL').fetchone()
        if row:
            check(not create,'claimed',403)
            return self.session(db,row['id'])
        pid=uid()
        db.execute('INSERT INTO users VALUES (?,?,NULL)',(pid,'我'))
        if self.desktop:
            self.new_home(db,pid)
            return self.session(db,pid)
        for name,view in [('Orbit Studio','chat'),('Research Lab','board'),('Daylight Club','feed')]:
            s=space(name,view,pid,True)
            db.execute('INSERT INTO spaces VALUES (?,?)',(s['id'],encode(s)))
            db.execute('INSERT INTO membership VALUES (?,?,?)',(pid,s['id'],'owner'))
        return self.session(db,pid)

    def new_home(self,db,pid):
        s=space('我的空間','chat',pid)
        s['agents']=[]
        db.execute('INSERT INTO spaces VALUES (?,?)',(s['id'],encode(s)))
        db.execute('INSERT INTO membership VALUES (?,?,?)',(pid,s['id'],'owner'))
        return s['id']

    def visible_spaces(self,db,pid):
        for r in db.execute('SELECT doc FROM spaces s JOIN membership m ON s.id=m.sid WHERE m.person=? ORDER BY m.rowid',(pid,)):
            info=json.loads(r[0])
            if self.desktop and db.execute('SELECT 1 FROM desktop_samples WHERE sid=?',(info['id'],)).fetchone():
                continue
            yield {k:info[k] for k in ('id','name','icon')}

    def save(self,db,s):
        s['rev']+=1
        db.execute('UPDATE spaces SET doc=? WHERE id=?',(encode(s),s['id']))

    def document(self,db,key):
        row=db.execute('SELECT doc FROM spaces WHERE id=?',(key,)).fetchone()
        check(row,'missing',404)
        return json.loads(row[0])

    def api(self,token,data,*,local_owner=False):
        check(isinstance(data,dict) and isinstance(data.get('op'),str))
        op=data['op']
        data.pop('_media',None)
        with self.tx() as db:
            if local_owner:
                check(op not in ('bootstrap','login','logout','join'),'denied',403)
            elif self.desktop:
                check(op!='bootstrap','denied',403)
            if op=='bootstrap':
                return self.owner(db,True)
            if op=='login':
                return self.session(db,social.login(db,data))
            row=db.execute("""SELECT u.*,p.handle FROM users u JOIN sessions t ON u.id=t.person
                LEFT JOIN profiles p ON p.person=u.id WHERE t.hash=?""",(digest(token),)).fetchone()
            if local_owner:
                row=db.execute("""SELECT u.*,p.handle FROM users u LEFT JOIN profiles p
                    ON p.person=u.id WHERE u.space IS NULL""").fetchone()
            if op=='join':
                invite=digest(field(data.get('code'),90))
                link=db.execute('SELECT space FROM invites WHERE hash=? AND expiry>?',(invite,now())).fetchone()
                check(link,'expired',403)
                s=self.document(db,link[0])
                if data.get('existing'):
                    pid=social.login(db,data)
                    user=db.execute('SELECT name FROM users WHERE id=?',(pid,)).fetchone()
                    name=user['name']
                else:
                    pid=uid()
                    name=field(data.get('name'),24)
                    db.execute('INSERT INTO users VALUES (?,?,?)',(pid,name,s['id']))
                    if data.get('handle') or data.get('password'):
                        social.register(db,pid,data)
                check(not db.execute('SELECT 1 FROM membership m JOIN users u ON u.id=m.person WHERE m.sid=? AND (u.name=? OR u.id=?)',
                                     (s['id'],name,pid)).fetchone(),'name')
                check(not any(name.casefold()==x['name'].casefold() for x in s['agents']+s['examples']),'name')
                db.execute('DELETE FROM invites WHERE hash=?',(invite,))
                db.execute('INSERT INTO membership VALUES (?,?,?)',(pid,s['id'],'member'))
                self.save(db,s)
                return dict(**self.session(db,pid),space=s['id'])
            check(row,'auth',401)
            pid=row['id']
            operator=row['space'] is None
            check(not self.desktop or local_owner or not operator,'denied',403)
            who=dict(id=pid,name=row['name'],operator=operator,handle=row['handle'])
            if op=='logout':
                check(bool(row['handle']),'register',403)
                db.execute('DELETE FROM sessions WHERE hash=?',(digest(token),))
                return {}
            if op=='register':
                social.register(db,pid,data)
                db.execute('DELETE FROM sessions WHERE hash=?',(digest(token),))
                for r in db.execute('SELECT doc FROM spaces s JOIN membership m ON s.id=m.sid WHERE m.person=?',(pid,)).fetchall():
                    self.save(db,json.loads(r[0]))
                return {} if local_owner else self.session(db,pid)
            if op in ('friends','requestFriend','acceptFriend','unfriend','direct','chat'):
                return social.friends(db,who,data)
            if op.startswith('hub'):
                check(operator and self.native,'denied',403)
                db.commit()
                return self.native.api(digest(token),data)
            if op in ('providers','saveProvider','deleteProvider','probeProvider'):
                check(operator,'denied',403)
                if op=='probeProvider':
                    target=providers.get(db,data.get('id'))
                    db.commit()
                    try:
                        return dict(models=target.probe())
                    except Exception:
                        raise Invalid('probe')
                return providers.manage(db,data)
            if op=='create':
                check(operator or who['handle'],'denied',403)
                check(db.execute('SELECT count(*) FROM membership WHERE person=? AND role=?',(pid,'owner')).fetchone()[0]<30,'limit')
                config=layout(data.get('layout'))
                s=space(field(data.get('name'),28),config['view'],pid)
                if self.desktop:s['agents']=[]
                s['layout']=config
                db.execute('INSERT INTO spaces VALUES (?,?)',(s['id'],encode(s)))
                db.execute('INSERT INTO membership VALUES (?,?,?)',(pid,s['id'],'owner'))
                return dict(space=s['id'])
            if op=='rename':
                name=field(data.get('name'),24)
                check(not db.execute("""SELECT 1 FROM users u JOIN membership m ON u.id=m.person JOIN membership n ON n.sid=m.sid
                          WHERE u.id<>? AND u.name=? AND n.person=?""",(pid,name,pid)).fetchone(),'name')
                db.execute('UPDATE users SET name=? WHERE id=?',(name,pid))
                for r in db.execute('SELECT doc FROM spaces s JOIN membership m ON s.id=m.sid WHERE m.person=?',(pid,)).fetchall():
                    self.save(db,json.loads(r[0]))
                return {}
            if self.desktop:
                first=db.execute('SELECT sid FROM membership WHERE person=? AND sid NOT IN (SELECT sid FROM desktop_samples) ORDER BY rowid LIMIT 1',(pid,)).fetchone()
                if not first and operator and op=='sync':
                    first=(self.new_home(db,pid),)
                if data.get('space'):
                    check(not db.execute('SELECT 1 FROM desktop_samples WHERE sid=?',(data['space'],)).fetchone(),'denied',403)
            else:
                first=db.execute('SELECT sid FROM membership WHERE person=? ORDER BY rowid LIMIT 1',(pid,)).fetchone()
            if not first and op=='sync':
                return dict(user=who,spaces=[],space=None,people=[])
            key=data.get('space') or (first and first[0])
            role=social.role(db,pid,key)
            owner=role=='owner'
            who.update(role=role,owner=owner)
            if op in social.NEEDS:
                check(social.NEEDS[op] in social.RIGHTS[role],'denied',403)
            s=self.document(db,key)
            if op=='media':
                img=db.execute('SELECT jpeg FROM media WHERE id=? AND space=?',(data.get('id'),key)).fetchone()
                check(img,'missing',404)
                return dict(jpeg=base64.b64encode(img[0]).decode('ascii'))
            if op=='sync':
                if data.get('rev')==s['rev']:
                    return dict(unchanged=True)
                spaces=list(self.visible_spaces(db,pid))
                people=[dict(id=r['id'],name=r['name'],owner=r['role']=='owner',role=r['role'],handle=r['handle'],
                             icon='owner' if r['space'] is None else 'guest')
                        for r in db.execute("""SELECT u.id,u.name,u.space,m.role,p.handle FROM users u JOIN membership m ON m.person=u.id
                              LEFT JOIN profiles p ON p.person=u.id WHERE m.sid=? ORDER BY m.rowid""",(key,))]
                for c in s['channels']:
                    p=c['poll']
                    if p:
                        votes=p.pop('votes')
                        p.update(mine=votes.get(who['id']),counts=[list(votes.values()).count(i) for i in range(len(p['options']))])
                return dict(user=who,space=s,spaces=spaces,people=people,model=self.model.name if operator and self.model.url else '',
                            native=operator and self.native is not None,
                            providers=providers.listing(db) if operator else [])
            if op=='invite':
                raw=secrets.token_urlsafe(24)
                db.execute('DELETE FROM invites WHERE expiry<=?',(now(),))
                db.execute('INSERT INTO invites VALUES (?,?,?)',(digest(raw),key,now()+30*60000))
                return dict(code=raw)
            if op=='revoke':
                db.execute('DELETE FROM invites WHERE space=?',(key,))
                return {}
            if op in ('role','remove'):
                social.manage(db,who,key,data)
                self.save(db,s)
                return {}
            if op=='agent' and data.get('agent',{}).get('behavior')=='model':
                check(operator,'denied',403)
                if data['agent'].get('provider'):
                    providers.get(db,data['agent']['provider'])
                else:
                    check(self.model.url,'model')
            if op=='message':
                nonce=field(data.get('nonce'),80)
                if not db.execute('INSERT OR IGNORE INTO requests VALUES (?,?)',(who['id'],nonce)).rowcount:
                    return dict(repeated=True)
                image=data.get('image')
                if isinstance(image,dict):
                    jpeg=base64.b64decode(field(image.get('jpeg'),1400000),validate=True)
                    palette=image.get('palette')
                    check(0<len(jpeg)<=1024*1024 and jpeg.startswith(b'\xff\xd8\xff') and jpeg.endswith(b'\xff\xd9'))
                    check(isinstance(palette,list) and 1<=len(palette)<=5 and
                          all(isinstance(v,str) and re.fullmatch(r'#[A-F0-9]{6}',v) for v in palette))
                    check(db.execute('SELECT COUNT(*) FROM media WHERE space=?',(key,)).fetchone()[0]<200,'limit')
                    data['_media']=dict(id=uid(),palette=palette)
                    db.execute('INSERT INTO media VALUES (?,?,?)',(data['_media']['id'],key,jpeg))
            pending=change(s,who,data,operator)
            if pending:
                check(operator,'denied',403)
                agent=pending[0]
                target=providers.get(db,agent['provider']) if agent.get('provider') else self.model
                check(target.url,'model')
                if agent.get('provider'):
                    check(data.get('provider')==agent['provider'] and data.get('revision')==target.profile['revision']
                          and data.get('prompt')==agent['description'],'conflict',409)
            self.save(db,s)
            if op=='channel':
                return dict(channel=s['channels'][-1]['id'])
        if pending:
            agent,body,cid,mid=pending
            try:
                result=target.complete(agent,body)
            except Exception:
                return dict(error='model_failed')
            with self.tx() as db:
                s=self.document(db,key)
                c=find(s['channels'],cid)
                c['messages'].append(dict(note(agent['id'],result,parent=mid),bot=True))
                self.save(db,s)
        return {}

class Handler(BaseHTTPRequestHandler):
    def log_message(self,*_):
        pass
    def send_data(self,status,body,mime):
        self.send_response(status)
        self.send_header('Content-Type',mime)
        self.send_header('Content-Length',str(len(body)))
        self.send_header('Cache-Control','no-store')
        self.send_header('X-Content-Type-Options','nosniff')
        self.send_header('Referrer-Policy','no-referrer')
        self.send_header('Content-Security-Policy',"default-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; object-src 'none'; base-uri 'none'; frame-ancestors 'none'")
        self.end_headers()
        self.wfile.write(body)
    def send_json(self,status,data):
        self.send_data(status,encode(data).encode(),'application/json; charset=utf-8')
    def valid_host(self):
        if self.server.origin and self.server.origin=='https://'+self.headers.get('Host',''):
            return True
        return self.headers.get('Host') in [f'{h}:{self.server.server_port}' for h in ('127.0.0.1','localhost')]
    def do_GET(self):
        if not self.valid_host():
            return self.send_error(403)
        path=urlsplit(self.path).path
        if path=='/health':
            return self.send_json(200,dict(app='agent-hub-community'))
        root=self.server.assets
        file=(root/('index.html' if path=='/' else path.lstrip('/'))).resolve()
        if not file.is_relative_to(root) or not file.is_file():
            return self.send_error(404)
        mime={'.js':'text/javascript','.svg':'image/svg+xml','.css':'text/css'}.get(file.suffix) or mimetypes.guess_type(file.name)[0]
        content=file.read_bytes()
        if self.server.store.desktop and file.name=='index.html':
            content=content.replace(b'<html ',b'<html data-invitations-only="1" ',1)
        self.send_data(200,content,mime or 'application/octet-stream')
    def do_POST(self):
        try:
            check(self.path=='/api' and self.valid_host(),'denied',403)
            proxied=self.server.origin and self.server.origin=='https://'+self.headers['Host']
            expected=self.server.origin if proxied else 'http://'+self.headers['Host']
            check(self.headers.get('Origin')==expected,'denied',403)
            check(self.headers.get_content_type()=='application/json')
            size=int(self.headers.get('Content-Length','0'))
            check(0<size<=1450000)
            token=self.headers.get('Authorization','').removeprefix('Bearer ')
            data=json.loads(self.rfile.read(size))
            if proxied:
                check(isinstance(data,dict) and data.get('op')!='bootstrap','denied',403)
            result=self.server.store.api(token,data)
            self.send_json(200,result)
        except Invalid as err:
            self.send_json(err.status,dict(error=str(err)))
        except (ValueError,TypeError,KeyError,AttributeError,RecursionError,OverflowError):
            self.send_json(400,dict(error='invalid'))
        except sqlite3.Error:
            self.send_json(503,dict(error='busy'))

def run():
    parser=argparse.ArgumentParser()
    parser.add_argument('--db',type=Path,default=ROOT/'community.sqlite3')
    parser.add_argument('--assets',type=Path,default=ROOT.parent.parent/'web'/'community'/'dist')
    parser.add_argument('--port',type=int,default=18964)
    parser.add_argument('--open',action='store_true')
    parser.add_argument('--hub',action='store_true',help='Enable operator access to the original local Hub only')
    parser.add_argument('--desktop-invites',action='store_true',help='Serve local invite links alongside the desktop owner')
    parser.add_argument('--origin',help='Optional HTTPS origin of an operator-managed reverse proxy')
    parser.add_argument('--container',action='store_true',help='Publish only to a host loopback port in Compose')
    args=parser.parse_args()
    if not (args.assets/'index.html').is_file():
        sys.exit('Missing dist. Build with node web/community/build.mjs first.')
    listen='0.0.0.0' if args.container else '127.0.0.1'
    with ThreadingHTTPServer((listen,args.port),Handler) as server:
        server.assets=args.assets.resolve()
        server.origin=None
        if args.origin:
            u=urlsplit(args.origin)
            check(u.scheme=='https' and u.hostname and not u.username and not u.password and args.origin=='https://'+u.netloc)
            server.origin=args.origin
        check(not args.hub or (not args.container and not args.origin),'denied')
        check(not args.desktop_invites or not (args.hub or args.open or args.origin or args.container),'denied')
        server.store=Store(args.db,args.hub,desktop=args.desktop_invites)
        if args.hub and not args.open:
            with server.store.tx() as db:
                check(db.execute('SELECT 1 FROM users WHERE space IS NULL').fetchone(),'claimed')
        url=f'http://127.0.0.1:{server.server_port}/'
        print('NovaHub Community',url,flush=True)
        if args.open:
            with server.store.tx() as db:
                code=server.store.owner(db)['token']
            webbrowser.open(url+'#owner='+code)
        try:
            server.serve_forever()
        except KeyboardInterrupt:
            pass

if __name__=='__main__':
    run()
