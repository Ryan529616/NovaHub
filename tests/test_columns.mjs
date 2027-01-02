import test from 'node:test'
import assert from 'node:assert/strict'
import {fitColumns,folds,limits,readColumns,saveColumns} from '../web/columns.js'

test('defaults, and a saved width survives a window that is too small for it',()=>{
  assert.deepEqual(fitColumns({},1280),{directory:272,details:264})
  assert.equal(fitColumns({},1000).directory,238)
  const saved={directory:420,details:400}
  assert.equal(fitColumns(saved,1600,{info:true}).directory,420)
  assert.equal(fitColumns(saved,800).directory,340)
  assert.deepEqual(saved,{directory:420,details:400})
})
test('the chat keeps at least 400px while there is room for the minimums',()=>{
  for(const inner of [1160,1280,1440,1920])for(const directory of [0,150,272,440,900])for(const details of [0,264,440,900]){
    const w=fitColumns({directory,details},inner,{info:true})
    assert.ok(inner-60-w.directory-w.details>=400,JSON.stringify([inner,w]))
    for(const k in limits)assert.ok(w[k]>=limits[k][0]&&w[k]<=limits[k][1])
  }
  assert.equal(fitColumns({details:440},1160,{info:true,list:false}).details,440)
})
test('the list folds well below its minimum, not at it',()=>{
  assert.equal(folds(limits.directory[0]),false)
  assert.equal(folds(130),false)
  assert.equal(folds(100),true)
})
test('only finite widths are read back, and blocked storage is not an error',()=>{
  const data=new Map(),store={getItem:k=>data.get(k)??null,setItem:(k,v)=>data.set(k,v)}
  assert.deepEqual(readColumns(store),{})
  saveColumns({directory:300,details:250},store)
  assert.deepEqual(readColumns(store),{directory:300,details:250})
  data.set([...data.keys()][0],'{"directory":"9","details":null,"x":1}')
  assert.deepEqual(readColumns(store),{})
  const broken={getItem(){throw Error()},setItem(){throw Error()}}
  assert.deepEqual(readColumns(broken),{});saveColumns({},broken)
})
