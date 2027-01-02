// Synthetic documents only. No browser session, network or clipboard.
import test from 'node:test'
import assert from 'node:assert/strict'
import {readFileSync} from 'node:fs'
import vm from 'node:vm'
import {combineHistory,deliveryLabel,localThreads,resolveLink} from '../web/extensionInbox.js'
import {reviewable} from '../web/replyDrafts.js'
const script=readFileSync(new URL('../HubDesktop/visible-chat.js',import.meta.url),'utf8')
function fixture(ig){
  const node=(innerText='',attrs={})=>({
    innerText, isConnected:true,getClientRects:()=>[{}],closest:()=>null,contains:()=>false,
    getAttribute:k=>attrs[k]??null,querySelector:()=>null,querySelectorAll:()=>[],dataset:{}
  })
  const title=node('Sam')
  const panel=node(),footer=node(),input=node('',{'aria-label':'Message'}),submit=node('Send')
  const line=(id,who,content)=>{
    const el=node('',{'data-message-id':id,'aria-label':who}),body=node(content)
    el.querySelectorAll=s=>s.includes('data-message-text')?[body]:s.includes('data-delivery-status')&&el.state?[node('',{'aria-label':el.state})]:[]
    return el
  }
  const log=[line('1','Sam sent a message','Coffee?')]
  const data={textContent:ig?'["PolarisViewer",[],{"data":{"id":"123456"}}]':'["CurrentUserInitialData",[],{"USER_ID":"123456"}]'}
  const document={visibilityState:'visible',querySelectorAll:s=>s.startsWith('script[')?[data]:s.startsWith('[contenteditable')?[input]:[],
    execCommand:(op,_,body)=>{assert.equal(op,'insertText');input.innerText=body;return true}}
  input.focus=()=>{document.activeElement=input}
  input.parentElement=footer;footer.parentElement=panel
  footer.querySelectorAll=s=>s.startsWith('button')?[submit]:[]
  footer.contains=x=>x===input
  panel.querySelectorAll=s=>s.startsWith('header')?[title]:s.startsWith('[role=row]')?log:[]
  const location={href:ig?'https://www.instagram.com/direct/t/55555/':'https://www.facebook.com/messages/e2ee/t/55555/'}
  const window={}
  const run=vm.runInNewContext(script,{window,top:window,document,location,navigator:{onLine:true},getComputedStyle:()=>({visibility:'visible'})})
  let clicks=0
  submit.click=()=>{clicks++;log.push(line('2','You sent a message',input.innerText));input.innerText=''}
  const base={name:'Sam',url:location.href}
  const first=run({...base,op:'probe'})
  const ask=(op,extra={})=>run({...base,op,viewer:first.viewer,tail:first.tail,text:'Sure!',...extra})
  return {ask,first,input,location,document,log,line,panel,footer,clicks:()=>clicks}
}
for(const platform of ['instagram','messenger']){
  test(platform+' only clicks one verified control and distinguishes submission and delivery',()=>{
    const {ask,first,input,location,document,log,clicks}=fixture(platform==='instagram')
    assert.ok(first.ok)
    for(const k of [{name:'Other'},{viewer:'98765'},{tail:'stale'}])assert.equal(ask('fill',k).ok,false)
    document.visibilityState='hidden'
    assert.equal(ask('fill').ok,false)
    document.visibilityState='visible'
    input.innerText='unfinished';assert.equal(ask('fill').ok,false)
    input.innerText='';assert.ok(ask('fill').ok)
    assert.equal(ask('commit',{text:'different'}).ok,false)
    location.href+='?redirect';assert.equal(ask('commit').ok,false)
    location.href=location.href.split('?')[0]
    assert.equal(clicks(),0)
    assert.equal(ask('commit').ok,true)
    assert.equal(ask('commit').ok,false)
    assert.equal(clicks(),1)
    assert.equal(ask('receipt').ok,false)
    log.at(-1).state='Delivered'
    assert.equal(ask('receipt').delivery,'delivered')
  })
}
test('personal history follows a verified Messenger route, stale receipts cannot extend membership',()=>{
  const now=Date.now(),first={key:'one',source:'messenger',title:'Sam',preview:'Hi',at:now,
    replySlot:'one',fbConfirmed:true,direct:true,conversation:'A',exchanges:[{id:'saved',text:'test',at:now+1,mine:true,delivery:'submitted'}]}
  const p={agreed:true,items:[first,{...first,key:'two',at:now+2,exchanges:[]}],checks:{successes:{messenger:now}},sources:{messenger:'ready'}}
  const link={source:'messenger',keys:['one']}
  assert.ok(reviewable(first,p,now,true))
  assert.ok(!reviewable(first,p,now+46000,true))
  assert.equal(resolveLink(link,localThreads(p,now),[]).messages.length,2)
  assert.equal(resolveLink(link,localThreads(p,now+46000),[]).messages.length,1)
  const view=combineHistory(p.items)
  assert.equal(view.length,3)
  assert.ok(view[2].mine&&!view[2].replySlot)
  assert.notEqual(deliveryLabel('submitted'),deliveryLabel('delivered'))
})

for(const ig of [true,false]){
  const brand=ig?'IG':'Messenger'
  test(brand+' finds a confirmed reply even when another message arrives first',()=>{
    const {ask,log,line}=fixture(ig)
    assert.ok(ask('fill').ok&&ask('commit').ok)
    log.at(-1).state='Delivered'
    log.push(line('3','Sam sent a message','Already here'))
    assert.equal(ask('receipt').receiptId,'2')
    log.push(line('4','You sent a message','Sure!'))
    log.at(-1).state='Read'
    assert.equal(ask('receipt').ok,false)
  })
  test(brand+' never treats an ambiguous header or a cut-off echo as proof',()=>{
    const {ask,panel,line,log}=fixture(ig)
    const long='X'.repeat(2000)
    log.push(line('new','You sent a message',long+' more'))
    log.at(-1).state='Delivered'
    assert.equal(ask('receipt',{text:long}).ok,false)
    log.pop()
    const scan=panel.querySelectorAll
    panel.querySelectorAll=s=>s.startsWith('header')?[...scan(s),...scan(s)]:scan(s)
    assert.equal(ask('probe').ok,false)
  })
  test(brand+' retains the final recipient check after focus, even before filling',()=>{
    const {ask,input,log,line}=fixture(ig)
    const focus=input.focus
    input.focus=()=>{focus();log.push(line('late','Sam sent a message','Wait'))}
    assert.equal(ask('fill').ok,false)
    assert.equal(input.innerText,'')
  })
}

for(const ig of [true,false]){
  test((ig?'Instagram':'Messenger')+' leaves existing platform attachments and quotes to the owner',()=>{
    const {ask,panel,input,clicks,log,line}=fixture(ig)
    const list=panel.querySelectorAll
    const label={'aria-label':'Remove photo'}
    panel.querySelectorAll=s=>s==='[aria-label]'?[{...line('draft','draft','draft'),getAttribute:k=>label[k]}]:list(s)
    assert.ok(!ask('probe').ok&&!ask('fill').ok)
    label['aria-label']='取消回覆'
    input.innerText='Sure!'
    assert.ok(!ask('commit').ok)
    assert.equal(clicks(),0)
    const row=log[0],get=row.getAttribute
    row.getAttribute=k=>k==='data-reply-to-message-id'?'earlier':get(k)
    row.querySelector=s=>s==='time[datetime]'?{getAttribute:()=>new Date().toISOString()}:null
    assert.equal(ask('history').history[0].replyTo,'earlier')
  })
}
for(const ig of [true,false]){
  test((ig?'Instagram':'Messenger')+' tells a hidden host only whether anything is unsent',()=>{
    const {ask,input,location,document}=fixture(ig)
    const found={one:null,labels:[],files:[]},list=document.querySelectorAll
    document.querySelector=()=>found.one
    document.querySelectorAll=s=>s==='[aria-label]'?found.labels:s==='input[type=file]'?found.files:list(s)
    const idle=()=>JSON.stringify(ask('idle'))
    const free='{"ok":true}',keep='{"ok":false}'
    assert.equal(idle(),free)
    document.visibilityState='hidden'
    assert.equal(idle(),free)
    assert.ok(!ask('probe').ok)
    input.innerText='\n\u200b';assert.equal(idle(),free)
    input.innerText='not sent yet';assert.equal(idle(),keep)
    input.innerText=''
    input.querySelector=()=>({});assert.equal(idle(),keep)
    input.querySelector=()=>null
    found.one={};assert.equal(idle(),keep);found.one=null
    found.files=[{files:[{}]}];assert.equal(idle(),keep);found.files=[]
    found.labels=[{isConnected:true,getClientRects:()=>[{}],closest:()=>null,getAttribute:()=>'移除附件'}]
    assert.equal(idle(),keep);found.labels=[]
    // A page without a recognized message box gives no proof.
    const label=input.getAttribute
    input.getAttribute=()=>null;assert.equal(idle(),keep);input.getAttribute=label
    const url=location.href
    location.href='https://example.org/';assert.equal(idle(),keep);location.href=url
    assert.equal(idle(),free)
  })
}
