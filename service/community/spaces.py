"""Community data and offline agents. No dependency on private Hub identities."""
import re
import secrets
import time

def uid():
    return secrets.token_hex(8)

def now():
    return int(time.time() * 1000)

class Invalid(Exception):
    def __init__(self, reason, status=400):
        self.status = status
        super().__init__(reason)

def check(condition, reason="invalid", status=400):
    if not condition:
        raise Invalid(reason, status)

def field(value, limit=36):
    check(isinstance(value, str) and 0 < len(value.strip()) <= limit)
    return value.strip()

def choice(value, options):
    check(value in options)
    return value

def layout(data):
    check(isinstance(data, dict))
    panels = data.get('panels')
    check(isinstance(panels, list) and len(panels) <= 3)
    for v in panels:
        choice(v, ['pins','people','poll'])
    check(len(panels) == len(set(panels)))
    extra={}
    if 'canvas' in data:
        grid=data['canvas']
        check(isinstance(grid,list) and 1<=len(grid)<=8)
        seen=set()
        occupied=set()
        for item in grid:
            check(isinstance(item,dict) and set(item)=={'key','x','y','w','h'})
            kind=choice(item['key'],['stream','tasks','people','pins','poll','agents','hub','friends'])
            check(kind not in seen)
            seen.add(kind)
            x,y,w,h=[item[k] for k in ('x','y','w','h')]
            check(all(type(q) is int for q in (x,y,w,h)))
            check(0<=x and 0<=y and w>=(4 if kind in ('stream','tasks') else 2) and h>=(4 if kind=='stream' else 2)
                  and x+w<=12 and y+h<=96)
            cells={(a,b) for a in range(x,x+w) for b in range(y,y+h)}
            check(not occupied.intersection(cells))
            occupied.update(cells)
        extra['canvas']=grid
    return dict(**extra,view=choice(data.get('view'), ['chat','board','feed']),
                color=choice(data.get('color'), ['iris','sea','sun','rose','blue','grape']),
                side=choice(data.get('side'), ['right','left']), panels=panels,
                compact=bool(data.get('compact', False)))

PRESETS = {
    'chat': ('iris',['pins','poll','people']),
    'board': ('sea',['people','pins','poll']),
    'feed': ('sun',['poll','people','pins']),
}

def agent(name, icon, behavior, description):
    return dict(id=uid(),name=name,icon=icon,behavior=behavior,description=description)

def note(author, body, *, parent=None, image='', kind='', age=0, pinned=False):
    return dict(id=uid(), author=author, body=body, image=image, kind=kind,
                time=now()-age*60000, parent=parent, pinned=pinned, reactions={})

def channel(name):
    return dict(id=uid(),name=name,messages=[],tasks=[],poll=None)

def poll(title, opts):
    return dict(id=uid(), title=title, options=opts, votes={})

def task(body, state=0):
    return dict(id=uid(), body=body, state=state)

def space(name, view, owner, sample=False):
    color, panels = PRESETS[view]
    space_id = uid()
    names = {'chat':['設計交流','靈感收藏','日常閒聊'],
             'board':['研究進度','論文筆記','實驗紀錄'],
             'feed':['旅行手記','攝影分享','路線規劃']}[view] if sample else ['大廳']
    rooms = [channel(n) for n in names]
    agents = [agent('Nova','nova','brief','整理重點與最近的討論'),
              agent('Pixel','pixel','color','從插畫挑出一組配色'),
              agent('Echo','echo','todo','彙整任務與投票進度')]
    s = dict(id=space_id, name=name, icon=view, layout=dict(view=view,color=color,panels=panels,side='right',compact=False),
             channels=rooms, agents=agents, examples=[], guestAgents=False, rev=1)
    if not sample:
        return s
    s['examples'] = [dict(id='mila',name='Mia Chen',icon='mia'),dict(id='kai',name='Kai Lin',icon='kai')]
    c = rooms[0]
    if view=='chat':
        c['messages'] = [
            note('mila','這次的社群封面想走太空旅行的感覺，試著畫了一版！大家覺得呢？',image='orbit',age=18),
            note('kai','很喜歡遠方那顆星球。@Pixel 幫我們抓一下主色調？',age=15),
            note(agents[1]['id'],'我挑了這五個顏色。深紫色適合做背景，珊瑚橘可以留給重要的按鈕。',kind='orbit',age=14),
            note('mila','那就先用這組做一版。我也開了投票，大家來幫封面取個名字吧！',age=9)]
        c['messages'][0]['reactions']={'💜':['mila','kai'],'🔥':['kai']}
        c['messages'][2]['reactions']={'🙌':['mila']}
        c['messages'][0]['pinned']=True
        c['poll']=poll('這張封面要叫什麼？',['星際漫遊','日落軌道','宇宙邊境'])
        c['poll']['votes']={'mila':0,'kai':1}
        c['tasks']=[task('畫出封面草稿',2),task('選定社群封面的名字',1),task('設計手機版裁切')]
        rooms[1]['messages']=[note('kai','把這片湖也收進靈感板，下次來試試冷色調。',image='lake',age=27)]
        rooms[2]['messages']=[note('mila','週末想去拍流星雨，有人也在看天氣嗎？',age=3)]
    elif view=='board':
        c['tasks']=[task('收集推論加速相關論文',2),task('對齊不同論文的實驗條件',1),task('標註未公開的基準數據',1),task('整理組會簡報'),task('確認下一輪實驗參數')]
        c['messages']=[note('kai','先統一 batch size 和模型版本，再比較延遲。',age=22,pinned=True),
                       note('mila','我會把表格裡缺少的測試條件標出來。',age=10)]
        c['poll']=poll('下週讀書會主題',['記憶體頻寬','低位元量化','推論延遲'])
    else:
        c['messages']=[note('mila','越過最後一個山頭，天光剛好落在湖面。',image='lake',age=46,pinned=True),
                       note('kai','上次露營拍到的星空，畫成了另一顆星球的黃昏。',image='orbit',age=21)]
        c['poll']=poll('下次去哪裡？',['山林','海邊','小鎮'])
    return s

def update_agent(s, data):
    check(isinstance(data, dict))
    name=field(data.get('name'),20)
    check(re.fullmatch(r'[\w-]+',name) and name.lower() not in ('all','codex','claude','neon','gemini','dot','duet','muse'),'name')
    check(not any(a['name'].casefold()==name.casefold() and a['id']!=data.get('id') for a in s['agents']),'name')
    icon=choice(data.get('icon'),['nova','pixel','echo'])
    behavior=choice(data.get('behavior'),['brief','color','todo','model'])
    a=agent(name,icon,behavior,field(data.get('description'),320))
    if behavior=='model' and data.get('provider'):
        a['provider']=field(data.get('provider'),36)
    if data.get('id'):
        old=find(s['agents'],data['id'])
        a['id']=old['id']
        old.clear()
        old.update(a)
    else:
        check(len(s['agents'])<12,'limit')
        s['agents'].append(a)

def find(rows, key):
    row=next((r for r in rows if r['id']==key),None)
    check(row is not None, 'missing',404)
    return row

def mentioned(s, body):
    matches={v.casefold() for v in re.findall(r'(?<![\w@])[@＠]([\w-]+)',body)}
    return [a for a in s['agents'] if a['name'].casefold() in matches or
            ('all' in matches and a['behavior']!='model')]

def offline(c, a, lang):
    en=lang=='en'
    if a['behavior']=='color':
        image=next((m['image'] for m in reversed(c['messages']) if m['image']),'')
        if not image:
            return ('Share an illustration with the + button to get its palette.' if en else '用輸入框旁的加號分享一幅插畫，我就能列出它的配色。'),''
        if isinstance(image,dict):
            return ('Here are the sampled colors of the last photo. Select to copy.' if en else
                    '我從最近一張照片取樣了這些顏色。點選色票就能複製。'),image['palette']
        return ('Here are the colors from the latest illustration. Select to copy.' if en else
                '這是最近一張插畫的配色，點色票就能複製色碼。'),image
    if a['behavior']=='todo':
        items=[t['body'] for t in c['tasks'] if t['state']!=2]
        answer=('Open tasks' if en else '待完成的任務') + ' · ' + str(len(items))
        for item in items[:6]:
            answer+='\n• '+item
        p=c['poll']
        if p:
            votes=list(p['votes'].values())
            answer+='\n'+p['title']+'  '+' / '.join(f"{opt} {votes.count(i)}" for i,opt in enumerate(p['options']))
        return answer,''
    rows=[m for m in c['messages'][:-1] if m['body'] and not m.get('bot')][-4:]
    if not rows:
        return ('No earlier messages yet. Mention me again after a few posts.' if en else '這個頻道還沒有先前的發言，等大家聊一會兒再叫我吧。'),''
    return ('Recent highlights' if en else '最近的討論摘錄')+'\n'+'\n'.join('• '+m['body'][:120] for m in rows),''

def change(s, user, data, configured):
    """Mutate only the authenticated space. Model input is the current @message alone."""
    op=data['op']
    owner=user['owner']
    person=user['id']
    if op not in ('message','react','vote'):
        check(owner or user.get('role') in ('admin','moderator'),'denied',403)
    if op=='layout':
        check(data.get('base')==s['layout'],'conflict',409)
        s['layout']=layout(data.get('layout'))
        s['name']=field(data.get('name'),28)
        return
    if op=='agent':
        if data.get('agent',{}).get('behavior')=='model':
            check(configured,'model')
        update_agent(s,data['agent'])
        return
    if op=='permission':
        s['guestAgents']=data.get('enabled') is True
        return
    if op=='channel':
        name=field(data.get('name'),24)
        check(len(s['channels'])<30 and not any(r['name']==name for r in s['channels']),'name')
        s['channels'].append(channel(name))
        return
    c=find(s['channels'],data.get('channel'))
    if op=='message':
        image=data.get('_media') or choice(data.get('image',''),['','orbit','lake'])
        body=field(data.get('body'),2500) if not image or data.get('body') else ''
        parent=data.get('parent') or None
        if parent:
            find(c['messages'],parent)
        targets=mentioned(s,body)
        if not owner and targets:
            check(s['guestAgents'] and all(a['behavior']!='model' for a in targets),'denied',403)
        remote=[a for a in targets if a['behavior']=='model']
        if remote:
            check(owner and configured and len(remote)==1 and data.get('confirm')==remote[0]['id'],'model',403)
        check(len(c['messages'])+len(targets)<3000,'limit')
        msg=note(person,body,parent=parent,image=image)
        c['messages'].append(msg)
        answers=[(a,offline(c,a,data.get('lang'))) for a in targets if a['behavior']!='model']
        for a,(reply,kind) in answers:
            c['messages'].append(dict(note(a['id'],reply,kind=kind,parent=msg['id']),bot=True))
        if remote:
            return remote[0], body, c['id'], msg['id']
    elif op in ('pin','react'):
        m=find(c['messages'],data.get('message'))
        if op=='pin':
            m['pinned']=not m['pinned']
        else:
            emoji=choice(data.get('emoji'),['💜','🔥','🙌','👍','😂','✨'])
            ids=m['reactions'].setdefault(emoji,[])
            if person in ids:
                ids.remove(person)
            else:
                ids.append(person)
            if not ids:
                del m['reactions'][emoji]
    elif op=='poll':
        opts=data.get('options')
        check(isinstance(opts,list) and 2<=len(opts)<=5)
        opts=[field(opt,32) for opt in opts]
        check(len(set(opts))==len(opts),'name')
        c['poll']=poll(field(data.get('title'),72), opts)
    elif op=='vote':
        p=c['poll']
        check(p and p['id']==data.get('poll'),'conflict',409)
        number=data.get('index')
        check(type(number) is int and 0<=number<len(p['options']))
        if p['votes'].get(person)==number:
            p['votes'].pop(person)
        else:
            p['votes'][person]=number
    elif op=='addTask':
        check(len(c['tasks'])<120,'limit')
        c['tasks'].append(task(field(data.get('text'),110)))
    elif op=='move':
        t=find(c['tasks'],data.get('task'))
        t['state']=choice(data.get('state'),[0,1,2])
    else:
        raise Invalid('invalid')
