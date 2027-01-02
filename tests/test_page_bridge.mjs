import test from 'node:test'
import assert from 'node:assert/strict'
import {bridge,variables,webLink} from '../web/pageBridge.js'

const setup=(more={})=>{
  const sent=[]
  const link=bridge({post:m=>sent.push(m),call:async(tool,args)=>({structuredContent:{tool,args}}),open:u=>u==='https://example.com/',context:()=>({theme:'dark'}),result:{content:[]},...more})
  return {sent,link}
}
const ask=(method,params,id=1)=>({jsonrpc:'2.0',id,method,params})

test('a page starts, then gets its input and its first result once',async()=>{
  const {sent,link}=setup()
  link.changed()
  assert.equal(sent.length,0)
  await link.receive(ask('ui/initialize',{protocolVersion:'2026-01-26'}))
  assert.equal(sent[0].result.protocolVersion,'2026-01-26')
  assert.equal(sent[0].result.hostContext.theme,'dark')
  assert.equal(link.ready,false)
  for(let i=0;i<2;i++)await link.receive({jsonrpc:'2.0',method:'ui/notifications/initialized'})
  assert.deepEqual(sent.slice(1).map(m=>m.method),['ui/notifications/tool-input','ui/notifications/tool-result'])
  link.changed()
  assert.equal(sent.at(-1).method,'ui/notifications/host-context-changed')
})

test('requests are answered, refused or fail with a sentence',async()=>{
  const {sent,link}=setup({call:async tool=>{if(tool==='bad')throw Error('程式中途停了');return {ok:tool}}})
  await link.receive(ask('tools/call',{name:'read'},'a'))
  await link.receive(ask('tools/call',{name:'bad'},'b'))
  await link.receive(ask('ui/open-link',{url:'https://example.com/'},'c'))
  await link.receive(ask('ui/open-link',{url:'https://other.example/'},'d'))
  await link.receive(ask('ui/message',{},'e'))
  await link.receive(ask('constructor',{},'f'))
  const by=Object.fromEntries(sent.map(m=>[m.id,m]))
  assert.deepEqual(by.a.result,{ok:'read'})
  assert.equal(by.b.error.message,'程式中途停了')
  assert.deepEqual(by.c.result,{})
  assert.ok(by.d.error)
  assert.equal(by.e.error.code,-32601)
  assert.equal(by.f.error.code,-32601)
})

test('anything else is ignored',async()=>{
  const {sent,link}=setup()
  for(const m of [null,'x',{},{jsonrpc:'2.0',id:1,result:{}},{id:1,method:'ping'}])await link.receive(m)
  assert.equal(sent.length,0)
})

test('links and colours',()=>{
  assert.equal(webLink('https://example.com/x'),'https://example.com/x')
  for(const bad of ['javascript:alert(1)','file:///c:/x','https://user:pw@example.com','',null])assert.equal(webLink(bad),'')
  const values=variables({getPropertyValue:k=>k==='--ink'?' #222 ':'',fontFamily:'Segoe UI'})
  assert.equal(values['--color-text-primary'],'#222')
  assert.ok(!('--color-text-danger' in values))
})
