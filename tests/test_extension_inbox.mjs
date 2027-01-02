import test from 'node:test'
import assert from 'node:assert/strict'
import {localThreads,channels,resolveLink,personTimeline,linkRequest} from '../web/extensionInbox.js'

import {makeDraft} from '../web/socialAssist.js'
import {socialTimeline} from '../web/socialDisplay.js'
import {searchMessages} from '../web/inboxSearch.js'
import {indexMessages} from '../web/dailyDesk.js'

const now=Date.now()
const row=(source,key,extra={})=>({source,key,title:'Fake',conversation:'same',at:now,preview:'private preview',direct:true,...extra})
const packet={agreed:true,sources:{instagram:'ready'},checks:{successes:{instagram:now}},items:[
  row('line','a'),row('line','b'),row('instagram','c',{igConfirmed:true}),row('instagram','d',{igConfirmed:true}),
  row('threads','ignored',{ignored:'manual'}),row('messenger','group',{direct:false})]}
test('imported conversations link by exact source and ID, never by name or message text',()=>{
  const saved=(key,mine,conversation='web-one')=>row('telegram',key,{mine,archivedWeb:true,conversation})
  const local=items=>localThreads({agreed:true,items},now)
  const a=saved('a',true),b=saved('b',false),other=saved('c',false,'web-two')
  const link=linkRequest(local([a])[0])
  assert.deepEqual(link,{source:'telegram',archive:'web-one'})
  assert.equal(resolveLink(link,local([other,{...a,source:'discord'}]),[]),null)
  const target=resolveLink(link,local([a,b,other]),[])
  assert.equal(target.verified,false)
  assert.deepEqual(target.messages.map(m=>m.id).sort(),['a','b'])
  const prompt=makeDraft([b,a],'reply',true,false)
  assert.doesNotMatch(prompt,/Fake|web-one|telegram/)
  assert.deepEqual(prompt.split('\n').slice(-2).map(s=>JSON.parse(s).direction),['outgoing','incoming'])
  assert.match(makeDraft([a],'reply',true,true),/"sender":"Me"/)
})

test('owner links are receipt-only and offline IG cannot extend a link',()=>{
  const local=localThreads(packet,now)
  assert.equal(local.length,2)
  const line=resolveLink({source:'line',keys:['a']},local,[])
  assert.equal(line.messages.length,1)
  assert.deepEqual(linkRequest(line),{source:'line',keys:['a']})
  const link={source:'instagram',keys:['c']}
  assert.equal(resolveLink(link,local,[]).messages.length,2)
  assert.equal(resolveLink(link,localThreads(packet,now+60000),[]).messages.length,1)
  assert.equal(resolveLink(link,localThreads({...packet,sources:{instagram:'account'}}),[]),null)
  assert.deepEqual(localThreads({...packet,agreed:false}),[])
  assert.equal(resolveLink({source:'threads',keys:['a']},local,[]),null)
})
test('same names do not join routes and a changed identity is not a valid draft target',()=>{
  const example={kind:'messaging',name:'Sample',enabled:true,account:{id:'account'},chats:[
   {id:'same',title:'Fake',direct:true,messages:[{id:'one',text:'local',at:now}]},
   {id:'group',title:'Fake',direct:false,messages:[]}]}
  const list=channels([{...example,instance:'one'},{...example,instance:'two'}])
  assert.equal(list.length,2)
  assert.notEqual(list[0].id,list[1].id)
  const link=linkRequest(list[0])
  assert.equal(resolveLink(link,[],list),list[0])
  for(const change of [{instance:'missing'},{accountId:'new'},{title:'changed'}])
    assert.equal(resolveLink({...link,...change},[],list),undefined)
  assert.equal(personTimeline([...list,...list]).length,2)
})

import {combineHistory,composeAnchor,linkedOriginal,originalKey} from '../web/extensionInbox.js'
test('same IDs on different routes never cross-link a quote, receipt or pending draft',()=>{
  const a={source:'instagram',platform:'Instagram',id:'instagram/same',messages:[
    {id:'first',text:'new',at:now,exchanges:[{id:'dup',text:'one',at:now+10},{id:'reply',replyTo:'dup',at:now+11}]},
    {id:'old',hasReply:true,text:'draft',at:now-3},{id:'held',held:true,text:'review',at:now-6}]}
  const b={platform:'Parcel',id:'parcel/2',messages:[{id:'dup',at:now-4,text:'another'},{id:'reply',replyTo:'dup',at:now+2}]}
  assert.equal(composeAnchor(a),'held')
  a.messages.pop()
  assert.equal(composeAnchor(a),'old')
  const all=personTimeline([a,b])
  const answer=all.find(m=>m.route===a.id&&m.id==='reply')
  assert.equal(answer.anchor,'first')
  assert.equal(answer.original,'local/instagram/same/reply')
  assert.equal(linkedOriginal(answer,all).text,'one')
  assert.equal(linkedOriginal(answer,all.filter(i=>i.route===b.id)),null)
  const values=combineHistory([row('instagram','first',{exchanges:a.messages[0].exchanges}),row('line','second',{exchanges:[{id:'dup'}]})])
  assert.equal(originalKey(values.find(m=>m.key===answer.original),values.map(item=>({item}))), 'local/instagram/same/dup')
  assert.equal(originalKey(values.find(m=>m.key===answer.original),[{item:values.at(-1)}]),'')
  assert.deepEqual(linkRequest(a),{source:'instagram',keys:['first','old']})
})

test('a source that reconnects keeps what the link already showed and adds nothing',()=>{
  const link={source:'instagram',keys:['c']}
  const live=resolveLink(link,localThreads(packet,now),[])
  assert.deepEqual([live.follow,live.waiting],[true,false])
  const shown=new Set(live.messages.map(m=>m.id))
  const more={...packet,sources:{instagram:'starting'},items:[...packet.items,row('instagram','new',{igConfirmed:true})]}
  const kept=resolveLink(link,localThreads(more,now),[],shown)
  assert.deepEqual([kept.follow,kept.waiting],[false,true])
  assert.deepEqual(kept.messages.map(m=>m.id).sort(),['c','d'])
  // Connected again but no longer verified, or signed in as someone else.
  const doubt={...packet,items:packet.items.map(i=>({...i,igConfirmed:false}))}
  assert.deepEqual(resolveLink(link,localThreads(doubt,now),[],shown).messages.map(m=>m.id),['c'])
  assert.equal(resolveLink(link,localThreads({...more,sources:{instagram:'account'}},now),[],shown),null)
})

test('messages written in the original app join the saved ones in order, as the owner\'s own',()=>{
  const at=new Date(2027,0,2,12).getTime(),item={...row('line','a'),key:'line-a',at,sourceAt:at,
    exchanges:[{id:'hub',text:'sent from Hub',at:at+2000,mine:true,delivery:'accepted'}],
    sent:[{id:'before',text:'are you there',at:at-60000,slack:0},{id:'after',text:'on my way',at:at+60000,slack:3600}]}
  const list=socialTimeline(combineHistory([item]),new Date(at)).map(r=>r.item)
  assert.deepEqual(list.map(m=>[m.preview,!!m.mine,!!m.estimated,m.delivery]),[['on my way',true,true,undefined],
    ['sent from Hub',true,false,'accepted'],['private preview',false,false,undefined],['are you there',true,false,undefined]])
  assert.ok(list.every(m=>!m.unread&&m.conversation==='same'&&m.source==='line'))
  assert.equal(new Set(list.map(m=>m.key)).size,4)
  // The contact view shows them too, without opening a reply hold or a draft on them.
  const [chat]=localThreads({...packet,items:[item]},at)
  assert.equal(chat.messages.length,1)
  assert.equal(chat.messages[0].held,false)
  assert.deepEqual(personTimeline([chat]).map(m=>[m.text,!!m.mine]),[['are you there',true],['private preview',false],['sent from Hub',true],['on my way',true]])
  const {latest}=indexMessages(combineHistory([item]))
  assert.deepEqual(latest.map(m=>m.key),['line-a'])
  const find=direction=>searchMessages(socialTimeline(combineHistory([item]),new Date(at)),{query:'my way',direction,now:new Date(at)}).length
  assert.deepEqual([find('sent'),find('received'),find('')],[1,0,1])
})
