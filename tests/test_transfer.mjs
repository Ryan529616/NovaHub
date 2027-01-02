// Run with Node 24. Exercises the browser upload state machine without using real files or network.
import test from 'node:test'
import assert from 'node:assert/strict'
import {transfer,hasPending} from '../web/transfer.js'
import {createHash} from 'node:crypto'

const digest=b=>createHash('sha256').update(b).digest('hex')
const id=()=>crypto.randomUUID().replaceAll('-','')
function demo(length=300000,sleep=async()=>{}){
  const stored=new Map()
  globalThis.sessionStorage={get length(){return stored.size},key:i=>Array.from(stored.keys())[i],
    getItem:k=>stored.get(k),setItem:(k,v)=>stored.set(k,v),removeItem:k=>stored.delete(k)}
  const bytes=Buffer.alloc(length,21)
  const probe={states:[],begins:[],offsets:[],stored,confirmed:0,posts:0,failures:0,done:false}
  const controls={},batch=id()
  const transport=async (h,b,signal,progress)=>{
    assert.equal(h.Authorization,'Bearer fake')
    assert.equal(h['X-Upload-Room'],undefined)
    if(b.op==='cancel'){probe.cancelCount=(probe.cancelCount||0)+1;probe.cancelled=b.batch;return {}}
    if(b.op==='begin'){
      probe.begins.push(b.id)
      assert.equal(b.files[0].sha256,digest(bytes))
      return probe.done?{posted:true}:{batch,offsets:[probe.confirmed]}
    }
    assert.equal(h['X-Chunk-SHA256'],digest(b))
    assert.equal(h['X-Upload-Id'],batch)
    assert.equal(h['X-File-Offset'],probe.confirmed)
    probe.offsets.push(probe.confirmed)
    progress(b.length)
    if(probe.offline)throw Object.assign(Error("offline"),{status:0})
    if(probe.next)await probe.next(signal)
    probe.confirmed+=b.length
    if(probe.failures>0){
      probe.failures--
      throw Object.assign(Error("response lost"),{status:408})
    }
    return {offset:probe.confirmed}
  }
  const commit=async p=>{
    assert.equal(p.id,probe.begins[0])
    assert.equal(p.upload,batch)
    assert.equal(probe.confirmed,bytes.length)
    probe.posts++;probe.done=true
    if(probe.lost)throw Error('ack lost')
    return {ok:true}
  }
  const start=()=>transfer({room:'',ticket:'fake',items:[{file:{name:'local.txt',size:bytes.length}}],
    id:id(),update:s=>{probe.states.push(s);probe.onUpdate?.(s)},commit,controls,transport,load:async()=>bytes,sleep:sleep??undefined})
  return {probe,controls,start,batch}
}

test('lost part acknowledgement resumes at server offset; final receipt is idempotent',async()=>{
  const {probe,start}=demo()
  probe.failures=1;probe.lost=true
  assert.deepEqual(await start(),{alreadyPosted:true})
  assert.equal(probe.offsets.filter(o=>o===0).length,1)
  assert.equal(new Set(probe.begins).size,1)
  assert.equal(probe.posts,1)
  assert.equal(probe.stored.size,0)
  assert.ok(probe.states.some(x=>x.phase==='retry'))
  assert.equal(probe.states.at(-1).phase,'processing')
  assert.equal(probe.states.at(-1).confirmed,300000)
})
test('after retry exhaustion reselecting files reuses only the opaque ID',async()=>{
  const {probe,start}=demo()
  probe.offline=true
  await assert.rejects(start,/offline/)
  assert.equal(probe.offsets.length,5)
  assert.equal(probe.posts,0)
  assert.ok(await hasPending('fake'))
  assert.ok(!(await hasPending('other')))
  assert.doesNotMatch(JSON.stringify(Array.from(probe.stored)),/fake|local\.txt/)
  probe.offline=false
  await start()
  assert.equal(new Set(probe.begins).size,1)
  assert.equal(probe.posts,1)
  assert.ok(!(await hasPending('fake')))
})
test('pause aborts current request, rechecks and continues once',async()=>{
  const {probe,start,controls}=demo()
  probe.next=signal=>new Promise((_,reject)=>{
    probe.next=null
    signal.addEventListener('abort',()=>reject(Object.assign(Error('paused'),{status:0})))
    controls.pause()
    setImmediate(()=>controls.resume())
  })
  await start()
  assert.ok(probe.states.some(x=>x.phase==='paused'))
  assert.equal(probe.begins.length,2)
  assert.equal(probe.posts,1)
})
test('cancel while paused never commits a post',async()=>{
  const {probe,start,controls,batch}=demo()
  probe.next=signal=>new Promise((_,reject)=>{
    signal.addEventListener('abort',()=>reject(Error('abort')))
    controls.pause()
    setImmediate(()=>controls.cancel())
  })
  await assert.rejects(start,e=>e.cancelled===true)
  assert.equal(probe.cancelled,batch)
  assert.equal(probe.posts,0)
  assert.equal(probe.stored.size,0)
})

// A pending backoff must be cancellable without releasing the injected sleep.
for(const mode of ['waiting','pause then cancel','cancel from retry notification']){
  test('cancel during upload backoff: '+mode,{timeout:2500},async t=>{
    let release,entered
    const waits=[]
    const sleeping=new Promise(ok=>{entered=ok})
    const sleep=ms=>{
      waits.push(ms)
      if(ms===4800||mode==='cancel from retry notification'){
        entered()
        return new Promise(ok=>{release=ok})
      }
      return Promise.resolve()
    }
    const {probe,start,controls,batch}=demo(1,sleep)
    probe.offline=true
    if(mode==='cancel from retry notification')probe.onUpdate=s=>{
      if(s.phase==='retry')controls.cancel()
    }
    const pending=start()
    const ended=assert.rejects(pending,e=>e.cancelled===true)
    let timer
    t.after(()=>{clearTimeout(timer);release?.()})
    if(mode!=='cancel from retry notification'){
      await sleeping
      assert.deepEqual(waits,[600,1200,2400,4800])
      if(mode==='pause then cancel')controls.pause()
      controls.cancel()
    }
    await Promise.race([ended,new Promise((_,reject)=>{
      timer=setTimeout(()=>reject(new Error('still waiting for retry sleep')),600)
    })])
    assert.equal(probe.cancelled,batch)
    assert.equal(probe.cancelCount,1)
    assert.equal(probe.posts,0)
    assert.equal(probe.stored.size,0)
    assert.equal(controls.cancel,null)
  })
}

test('default retry timer is cleared on cancellation', {timeout:2000}, async t=>{
  const {probe,start,controls}=demo(1, null)
  probe.offline=true
  const original=globalThis.setTimeout, clear=globalThis.clearTimeout
  let hit,handle,cleared=false
  const ready=new Promise(ok=>{hit=ok})
  t.mock.method(globalThis,'setTimeout',(fn,ms,...args)=>{
    const timer=original(fn,ms,...args)
    if(ms===600){handle=timer;hit()}
    return timer
  })
  t.mock.method(globalThis,'clearTimeout',timer=>{
    if(handle&&timer===handle)cleared=true
    return clear(timer)
  })
  const result=assert.rejects(start(),e=>e.cancelled===true)
  await ready
  controls.cancel()
  await result
  assert.equal(cleared,true)
  assert.equal(probe.cancelCount,1)
  assert.equal(probe.posts,0)
})
