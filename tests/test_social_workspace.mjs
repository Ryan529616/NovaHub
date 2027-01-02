import test from 'node:test'
import assert from 'node:assert/strict'
import {socialGroups,dueReminders,eligibleDraftTargets,privatePrompt,localDateInput} from '../web/socialWorkspace.js'
import {socialTimeline} from '../web/socialDisplay.js'
import {mentions} from '../web/mentions.js'

const now=new Date(2026,11,28,9,5)
const item=(key,source,n,more={})=>({key,source,at:+now-n*60000,conversation:'same',title:'Jo',preview:key,...more})
const ordered=socialTimeline([
  item('new','line',1,{muted:true,unread:true}),
  item('invite','threads',2,{ignored:'manual',remindAt:+now-2000}),
  item('late','messenger',3,{remindAt:+now-1000}),
  item('café','instagram',4,{pinned:true,remindAt:+now+2000}),
  item('older','messenger',5,{remindAt:+now-1000}),
  item('last','line',6,{muted:true})
],now)
test('pin order stays within filtered contacts and mute leaves unread untouched',()=>{
  const ids=opts=>socialGroups(ordered,{now,...opts}).map(g=>g.item.key)
  assert.deepEqual(ids(),['café','new','late'])
  assert.deepEqual(ids({tab:'unread'}),['new'])
  assert.deepEqual(ids({source:'messenger',query:'OLD'}),['older'])
  assert.deepEqual(ids({source:'threads'}),[])
  assert.deepEqual(ids({tab:'ignored'}),['invite'])
  assert.deepEqual(ids({tab:'later'}),['late','café'])
  assert.deepEqual(dueReminders(ordered,+now).map(i=>i.key),['late'])
  assert.deepEqual(dueReminders(ordered,+now+2000).map(i=>i.key),['late','café'])
  assert.equal(localDateInput(now),'2026-12-28T09:05')
})
test('draft destinations require a private, unshared chat with one agent and no room tools',()=>{
  const room={id:'one',kind:'group',members:['codex'],visitors:[],inviteLinks:[],policy:{codex:[]}}
  const changes=[{role:'guest'},{archived:true},{members:['codex','claude']},{members:[]},
    {visitors:undefined},{visitors:[{}]},{inviteLinks:[{}]},{inviteLinks:undefined},{policy:{}},
    {policy:{codex:['search']}},{kind:'channel'},{kind:'dm',id:'dot'}]
  const rooms=[room,...changes.map(o=>({...room,...o})),{id:'duet',kind:'dm'}]
  const targets=eligibleDraftTargets(rooms,{codex:{}},{duet:{native:{enabled:true}},dot:{direct:{enabled:false}}})
  assert.deepEqual(targets.map(t=>t.room),['one','duet'])
  const sample='@all ＠Claude @codex, jo@example.com'
  assert.deepEqual([...mentions(privatePrompt(sample,targets[0]))],['codex'])
  assert.deepEqual([...mentions(privatePrompt(sample,targets[1]))],[])
  assert.ok(privatePrompt(sample,targets[0]).includes('jo@example.com'))
})
