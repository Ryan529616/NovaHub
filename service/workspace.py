"""Owner organization and message operations. Never send a message or launch an agent here."""
import json
import re
from hub import check, now, uid
import attachments

def initialize(db):
    db.executescript("""
    CREATE TABLE IF NOT EXISTS hub_marks(mid TEXT PRIMARY KEY REFERENCES messages(id) ON DELETE CASCADE,
      folder TEXT NOT NULL DEFAULT '', pinned INTEGER NOT NULL DEFAULT 0);
    CREATE TABLE IF NOT EXISTS hub_edits(mid TEXT PRIMARY KEY REFERENCES messages(id) ON DELETE CASCADE,
      edited INTEGER NOT NULL, deleted INTEGER NOT NULL);
    CREATE TABLE IF NOT EXISTS hub_prefs(room TEXT PRIMARY KEY REFERENCES rooms(id) ON DELETE CASCADE,
      mute INTEGER DEFAULT 0);
    CREATE TABLE IF NOT EXISTS hub_branches(room TEXT PRIMARY KEY REFERENCES rooms(id) ON DELETE CASCADE,
      origin TEXT REFERENCES rooms(id) ON DELETE SET NULL, anchor TEXT REFERENCES messages(id) ON DELETE SET NULL);
    CREATE TABLE IF NOT EXISTS hub_dismiss(mid TEXT REFERENCES messages(id) ON DELETE CASCADE,agent TEXT,state TEXT,
      PRIMARY KEY(mid,agent,state));
    CREATE TABLE IF NOT EXISTS hub_invite_times(link TEXT PRIMARY KEY, duration INTEGER NOT NULL);
    CREATE TRIGGER IF NOT EXISTS hub_unlink AFTER DELETE ON invite_links
      BEGIN DELETE FROM hub_invite_times WHERE link=OLD.id; END;
    CREATE INDEX IF NOT EXISTS hub_delivery_state ON deliveries(state);
    CREATE INDEX IF NOT EXISTS hub_parent ON messages(parent);
    """)

def visible(db,mid):
    check(isinstance(mid,str),"訊息識別碼有誤")
    m=db.execute("""SELECT m.*,r.kind,r.archived FROM messages m JOIN rooms r ON r.id=m.room
        WHERE m.id=? AND (m.shown=1 OR m.author='me') AND r.kind!='demo'
        AND NOT EXISTS(SELECT 1 FROM room_trash t WHERE t.room=m.room)""",(mid,)).fetchone()
    check(m is not None,"訊息已移除或尚未揭曉")
    return m

def fork(db,origin,new_room):
    check(type(origin)==dict and set(origin)=={'room','ids'} and isinstance(origin['room'],str),"請指定分支來源")
    ids=origin['ids']
    check(type(ids)==list and 1<=len(ids)<=12 and all(type(x)==str for x in ids) and len(set(ids))==len(ids),"請選 1 至 12 則訊息")
    rows=[visible(db,i) for i in ids]
    check(all(m['room']==origin['room'] for m in rows),"只能選同一室的訊息")
    db.execute("INSERT INTO hub_branches VALUES(?,?,?)",(new_room,origin['room'],ids[0]))
    text='\n\n'.join(m['body'] for m in sorted(rows,key=lambda m:m['seq']))
    check(len(text)<=32000,"這組引用超過 32,000 字，請減少選取範圍")
    # Owner-only reference. No recipient/agent, no inherited audience or authority.
    db.execute("INSERT INTO messages(id,room,author,body,mode,ts,shown) VALUES(?,?,?,?,?,?,1)",
               (uid(),new_room,'me','分支參考資料\n'+text,'group',now()))

def queue(service):
    db=service.db
    items=[dict(kind='tool',**i) for i,f in service.center.pending.values() if not f.done()]
    for row in db.execute("""SELECT m.room,m.id mid,m.ts,d.agent,d.state FROM deliveries d
        JOIN messages m ON m.id=d.mid JOIN rooms r ON r.id=m.room
        WHERE r.archived=0 AND r.kind!='demo' AND d.state IN
        ('approval','dot_uncertain','dot_draft','dot_expired','failed','interrupted','native_uncertain','native_failed',
         'native_expired','native_unavailable','native_unconfirmed','channel_unavailable')
        AND NOT EXISTS(SELECT 1 FROM hub_dismiss q WHERE q.mid=d.mid AND q.agent=d.agent AND q.state=d.state)
        ORDER BY m.ts DESC"""):
        items.append(dict(row)|dict(kind='approve' if row['state']=='approval' else 'issue'))
    for row in db.execute("""SELECT m.id mid,m.room,m.author agent,m.ts FROM messages m
        JOIN rooms r ON m.room=r.id WHERE r.archived=0 AND r.kind='group' AND m.shown=1
        AND m.author IN ('dot','duet','muse','codex','claude','neon') AND m.parent IS NOT NULL
        AND EXISTS(SELECT 1 FROM audience a JOIN visitors v ON a.person=v.id WHERE a.mid=m.parent
          AND v.phase='joined' AND v.until>? AND NOT EXISTS(SELECT 1 FROM audience b WHERE b.mid=m.id AND b.person=v.id))
        AND NOT EXISTS(SELECT 1 FROM hub_dismiss q WHERE q.mid=m.id AND q.state='review')""",(now(),)):
        items.append(dict(row)|dict(kind='review',state='review'))
    return items

def decorate(service,result,rid):
    db=service.db
    result['inbox']=queue(service)
    result['health']={}
    for a in service.catalog():
        sent=db.execute("""SELECT max(m.ts) FROM messages m WHERE m.author=? AND m.parent IS NOT NULL AND m.mode!='channel'
          AND EXISTS(SELECT 1 FROM rooms r WHERE r.id=m.room AND r.kind!='demo' AND NOT r.archived)""",(a,)).fetchone()[0]
        open_rooms={'codex':service.sessions,'claude':service.claude_sessions,'neon':service.neon_sessions}.get(a,{})
        result['health'][a]=dict(last=sent,sessions=list(open_rooms),jobs=[dict(room=x,mid=y) for (x,y,z),t in service.jobs.items() if z==a and not t.done()])
    result['outbox']=[dict(x) for x in db.execute("""SELECT m.room,m.id mid,d.agent,d.state,m.ts FROM deliveries d
      JOIN messages m ON d.mid=m.id JOIN rooms r ON r.id=m.room WHERE NOT r.archived AND r.kind!='demo' AND d.state IN
      ('dot_queue','dot_preparing','dot_sending','dot_waiting','dot_read','preparing','native_queue','native_preparing','native_sending','native_waiting','native_read')
      ORDER BY m.ts DESC LIMIT 80""")]
    result['storage']=db.execute("SELECT coalesce(sum(size),0) FROM attachments").fetchone()[0]
    result['chatCount']=db.execute("SELECT count(*) FROM messages").fetchone()[0]
    result['dbBytes']=db.execute("SELECT page_count*page_size FROM pragma_page_count(), pragma_page_size()").fetchone()[0]
    for room in result['rooms']:
        room['mute']=(db.execute("SELECT mute FROM hub_prefs WHERE room=?",(room['id'],)).fetchone() or [0])[0]
        if room['mute']==-2:
            room['notifyUnread']=sum(service.hub.settings.mentioned(m[0]) for m in db.execute("""SELECT body FROM messages
                  WHERE room=? AND seq>? AND author!='me' AND coalesce(source,'') NOT GLOB 'native-old:*'""",(room['id'],room['seen'])))
        elif room['mute']==-1 or room['mute']>now():room['notifyUnread']=0
        origin=db.execute("SELECT origin,anchor FROM hub_branches WHERE room=?",(room['id'],)).fetchone()
        if origin and any(r['id']==origin[0] for r in result['rooms']):room['branch']=dict(origin)
    annotate(db,result['messages'])

def annotate(db,items,guest=False):
    if not items:return
    index={m['id']:m for m in items}
    ids=tuple(index)
    sql=" WHERE mid IN ("+','.join('?' for _ in ids)+")"
    for x in db.execute('SELECT * FROM hub_edits'+sql,ids):
        index[x['mid']].update(edited=x['edited'],deleted=bool(x['deleted']))
    if not guest:
        for x in db.execute('SELECT * FROM hub_marks'+sql,ids):
            index[x['mid']].update(folder=x['folder'],pinned=bool(x['pinned']))

def mutate(service,d,person=None):
    db=service.db
    op=d['action']
    if op=='notify' and not person:
        delay=d.get('minutes')
        check(type(delay)==int and delay in (0,60,480,1440,-1,-2),"無效的靜音設定")
        rid=d.get('room')
        check(type(rid)==str and service.hub.room(rid)['kind']!='demo',"無法設定")
        with db:db.execute('INSERT OR REPLACE INTO hub_prefs VALUES(?,?)',(rid,delay if delay<=0 else now()+60000*delay))
        return {}
    m=visible(db,d.get('id'));mid=m['id']
    check(m['room']==(person['room'] if person else d.get('room')),"訊息不在這個房間")
    if op=='mark' and not person:
        folder=d.get('folder','');pinned=d.get('pinned',False)
        check(type(pinned)==bool and type(folder)==str and len(folder)<=36,"請使用 36 字內的資料夾名稱")
        with db:
            if folder.strip() or pinned:db.execute('INSERT OR REPLACE INTO hub_marks VALUES(?,?,?)',(mid,folder.strip(),pinned))
            else:db.execute('DELETE FROM hub_marks WHERE mid=?',(mid,))
        return {}
    if op=='dismiss' and not person:
        item=next((i for i in queue(service) if i['mid']==mid and i['agent']==d.get('agent') and
                   i['kind'] in ('issue','review') and i['state']==d.get('state')),None)
        check(item,"事項已更新")
        with db:db.execute('INSERT OR IGNORE INTO hub_dismiss VALUES(?,?,?)',(mid,item['agent'],item['state']))
        return {}
    check(op in ('amend','erase') and m['kind']=='group' and not m['archived'] and m['mode']=='group'
          and m['author']==(person['id'] if person else 'me') and m['shown'] and m['body']==d.get('original'),
          "限修改本人在此群組的原訊息，內容變動請重新確認")
    check(not db.execute("""SELECT 1 FROM deliveries WHERE mid=? UNION ALL SELECT 1 FROM attachments
        WHERE scope=? AND ref=? UNION ALL SELECT 1 FROM hub_edits WHERE mid=? AND deleted=1""",(mid,m['room'],mid,mid)).fetchone(),
        "已投遞、已刪除或有附件的訊息無法變更")
    body=d.get('body','')
    check(type(body)==str and (op=='erase' or 0<len(body.strip())<=(2000 if person else 8000))
          and not re.search(r'[\x00-\x08\x0b-\x1f\ud800-\udfff]',body),"內容無效或太長")
    check(op=='erase' or not re.search(r'[@＠](?:dot|duet|muse|codex|claude|neon)\b',body,re.I),"請另發訊息來提問 Agent")
    with db:
        db.execute("UPDATE messages SET body=? WHERE id=?",('〔訊息已刪除〕' if op=='erase' else body.strip(),mid))
        db.execute('INSERT OR REPLACE INTO hub_edits VALUES(?,?,?)',(mid,now(),op=='erase'))
        db.execute("UPDATE room_rules SET rev=rev+1 WHERE room=?",(m['room'],))
        if op=='erase':db.execute('DELETE FROM hub_marks WHERE mid=?',(mid,))
    return {}

def library(service,d):
    db=service.db
    kind=d.get('view')
    check(kind in ('saved','pinned','files','find','thread','compare'),"未知檢視")
    where=["(m.shown OR m.author='me')","r.kind!='demo'","t.room IS NULL"]
    args=[]
    def put(sql,*values):
        where.append(sql);args.extend(values)
    if kind=='saved':put("length(k.folder)>0")
    if kind=='pinned':put("k.pinned=1")
    if kind=='files' or d.get('files'):put('EXISTS(SELECT 1 FROM attachments f WHERE f.scope=m.room AND f.ref=m.id)')
    if d.get('room'):put("m.room=?",d['room'])
    if d.get('author'):put("m.author=?",d['author'])
    for key,op in [('from','>='),('until','<')]:
        if type(d.get(key))==int:put('m.ts'+op+'?',d[key])
    if d.get('q'):
        q=d['q'];check(type(q)==str and len(q)<=200,"查詢太長")
        put("""(instr(lower(m.body),lower(?))>0 OR instr(lower(r.name),lower(?))>0
          OR EXISTS(SELECT 1 FROM attachments f WHERE f.ref=m.id AND instr(lower(f.name),lower(?))>0))""",q,q,q)
    if kind in ('thread','compare'):
        m=visible(db,d.get('anchor'));check(m['room']==d.get('room'),"請選擇本房訊息")
        if kind=='compare':
            check(m['mode']=='blind' and m['author']=='me' and m['shown'],"請先揭曉這輪回答")
            put("m.parent=? AND m.mode='blind' AND m.author!='system'",m['id'])
        else:
            put("""m.id IN (WITH RECURSIVE chain(id) AS (VALUES(?) UNION SELECT x.id FROM messages x JOIN chain c ON x.parent=c.id) SELECT id FROM chain)""",m['id'])
    before=d.get('before')
    if type(before)==int:put('m.seq<?',before)
    rows=[dict(m) for m in db.execute("""SELECT m.id,m.body,m.room,m.seq,m.author,m.ts,m.parent,m.mode,m.shown,r.name,k.folder,k.pinned
      FROM messages m JOIN rooms r ON r.id=m.room LEFT JOIN room_trash t ON t.room=m.room
      LEFT JOIN hub_marks k ON k.mid=m.id WHERE """+' AND '.join(where)+" ORDER BY m.seq DESC LIMIT 81",args)]
    for row in rows[:80]:
        row['files']=attachments.listing(db,row['room'],row['id'])
        row['label']=service.names(row['room'],True).get(row['author'],row['author'])
    return dict(items=rows[:80],more=len(rows)>80)
