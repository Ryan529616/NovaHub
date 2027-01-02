"""Server-side connection profiles. Only a site operator can edit connection destinations."""
import os
import json
import urllib.request
import urllib.parse
if __package__:
    from .spaces import field, check, uid, Invalid
else:
    from spaces import field, check, uid, Invalid

DEFAULTS={
 'openai':('OpenAI','https://api.openai.com/v1/chat/completions','chat'),
 'anthropic':('Anthropic','https://api.anthropic.com/v1/messages','messages'),
 'gemini':('Gemini','https://generativelanguage.googleapis.com/v1beta/openai/chat/completions','chat'),
 'ollama':('Ollama','http://127.0.0.1:11434/api/chat','ollama'),
 'lmstudio':('LM Studio','http://127.0.0.1:1234/v1/chat/completions','chat')
}
def endpoints():
    out=dict(DEFAULTS)
    for i,url in enumerate(os.getenv('COMMUNITY_ENDPOINTS','').split(',')):
        url=url.strip()
        if url:
            p=urllib.parse.urlsplit(url)
            check(p.hostname and not p.username and not p.password and not p.fragment and not p.query and
                  (p.scheme=='https' or (p.scheme=='http' and p.hostname in ('localhost','127.0.0.1','::1'))),'model')
            out['custom'+str(i)]=(p.hostname,url,'chat')
    return out

class NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self,*args):
        return None

def call(url,content=None,headers=None):
    headers=dict(headers or {})
    if content is not None:
        headers['Content-Type']='application/json'
    req=urllib.request.Request(url,None if content is None else json.dumps(content).encode(),headers)
    opener=urllib.request.build_opener(urllib.request.ProxyHandler({}),NoRedirect)
    with opener.open(req,timeout=45 if content is not None else 7) as r:
        return json.loads(r.read(1<<22))

class Provider:
    def __init__(self,row):
        self.profile=dict(row)
        self.name=row['model']
        self.label=row['name']
        self.key=row['secret']
        self.url=row['url']
        self.protocol=row['protocol']

    def headers(self):
        if self.protocol=='messages':
            return {'x-api-key':self.key,'anthropic-version':'2023-06-01'}
        return {'Authorization':'Bearer '+self.key} if self.key else {}

    def probe(self):
        url=self.url
        if self.protocol=='ollama':
            res=call(url.removesuffix('chat')+'tags')
            return [v.get('name') for v in res['models']][:100]
        check(url.endswith(('/chat/completions','/messages')),'model')
        res=call(url.removesuffix('/chat/completions').removesuffix('/messages')+'/models',headers=self.headers())
        return [v.get('id') for v in res['data']][:100]

    def complete(self,a,body):
        msgs=[dict(role='user',content=body)]
        payload=dict(model=self.name,messages=msgs)
        if self.protocol=='messages':
            payload.update(system=a['description'],max_tokens=4096)
        else:
            msgs.insert(0,dict(role='system',content=a['description']))
            if self.protocol=='ollama':
                payload['stream']=False
        result=call(self.url,payload,self.headers())
        if self.protocol=='messages':
            text='\n'.join(x['text'] for x in result['content'] if x.get('type')=='text')
        elif self.protocol=='ollama':
            text=result['message']['content']
        else:
            text=result['choices'][0]['message']['content']
        return field(text,16000)

def init(db):
    db.execute("""CREATE TABLE IF NOT EXISTS providers(id TEXT PRIMARY KEY, name TEXT, endpoint TEXT,
        url TEXT, protocol TEXT, model TEXT, secret TEXT, revision INTEGER)""")

def get(db,key):
    row=db.execute('SELECT * FROM providers WHERE id=?',(key,)).fetchone()
    check(row and any(url==row['url'] and protocol==row['protocol'] for _,url,protocol in endpoints().values()),'model')
    return Provider(row)

def listing(db):
    return [dict(id=r['id'],name=r['name'],endpoint=r['endpoint'],url=r['url'],model=r['model'],
                 protected=bool(r['secret']),revision=r['revision']) for r in db.execute('SELECT * FROM providers ORDER BY rowid')]

def manage(db,data):
    op=data['op']
    key=data.get('id')
    prev=db.execute('SELECT * FROM providers WHERE id=?',(key,)).fetchone() if key else None
    if op=='saveProvider':
        config=endpoints()
        endpoint=data.get('endpoint')
        check(endpoint in config,'model')
        _,url,protocol=config[endpoint]
        check(not key or prev,'missing')
        secret=data.get('secret') or ''
        if secret:
            check(isinstance(secret,str) and len(secret)<4096 and secret.isascii() and secret.isprintable(),'invalid')
        if prev:
            check(data.get('revision')==prev['revision'],'conflict',409)
            if not secret and url==prev['url'] and not data.get('clear'):
                secret=prev['secret']
        else:
            check(len(listing(db))<24,'limit')
        check(endpoint not in ('openai','anthropic','gemini') or secret,'secret')
        db.execute('INSERT OR REPLACE INTO providers VALUES(?,?,?,?,?,?,?,?)',
                   (key or uid(),field(data.get('name')),endpoint,url,protocol,field(data.get('model'),160),
                    secret,prev['revision']+1 if prev else 1))
    elif op=='deleteProvider':
        check(prev and data.get('revision')==prev['revision'],'conflict',409)
        for row in db.execute('SELECT doc FROM spaces'):
            check(not any(a.get('provider')==key for a in json.loads(row[0])['agents']),'inuse')
        db.execute('DELETE FROM providers WHERE id=?',(key,))
    elif op!='providers':
        raise Invalid('invalid')
    return dict(items=listing(db),endpoints=[dict(id=k,name=v[0],url=v[1]) for k,v in endpoints().items()])
