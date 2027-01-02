import test from 'node:test'
import assert from 'node:assert/strict'
import {selectedPreviews,exportLimit} from '../web/inboxExport.js'

const first={key:'local-id',source:'threads',at:1250,title:'Display name',preview:'hello',avatar:'private',conversation:'room'}
test('JSON export is opt-in, scoped to the reviewed text and time',()=>{
  const items=[first,{...first,key:'other',source:'line'}]
  const doc=selectedPreviews(items,'threads',['local-id'])
  assert.deepEqual(doc,{format:'agent-hub-previews-v1',source:'threads',previews:[{text:'hello',time:new Date(1250).toISOString()}]})
  assert.equal(selectedPreviews(items,'threads',['local-id'],true).previews[0].sender,first.title)
  for(const keys of [[],['local-id','other'],['local-id','local-id'],['unknown']]){
    assert.equal(selectedPreviews(items,'threads',keys),null)
  }
  const many=Array.from({length:exportLimit+1},(_,n)=>({...first,key:String(n)}))
  assert.equal(selectedPreviews(many,'threads',many.map(i=>i.key)),null)
  for(const extra of [{ignored:'promotion'},{igPending:true},{at:NaN},{preview:''}]){
    assert.equal(selectedPreviews([{...first,...extra}],'threads',['local-id']),null)
  }
})
