import test from 'node:test'
import assert from 'node:assert/strict'
import {railOrder,moveRail} from '../web/railOrder.js'

const items=(...keys)=>keys.map(key=>({key}))
const keys=list=>list.map(x=>x.key)
test('drag places the selected action at either end without changing its identity',()=>{
  const list=items('home','social','daily','community','people','extensions','inbox')
  const moved=moveRail(list,4,0)
  assert.equal(moved[0],list[4])
  assert.deepEqual(keys(moved),['people','home','social','daily','community','extensions','inbox'])
  assert.deepEqual(moveRail(moved,0,4),list)
  assert.equal(moveRail(list,0,-1),list)
  assert.equal(moveRail(list,2,2),list)
})
test('rebuild order on startup with late or disabled websites and custom pages',()=>{
  const saved=['site:telegram','people','home','page:7','social','site:discord']
  const base=items('home','social','people')
  assert.deepEqual(keys(railOrder(base,saved)),['people','home','social'])
  const full=items('home','social','daily','site:discord','site:telegram','people','page:7')
  assert.deepEqual(keys(railOrder(full,saved)),['site:telegram','people','daily','home','page:7','social','site:discord'])
  assert.deepEqual(keys(railOrder(base,['social','site:removed','social','home'])),['social','home','people'])
  for(const invalid of [null,{},'people',[true,{},42]])assert.deepEqual(railOrder(base,invalid),base)
})
