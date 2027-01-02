import test from 'node:test'
import assert from 'node:assert/strict'
import {createDemo,demoAction} from '../web/demoInbox.js'
import {sourceHealth,acceptPulse,staleAfter} from '../web/inboxHealth.js'
import {socialTimeline,inboxGroups} from '../web/socialDisplay.js'
import {combineHistory} from '../web/extensionInbox.js'
import {makeDraft} from '../web/socialAssist.js'
const now=Date.UTC(2026,11,29,6)
test('retry timing is shown only during a scheduled, recoverable failure',()=>{
  const p={sources:{threads:'error'},checks:{retries:{threads:now+9100},successes:{threads:now-40000}}}
  const h=sourceHealth(p,'threads',now,true,true)
  assert.match(h.help,/10s/)
  assert.equal(h.success,now-40000)
  assert.doesNotMatch(sourceHealth(p,'threads',now+9500,true,true).help,/Retrying/)
  for(const state of ['login','prompt','account','route','signingIn']){
    p.sources.threads=state
    assert.doesNotMatch(sourceHealth(p,'threads',now,true,true).help,/Retrying/)
  }
})
test('demo instances have independent local actions, no identifiers or transfer routes',()=>{
  for(const en of [false,true]){
    const a=createDemo(en,now),b=createDemo(en,now)
    const row=a.items[1],group=a.items.filter(i=>i.conversation===row.conversation)
    assert.equal(a.opens,false)
    assert.equal(inboxGroups(socialTimeline(a.items.filter(i=>!i.ignored))).length,8)
    assert.ok(a.items.every(i=>i.key.startsWith('sample-')&&!i.avatar&&!i.url))
    for(const cmd of ['login:line','logout:line','read-thread:real','open:sample-1','toggle:line','consent','retry:instagram','windows','line-recent:sample-0'])demoAction(a.items,cmd)
    assert.deepEqual(a,b)
    for(const op of ['mute','pin','read-thread'])demoAction(a.items,op+':'+row.key)
    demoAction(a.items,'remind:'+row.key+':'+(now+10000))
    assert.ok(group.every(i=>i.pinned&&i.muted&&!i.unread&&i.remindAt===now+10000))
    assert.equal(a.items[0].unread,true)
    demoAction(a.items,'read-source:line')
    assert.equal(a.items[0].unread,false)
    demoAction(a.items,'rule:ignore:'+row.key)
    assert.ok(group.every(i=>i.ignored==='manual'))
    demoAction(a.items,'rule:keep:'+row.key)
    assert.ok(group.every(i=>!i.ignored))
    assert.deepEqual(createDemo(en,now),b)
    const prompt=makeDraft(a.items.slice(0,2),'plans',en,false)
    for(const i of a.items.slice(0,2)){assert.ok(prompt.includes(i.preview));assert.ok(!prompt.includes(i.title))}
    assert.ok(!prompt.includes(a.items[2].preview))
  }
})
test('the sample shows both sides of a chat, and an own message is never unread or shared',()=>{
  for(const en of [false,true]){
    const {items}=createDemo(en,now)
    for(const i of [0,1]){
      const chat=socialTimeline(combineHistory(items.filter(x=>x.conversation===items[i].conversation))).map(r=>r.item)
      const own=chat.filter(x=>x.mine)
      assert.equal(own.length,1)
      assert.ok(!own[0].unread&&own[0].preview)
      // It answers one message and another one came after it.
      const place=chat.indexOf(own[0])
      assert.ok(place>0&&place<chat.length-1)
      assert.ok(!makeDraft([items[i]],'plans',en,false).includes(own[0].preview))
    }
  }
})
test('list check, latest receipt, account status and offline are independent',()=>{
  const packet={off:[],sources:{line:'ready'},lastReceived:{line:now-40000},checks:{attempts:{line:now},successes:{}}}
  const check=()=>sourceHealth(packet,'line',now)
  assert.equal(check().code,'checking')
  packet.checks.successes.line=now-3000
  assert.equal(check().tone,'ok')
  assert.equal(check().received,now-40000)
  delete packet.lastReceived.line
  assert.ok(check().help)
  assert.equal(sourceHealth(packet,'line',now,false).code,'offline')
  packet.checks.successes.line=now-staleAfter-1
  packet.lastReceived.line=now
  assert.equal(check().code,'stale')
  for(const state of ['login','closed','error','route','prompt','account','offline','signingIn','empty']){
    packet.sources.line=state
    assert.equal(check().code,state)
    assert.notEqual(check().tone,'ok')
  }
  packet.off=['line']
  assert.ok(!check().success&&!check().received&&!check().retry)
})
test('late heartbeat cannot revive a previous connection or replace messages',()=>{
  const packet={revision:2,agreed:true,items:[{key:'original'}]}
  const pulse={type:'hub-inbox-checks-v1',revision:1,checks:{attempts:{line:now},successes:{line:now}},items:[]}
  assert.equal(acceptPulse(packet,pulse),false)
  pulse.revision=2
  assert.equal(acceptPulse(packet,pulse),true)
  assert.deepEqual(packet.items,[{key:'original'}])
  packet.agreed=false
  assert.equal(acceptPulse(packet,pulse),false)
})
