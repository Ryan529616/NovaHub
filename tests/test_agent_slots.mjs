import test from 'node:test'
import assert from 'node:assert/strict'
import {agentEntries, directorySections, replaceSlot, slots,moveSlot} from '../web/agentSlots.js'

const native={codex:{name:'Codex'},claude:{name:'Claude Code'},neon:{name:'Neon'}}
const dm=['dot','duet','muse'].map(id=>({id,name:id,kind:'dm'}))
const one={id:'only',kind:'group',members:['codex'],name:'Codex',preset:'custom',visitors:[],inviteLinks:[]}
test('shortcut choices survive a different room order and cannot repeat',()=>{
  const entries=agentEntries(dm,native)
  const initial=slots(null,entries)
  assert.deepEqual(initial,['dot','duet','muse'])
  const changed=replaceSlot(initial,1,'codex')
  assert.deepEqual(changed,['dot','codex','muse'])
  assert.deepEqual(replaceSlot(changed,2,'dot'),['muse','codex','dot'])
  assert.deepEqual(slots(changed,[...entries].reverse()),changed)
  assert.deepEqual(slots(['missing','dot','dot'],entries),initial)
})
test('never select a class, group or shared AI conversation as a shortcut',()=>{
  const find=rooms=>agentEntries(rooms,native,{codex:one.id}).find(a=>a.id==='codex').room
  assert.equal(find([one]),one)
  for(const patch of [{members:['codex','neon']},{visitors:[{}]},{inviteLinks:[{}]},{archived:true},{preset:'electronics'}])
    assert.ok(!find([{...one,...patch}]))
})
test('the directory keeps regular rooms and removes only reachable agent conversations',()=>{
  const group={...one,id:'shared',members:['codex','claude'],unread:5}
  const list=[...dm,one,group]
  const sections=[{id:'direct',list:dm},{id:'rooms',list}]
  const result=directorySections(sections,agentEntries(list,native))
  assert.equal(result.length,1)
  assert.deepEqual(result[0].list,[group])
  assert.equal(result[0].unread,5)
  assert.equal(list.length,5)
})

test('dragging an icon changes the order only, and a bad position changes nothing',()=>{
  const order=['dot','duet','muse']
  assert.deepEqual(moveSlot(order,0,2),['duet','muse','dot'])
  assert.deepEqual(moveSlot(order,2,0),['muse','dot','duet'])
  assert.deepEqual(moveSlot(order,1,0),['duet','dot','muse'])
  for(const [from,to] of [[1,1],[0,3],[-1,0]])assert.equal(moveSlot(order,from,to),order)
  assert.deepEqual(order,['dot','duet','muse'])
})
