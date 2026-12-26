"""Private, operator-only client of the original Agent Hub owner API.

No free-form HTTP proxy. Every write is constructed and held here until the
same browser session confirms the action once. No transcript is auto-posted.
"""
import json
import secrets
import time
import urllib.parse
import urllib.request
import urllib.error
import threading
if __package__:
    from settings import PORT
    from .spaces import Invalid, check, choice, field, find
    from .providers import NoRedirect
else:
    PORT=8780
    from spaces import Invalid, check, choice, field, find
    from providers import NoRedirect

NATIVE=f'http://127.0.0.1:{PORT}'
LABELS={'codex':'Codex','claude':'Claude Code','neon':'Neon','dot':'Dot','duet':'Duet','muse':'Muse'}

def subset(row,*keys):
    return {k:row[k] for k in keys if k in row}

def picks(items,available,min_count=1):
    check(isinstance(items,list) and min_count<=len(items)<=len(available)
          and all(k in available for k in items) and len(set(items))==len(items))
    return items

class OriginalHub:
    def __init__(self):
        self.pending={}
        self.lock=threading.Lock()

    def http(self,path,data=None,**query):
        url=NATIVE+'/hub/'+path
        if query:
            url+='?'+urllib.parse.urlencode(query)
        headers={'X-Agent-Hub':'1','Origin':NATIVE,'Content-Type':'application/json'}
        req=urllib.request.Request(url,None if data is None else json.dumps(data,ensure_ascii=False).encode(),headers)
        try:
            opener=urllib.request.build_opener(urllib.request.ProxyHandler({}),NoRedirect)
            with opener.open(req,timeout=20 if data is not None else 8) as res:
                return json.loads(res.read(16*1024*1024))
        except urllib.error.HTTPError:
            raise Invalid('hubRejected',409)
        except (OSError,ValueError):
            raise Invalid('hubUnknown' if data else 'hubOffline',502)

    def catalog(self):
        info=self.http('state',room='community-catalog')
        check('catalog' in info and 'rooms' in info,'hubOffline',503)
        rooms=[]
        for r in info['rooms']:
            if r.get('archived') or r.get('kind') not in ('group','channel','dm'):
                continue
            item=subset(r,'id','name','kind','members','rev','participation','roundLimit','unread','lastSeq')
            item['guests']=len(r.get('visitors',[]))
            item['access']=r.get('policy',{})
            rooms.append(item)
        names={k:info['catalog'][k]['name'] for k in LABELS if k in info['catalog']}
        return dict(agents=names,rooms=rooms)

    def api(self,session,d):
        op=d['op']
        if op=='hubCommit':
            with self.lock:
                ticket=self.pending.pop((session,field(d.get('ticket'),128)),None)
            check(ticket and ticket[0]>time.monotonic(),'expired',409)
            _,path,payload=ticket
            r=self.http(path,payload)
            return dict(ok=True,room=r.get('channel') or payload.get('room') or r.get('id'),
                        receipt=r.get('post_id') or payload.get('id') or r.get('id'),
                        notified=r.get('notified',[]))
        if op=='hubCatalog':
            return self.catalog()
        if op=='hubRoom':
            rid=field(d.get('room'),96)
            info=self.http('state',room=rid)
            r=find(info['rooms'],rid)
            check(r['kind'] in ('group','channel','dm') and not r['archived'],'denied',403)
            names=info.get('names',{})
            messages=[]
            for m in info['messages']:
                if m.get('body') is None or m.get('room')!=rid:
                    continue
                item=subset(m,'id','ts','body','author','status','discussion','parent')
                item['name']=names.get(m['author'],LABELS.get(m['author'],'我' if m['author']=='me' else m['author']))
                messages.append(item)
            return dict(messages=messages,more=info.get('more',False))
        check(op=='hubPrepare')
        path,payload,review=self.prepare(d)
        key=secrets.token_urlsafe(24)
        stamp=time.monotonic()
        with self.lock:
            self.pending={k:v for k,v in self.pending.items() if v[0]>stamp}
            check(len(self.pending)<64,'limit')
            self.pending[(session,key)]=(stamp+120,path,payload)
        return dict(ticket=key,review=review)

    def prepare(self,d):
        catalog=self.catalog()
        kind=d.get('action')
        nonce=secrets.token_hex(16)
        if kind=='group':
            name=field(d.get('name'))
            agents=picks(d.get('agents'),catalog['agents'])
            return 'class',dict(action='edit',name=name,policy={a:[] for a in agents},preset='custom'),dict(
                kind=kind,name=name,agents=agents)
        if kind=='channel':
            name=field(d.get('name'))
            cap=choice(d.get('rounds'),[2,3,4,5])
            return 'channels',dict(action='create',name=name,participation='mention',roundLimit=cap),dict(
                kind=kind,name=name,agents=['dot','duet','muse'],rounds=cap)
        if kind=='post':
            room=find(catalog['rooms'],d.get('room'))
            if room['kind']=='dm':
                check(room['id'] in ('dot','duet','muse') and room['members']==[room['id']],'denied',403)
                body=field(d.get('text'),5000)
                return 'send',dict(room=room['id'],id=nonce,body=body),dict(kind=kind,name=room['name'],agents=room['members'],text=body)
            agents=picks(d.get('agents'),room['members'])
            check(all(k in catalog['agents'] for k in agents))
            body=field(d.get('text'),5000)
            # The only active mentions are the chips selected by the operator.
            body=body.replace('@','﹫').replace('＠','﹫')
            body=' '.join('@'+a for a in agents)+' '+body
            review=dict(kind=kind,name=room['name'],agents=agents,text=body,access=room['access'],guests=room['guests'])
            if room['kind']=='group':
                return 'class',dict(action='send',body=body,mode='group',rev=room['rev'],room=room['id'],id=nonce),review
            mode=room['participation']
            check(mode!='passive','passive')
            if mode=='all':
                review['agents']=room['members']
            review['rounds']=room['roundLimit'] if len(review['agents'])>1 else 1
            return 'channels',dict(action='post',id=nonce,text=body,room=room['id'],members=room['members'],
                                   participation=mode,roundLimit=room['roundLimit']),review
        raise Invalid('invalid')
