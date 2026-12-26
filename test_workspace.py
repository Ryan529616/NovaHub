"""Local fixtures only. No production writes, external delivery or model usage."""
import asyncio, json, struct
import pytest
from test_room_trash import build,packet
from test_room_capabilities import create
from hub import uid,now
import attachments,workspace

def counts(r):
    state=r.hub.state('lounge');r.decorate(state,'lounge')
    unread=sum(i.get('notifyUnread',i['unread']) for i in state['rooms'] if i['kind']!='demo' and not i['archived'])
    return unread,sum(i['kind']!='issue' for i in state['inbox'])

def test_activity_race(tmp_path):
    async def run():
        h,r,rid,one,two,_=await create(tmp_path)
        v=r.auth(one)
        old=packet(r,'trashRooms',rid)
        await r.action(dict(action='send',rev=r.config(rid)['rev'],body="hello",id=uid()),v)
        with pytest.raises(ValueError,match="更新"):await r.action(old)
        assert r.auth(two) and not h.room(rid)['archived']
        with pytest.raises(ValueError):await r.action(dict(action="trashRooms",rooms=[dict(id=rid,rev=r.config(rid)['rev'])]))
        await r.close();h.close()
    asyncio.run(run())

def test_inbox_history_guest_paging(tmp_path):
    async def run():
        h,r,rid,one,two,other=await create(tmp_path)
        def packet_for(action,**d):return dict(action=action,room=rid,rev=r.config(rid)['rev'],**d)
        def owner():
            result=h.state(rid);r.decorate(result,rid);return result
        v=r.auth(one)
        mid=uid()
        await r.action(packet_for('send',id=mid,body="shared"))
        await r.action(dict(action='presence',read=[mid]),v)
        await r.action(dict(action='send',id=uid(),body='@Codex permission',requests={'codex':{'calc':True}},parent=mid,rev=r.config(rid)['rev']),v)
        with h.db:h.db.execute('UPDATE rooms SET seen=99999 WHERE id=?',(rid,))
        assert counts(r)==(0,1)
        assert owner()['inbox'][0]['kind']=='approve'
        assert r.guest_view(v)['messages'][1]['quote']['body']=='shared'
        for op in ['library','mark','notify','dismiss','purgeRoom']:
            with pytest.raises(PermissionError):await r.action(dict(action=op),v)
        with pytest.raises(ValueError):await r.action(dict(action='send',parent=mid,id=uid(),rev=r.config(r.auth(other)['room'])['rev'],body='quote'),r.auth(other))
        await r.action(dict(action='leave'),v)
        with pytest.raises(PermissionError):r.auth(one)
        assert counts(r)[1]==0
        v=r.auth(two)
        await r.action(dict(action='leave'),v)
        m=owner()['messages'][0]
        assert m['shared'] and not m['activeShared'] and len(m['readBy'])==1 and m['readTotal']==2
        link=await r.action(packet_for('invite',capacity=1,minutes=30,hours=8))
        token=link['link'].split('#')[1]
        guest=r.auth((await r.join(token,'Three'))['ticket'])
        assert not r.guest_view(guest)['messages']
        assert 7.9*3600000<r.db.execute("SELECT until FROM visitors WHERE id=?",(guest['id'],)).fetchone()[0]-now()<=8*3600000
        with pytest.raises(PermissionError):await r.join(token,'four')
        for j in range(201):await r.action(packet_for('send',id=uid(),body='hello '+str(j)))
        first=await r.action(dict(action='state',known={}),guest)
        assert first['more'] and len(first['messages'])==100
        assert await r.action(dict(action='state',since=first['version']),guest)=={'unchanged':True}
        second=await r.action(dict(action='state',before=first['messages'][0]['seq']),guest)
        third=await r.action(dict(action='state',before=second['messages'][0]['seq']),guest)
        assert len(second['messages'])==100 and [m['body'] for m in third['messages']]==['hello 0']
        await r.action(packet_for('send',id=uid(),body='one extra'))
        state=await r.action(dict(action='state',since=first['version'],known=first['versions']),guest)
        assert [m['body'] for m in state['messages']]==['one extra']
        await r.close();h.close()
    asyncio.run(run())

def test_private_chats_carry_their_last_line(tmp_path):
    h,r=build(tmp_path)
    def rooms():return {i['id']:i for i in h.state('lounge')['rooms']}
    assert rooms()['muse']['last'] is None
    q=uid()
    with r.db:
        h.insert(q,'muse','me','a question','dm')
        h.insert(uid(),'muse','muse','**answer** '+'x'*900,'dm',q)
    last=rooms()['muse']['last']
    assert last['author']=='muse' and last['body'].startswith('**answer**') and len(last['body'])==240
    assert set(last)=={'id','author','body','ts'}
    # A concealed answer never leaks through the navigation list, and only private chats carry text.
    with r.db:h.insert(uid(),'muse','muse','concealed','dm',q,False)
    assert rooms()['muse']['last']==last
    assert all('last' not in i for i in rooms().values() if i['kind']!='dm')
    h.close()

@pytest.mark.parametrize('state',['native_expired','native_failed','native_unavailable','native_unconfirmed',
    'dot_expired','dot_draft','channel_unavailable','failed','interrupted'])
def test_every_unsent_state_waits_for_attention(tmp_path,state):
    h,r=build(tmp_path)
    mid=uid()
    with r.db:
        h.insert(mid,'duet','me','not delivered','dm')
        h.db.execute("INSERT INTO deliveries VALUES(?,'duet','not delivered',NULL,?)",(mid,state))
    assert [(i['mid'],i['kind'],i['state']) for i in workspace.queue(r)]==[(mid,'issue',state)]
    h.close()

def test_message_library_branches_and_cleanup(tmp_path):
    async def run():
        h,r,rid,one,two,other=await create(tmp_path)
        def action(op,**kw):return r.action(dict(action=op,room=rid,rev=r.config(rid)['rev'],**kw))
        mid=uid()
        await action('send',id=mid,body="sample")
        await action('mark',id=mid,pinned=True,folder='lab')
        await action('amend',id=mid,original='sample',body='new')
        for view in ('saved','pinned','find'):
            assert (await action('library',view=view,q='new'))['items'][0]['folder']=='lab'
        with pytest.raises(ValueError):await action('amend',id=mid,original='sample',body='stale')
        child=await r.edit(dict(name='child',policy={'codex':[]},initialBlocks={'codex':['calc']},fork=dict(room=rid,ids=[mid])))
        c=child['id'];assert not r.active(c) and 'calc' in r.center.blocks(c)['codex']
        ch=h.state(c);r.decorate(ch,c)
        assert next(i for i in ch['rooms'] if i['id']==c)['branch']['anchor']==mid
        assert 'new' in ch['messages'][0]['body'] and not ch['messages'][0]['status']
        with pytest.raises(ValueError):await r.edit(dict(name='bad',policy={},fork=dict(room=c,ids=[mid])))
        await action('erase',id=mid,original='new')
        assert not (await action('library',view='saved'))['items']
        guest=r.auth(one)
        response=await r.action(dict(action='send',rev=r.config(rid)['rev'],body="guest note",id=uid()),guest)
        gid=response['messages'][-1]['id']
        with pytest.raises(ValueError):await r.action(dict(action='amend',id=gid,original='guest note',body='other',rev=r.config(rid)['rev']),r.auth(two))
        await r.action(dict(action='amend',id=gid,original='guest note',body='edit',rev=r.config(rid)['rev']),guest)
        assert r.guest_view(guest)['messages'][-1]['edited']
        await action('notify',minutes=-1)
        assert counts(r)[0]==0
        await action('notify',minutes=0)
        assert counts(r)[0]>0
        await r.action(packet(r,'trashRooms',rid))
        assert not (await action('library',view='find'))['items']
        await r.action(packet(r,'purgeRoom',rid))
        assert not r.db.execute("pragma foreign_key_check").fetchall()
        assert h.state(c)['messages']
        await r.close();h.close()
    asyncio.run(run())

def test_channel_acl_and_blind_comparison(tmp_path):
    async def run():
        h,r=build(tmp_path)
        ch=h.channels
        rid=ch.owner(dict(action='create',name='lab'))['id']
        data=dict(action='update',room=rid,name='lab2',members=['dot'],archived=False,lastSeq=0)
        ch.owner(data)
        assert ch.resolve(rid,'dot')
        with pytest.raises(ValueError):ch.resolve(rid,'muse')
        ch.owner({**data,'archived':True})
        with pytest.raises(ValueError):ch.resolve(rid,'dot')
        ch.owner(dict(action='remove',room=rid,lastSeq=0,confirm='lab2'))
        key=uid()
        h.post(dict(id=key,room='sandbox',body='@Dot private-demo'))
        assert not h.search('private-demo')
        mid=uid()
        with r.db:
            h.insert(mid,'lounge','me','Question','blind',shown=False)
            for a in ['codex','claude']:h.insert(uid(),'lounge',a,'Answer','blind',mid,False)
        query=dict(action='library',view='compare',room='lounge',anchor=mid)
        with pytest.raises(ValueError):await r.action(query)
        assert not (await r.action(dict(action='library',view='find',q='Answer')))['items']
        h.reveal(dict(id=mid))
        assert len((await r.action(query))['items'])==2
        assert len((await r.action({**query,'view':'thread'}))['items'])==3
        with r.db:r.db.execute("INSERT OR REPLACE INTO dot_direct_config VALUES(1,1)")
        with pytest.raises(ValueError,match='還沒連上'):h.post(dict(id=uid(),room='dot',body='offline'))
        assert not r.db.execute("select 1 from deliveries where state='dot_queue'").fetchone()
        await r.close();h.close()
    asyncio.run(run())

def test_pcm():
    raw=struct.pack('<4sI4s4sIHHIIHH4sIh',b'RIFF',38,b'WAVE',b'fmt ',16,1,1,16000,32000,2,16,b'data',2,0)
    assert attachments.parse([dict(name='note.wav',data=raw)],binary=True)[0].mime=='audio/wav'
    with pytest.raises(ValueError):attachments.parse([dict(name='note.wav',data=raw+b'0')],binary=True)
