import test from 'node:test'
import assert from 'node:assert/strict'
import {createRequire} from 'node:module'
import {createHash} from 'node:crypto'
import {readFileSync} from 'node:fs'
const require=createRequire(import.meta.url)
import '../DotBridge/turn.js'
const {match,observe}=globalThis.DotTurn
const job={anchor:'previous',text:'@Dot 原文'}
const before={id:'previous'},q={id:'q',role:'me',text:job.text}
const reply={id:'a',role:'dot',text:'教學\n\n第二段'.repeat(850)}
const result=match(job,[before,q,reply])
test('a short shared research update cannot finish the turn, even when Dot goes idle',()=>{
  const p={...reply,id:'progress',text:'這個值得比較，我看一下官方原生互連和第三方實作的進展。'}
  for(const active of [false,true]){
    const t={shared:true,active}
    const partial=match(job,[before,q,p])
    for(const time of [10,9000,25000]){
      const seen=observe(t,partial,false,time)
      assert.equal(seen.answers,undefined)
      assert.equal(seen.progress.id,'progress')
    }
    const full=match(job,[before,q,p,reply])
    if(!active)t.manual=true
    assert.equal(observe(t,full,false,26000).answers,undefined)
    assert.deepEqual(observe(t,full,false,34001).answers.map(a=>a.id),['progress','a'])
    assert.ok(match(job,[before,q,p,{...q,id:'other'},reply]).error)
  }
})
test('a promise to work is published after a while, and marked as unfinished',()=>{
  const said=text=>match(job,[before,q,{...reply,text}])
  // The exact kind of note that ended a real turn 30 seconds before its answer.
  const note=said('我會挑比較有啟發性、而且能接上你現有工具的作品，不只是一般效率工具。')
  const t={shared:true,active:true}
  assert.equal(observe(t,note,false,1).answers,undefined)
  assert.equal(observe(t,note,false,60000).progress.id,'a')
  observe(t,note,false,76001)
  const done=observe(t,note,false,84002)
  assert.equal(done.answers.length,1)
  assert.equal(done.more,true)
  for(const text of ['知道，兩邊的做法不同。','對我來說 B 比較好。',reply.text]){
    const plain={shared:true,active:true}
    observe(plain,said(text),false,1)
    const end=observe(plain,said(text),false,8002)
    assert.equal(end.answers.length,1,text)
    assert.equal(end.more,undefined,text)
  }
  // Private chats keep their previous timing.
  const dm={active:true}
  observe(dm,note,false,1)
  assert.equal(observe(dm,note,false,8002).more,undefined)
})
test('a shared answer may grow or resume work without losing the turn',()=>{
  const t={shared:true,active:true},one=match(job,[before,q,reply])
  observe(t,one,false,1)
  observe(t,one,true,5000)
  const two=match(job,[before,q,reply,{...reply,id:'b',text:'補充'}])
  assert.equal(observe(t,two,false,6000).answers,undefined)
  assert.equal(observe(t,two,false,13000).answers,undefined)
  assert.equal(observe(t,two,false,14001).answers.length,2)
  const strict={active:true}
  observe(strict,one,false,1)
  assert.ok(observe(strict,two,false,6000).error)
})
test('bubbles of one native message keep that relation, others do not',()=>{
  const pair=match(job,[before,q,reply,{...reply,id:'b',joined:true},{...reply,id:'c',joined:false}])
  assert.deepEqual(pair.answers.map(a=>a.joined),[undefined,true,undefined])
})
test('pending echo, competing message, missing anchor or changed ID cannot match',()=>{
  assert.ok(match(job,[before,{pending:true}]).wait)
  for(const rows of [[q,reply],[before,reply,q],[before,q,{...q,id:'q2'},reply],[before,{...q,text:'different'},reply],[before,q,reply,reply],[before,q,{...reply,text:null}]]){
    assert.ok(match(job,rows).error)
  }
  assert.ok(match({...job,echo:'other'},[before,q,reply]).error)
})
test('requires the active indication and stable final text, detects interruptions',()=>{
  const t={}
  assert.equal(observe(t,result,false,10000).answers,undefined)
  observe(t,{echo:'q',answers:[]},true,11000)
  observe(t,result,false,12000)
  assert.equal(observe(t,result,false,19999).answers,undefined)
  assert.equal(observe(t,result,false,20000).answers[0].text,reply.text)
  assert.ok(observe(t,result,true,21000).error)
  assert.ok(observe(t,{...result,echo:'other'},false,22000).error)
})
test('manual recheck never starts an outgoing turn, preserves separate bubbles',()=>{
  const t={manual:true},two=match(job,[before,q,reply,{...reply,id:'b',text:'最後'}])
  observe(t,two,false,1)
  assert.deepEqual(observe(t,two,false,8002).answers.map(a=>a.text),[reply.text,'最後'])
})
