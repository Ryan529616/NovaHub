"""Persistent accounts and per-space authorization for the community database."""
import hashlib
import hmac
import re
import secrets
import sqlite3
import time
if __package__:
    from .spaces import check, field, uid, now, Invalid
else:
    from spaces import check, field, uid, now, Invalid

ROLES=('owner','admin','moderator','member','reader')
RIGHTS={
    'owner':{'manage','layout','post','moderate','invite','assist','roles','staff'},
    'admin':{'layout','post','moderate','invite','roles'},
    'moderator':{'post','moderate'},
    'member':{'post'},'reader':set(),
}
NEEDS={'invite':'invite','revoke':'invite','role':'roles','remove':'roles','channel':'layout',
       'layout':'layout','agent':'assist','permission':'manage','message':'post','react':'post','vote':'post',
       'pin':'moderate','addTask':'moderate','move':'moderate','poll':'moderate'}

def migrate(db):
    db.executescript("""
        CREATE TABLE IF NOT EXISTS profiles(person TEXT PRIMARY KEY, handle TEXT UNIQUE NOT NULL,
             salt BLOB NOT NULL, derived BLOB NOT NULL);
        CREATE TABLE IF NOT EXISTS membership(person TEXT, sid TEXT, role TEXT NOT NULL,
             PRIMARY KEY(person,sid));
        CREATE TABLE IF NOT EXISTS connections(a TEXT, b TEXT, requester TEXT, accepted INTEGER,
             PRIMARY KEY(a,b));
        CREATE TABLE IF NOT EXISTS dm(id INTEGER PRIMARY KEY, a TEXT, b TEXT, sender TEXT, body TEXT, ts INTEGER);
        CREATE INDEX IF NOT EXISTS chat_pair ON dm(a,b,id);
        CREATE TABLE IF NOT EXISTS login_limits(handle TEXT PRIMARY KEY, n INTEGER, since INTEGER);
    """)
    version=db.execute("PRAGMA user_version").fetchone()[0]
    check(version<=2,'version')
    if version<2:
        db.execute("INSERT OR IGNORE INTO membership SELECT u.id,s.id,'owner' FROM users u CROSS JOIN spaces s WHERE u.space IS NULL")
        db.execute("INSERT OR IGNORE INTO membership SELECT id,space,'member' FROM users WHERE space IS NOT NULL")
        db.execute("PRAGMA user_version=2")

def verify_handle(value):
    handle=field(value,32).lower()
    check(re.fullmatch('[a-z0-9][a-z0-9_.-]{2,31}',handle),'handle')
    return handle

def derive(password,salt):
    check(isinstance(password,str) and 10<=len(password)<=256,'passphrase')
    return hashlib.scrypt(password.encode(),salt=salt,n=16384,r=8,p=1,dklen=32,maxmem=64*1024*1024)

def register(db,who,data):
    handle=verify_handle(data.get('handle'))
    row=db.execute('SELECT * FROM profiles WHERE person=?',(who,)).fetchone()
    if row:
        check(row['handle']==handle and hmac.compare_digest(row['derived'],derive(data.get('current'),row['salt'])),'login')
        db.execute('DELETE FROM sessions WHERE person=?',(who,))
    salt=secrets.token_bytes(16)
    try:
        db.execute('INSERT INTO profiles VALUES(?,?,?,?) ON CONFLICT(person) DO UPDATE SET salt=excluded.salt,derived=excluded.derived',
                   (who,handle,salt,derive(data.get('password'),salt)))
    except sqlite3.IntegrityError:
        raise Invalid('taken')

def login(db,data):
    name=verify_handle(data.get('handle'))
    cap=db.execute('SELECT n,since FROM login_limits WHERE handle=?',(name,)).fetchone()
    if cap and now()-cap['since']>120000:
        db.execute('DELETE FROM login_limits WHERE handle=?',(name,))
        cap=None
    check(not cap or cap['n']<8,'slow',429)
    account=db.execute('SELECT * FROM profiles WHERE handle=?',(name,)).fetchone()
    value=derive(data.get('password'),account['salt'] if account else bytes(16))
    if not account or not hmac.compare_digest(account['derived'],value):
        if account:
            db.execute('INSERT INTO login_limits VALUES (?,1,?) ON CONFLICT(handle) DO UPDATE SET n=n+1',(name,now()))
            db.commit()
        raise Invalid('login',401)
    db.execute('DELETE FROM login_limits WHERE handle=?',(name,))
    return account['person']

def role(db,pid,sid):
    row=db.execute('SELECT role FROM membership WHERE person=? AND sid=?',(pid,sid)).fetchone()
    check(row,'denied',403)
    return row[0]

def manage(db,me,sid,data):
    target=data.get('person')
    old=role(db,target,sid)
    check(target!=me['id'] and old!='owner' and (me['owner'] or old!='admin'),'denied',403)
    if data['op']=='remove':
        db.execute('DELETE FROM membership WHERE person=? AND sid=?',(target,sid))
        if not db.execute('SELECT 1 FROM membership WHERE person=?',(target,)).fetchone():
            db.execute('DELETE FROM sessions WHERE person=?',(target,))
    else:
        new=data.get('role')
        check(new in ROLES[1:] and (me['owner'] or new!='admin'),'denied',403)
        db.execute('UPDATE membership SET role=? WHERE person=? AND sid=?',(new,target,sid))

def friends(db,who,d):
    op=d['op']
    check(who['handle'],'register',403)
    me=who['id']
    if op!='friends':
        other=db.execute('SELECT person FROM profiles WHERE handle=?',(verify_handle(d.get('handle')),)).fetchone()
        check(other and other[0]!=me,'friend')
        them=other[0]
        a,b=sorted([me,them])
        rec=db.execute('SELECT * FROM connections WHERE a=? AND b=?',(a,b)).fetchone()
        if op=='requestFriend':
            check(not rec,'already')
            db.execute('INSERT INTO connections VALUES (?,?,?,0)',(a,b,me))
        elif op=='acceptFriend':
            check(rec and rec['requester']==them and not rec['accepted'],'denied',403)
            db.execute('UPDATE connections SET accepted=1 WHERE a=? AND b=?',(a,b))
        elif op=='unfriend':
            db.execute('DELETE FROM connections WHERE a=? AND b=?',(a,b))
        elif op in ('direct','chat'):
            check(rec and rec['accepted'],'denied',403)
            if op=='direct':
                db.execute('INSERT INTO dm(a,b,sender,body,ts) VALUES (?,?,?,?,?)',(a,b,me,field(d.get('body'),2500),now()))
            rows=db.execute('SELECT id,sender,body,ts FROM dm WHERE a=? AND b=? ORDER BY id DESC LIMIT 150',(a,b)).fetchall()
            return dict(messages=[dict(r) for r in reversed(rows)])
        else:
            raise Invalid('invalid')
    rows=db.execute("""SELECT u.name,p.handle,c.accepted,c.requester FROM connections c
        JOIN users u ON u.id=CASE WHEN c.a=? THEN c.b ELSE c.a END JOIN profiles p ON p.person=u.id
        WHERE c.a=? OR c.b=? ORDER BY u.name""",(me,me,me))
    return dict(friends=[dict(name=r['name'],handle=r['handle'],
        state='friend' if r['accepted'] else 'sent' if r['requester']==me else 'incoming') for r in rows])
