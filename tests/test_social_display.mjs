import test from 'node:test'
import assert from 'node:assert/strict'
import {readFileSync} from 'node:fs'
import {runInNewContext} from 'node:vm'
import {inboxGroups,inboxId,conversationRows,inboxText} from '../web/socialDisplay.js'
test('LINE list-only text can replace a same-day caption without changing the receipt or unread history',()=>{
  const now=new Date(2026,11,28,12),day=+new Date(2026,11,27)
  const original={source:'line',conversation:'a',direct:true,title:'Sam',preview:'older',key:'a',unread:true,at:day+6000000,
    lineCaption:{text:'latest',at:day,dayOnly:true}}
  const timeline=socialTimeline([original],now),rows=conversationRows(timeline)
  assert.equal(recentSenders(rows,now)[0].item.listCaption.text,'latest')
  assert.equal(recentSenders(rows,now)[0].unreadItem.preview,'older')
  assert.equal(inboxGroups(rows,{query:'latest',now}).length,1)
  assert.equal(inboxText(rows[0].item),'older')
  assert.equal(timeline[0].item.listCaption,undefined)
  for(const fields of [{source:'messenger'},{direct:false},{conversation:''},{lineCaption:{text:'stale',at:day-86400000,dayOnly:true}}])
    assert.equal(conversationRows(socialTimeline([{...original,...fields}],now))[0].item.listCaption,undefined)
  const next={...original,lineCaption:null,key:'b',at:+now,preview:'now'}
  assert.equal(recentSenders(conversationRows(socialTimeline([original,next],now)),now)[0].item.preview,'now')
})
test('LINE list dates and clocks reorder conversations without fabricating a time or downgrading a newer message',()=>{
  const now=new Date(2026,11,28,12),today=+new Date(2026,11,28)
  const last={source:'line',conversation:'a',direct:true,title:'Sam',preview:'receipt',key:'a',at:today-60000}
  const other={...last,conversation:'b',key:'b',at:today+3600000}
  const list=(at,dayOnly,base=last)=>recentSenders(conversationRows(socialTimeline([other,{...base,lineCaption:{text:'new',at,dayOnly}}],now)),now)
  const dateOnly=list(today,true)
  assert.deepEqual(dateOnly.map(r=>r.stamp),['01:00','今天'])
  assert.equal(dateOnly[1].item.listCaption.text,'new')
  const timed=list(today+7200000,false)
  assert.equal(timed[0].item.key,'a')
  assert.equal(timed[0].stamp,'02:00')
  assert.equal(list(today+600000,false,{...last,at:today+7200000})[0].item.listCaption,undefined)
})
test('inbox keeps identical names, sources and unbound alerts separate while counting all older unread receipts',()=>{
  const now=new Date(2026,11,28,11),at=+now
  const row=(key,source,conversation,unread,preview)=>({key,source,conversation,title:'Sam',unread,preview,at:at-key*60000})
  const items=[row(1,'line','A',false,'read'),row(2,'messenger','A',true,'Hello'),
    row(3,'line','A',true,'Older'),row(4,'line','B',false,'test'),row(5,'line','',true,'x'),row(6,'line','',false,'x')]
  const sorted=socialTimeline(items,now),groups=inboxGroups(sorted,{now})
  assert.equal(groups.length,5)
  assert.deepEqual(groups.map(g=>[g.item.key,g.count,g.unread]),[[1,2,1],[2,1,1],[4,1,0],[5,1,1],[6,1,0]])
  assert.deepEqual(inboxGroups(sorted,{unreadOnly:true,now}).map(g=>g.item.key),[2,3,5])
  assert.equal(inboxGroups(sorted,{query:' older ',now})[0].item.key,3)
  assert.equal(inboxGroups(sorted,{query:'read',unreadOnly:true,now}).length,0)
  assert.notEqual(inboxId(items[4]),inboxId(items[5]))
  assert.equal(inboxGroups(sorted.map(r=>({...r,item:{...r.item,ignored:'manual'}})),{now}).length,6)
  assert.equal(items[0].unread,false)
})
import {socialInitial,socialRuns,socialTimeline,recentSenders,socialTimeHint,linePreviewNote,instagramCount,notificationText,visibleUpdates} from '../web/socialDisplay.js'

// Synthetic inbox only. No account, browser storage or network needed.
function igDelivery(){
  const code=readFileSync(new URL('../HubDesktop/instagram-sync.js',import.meta.url),'utf8')
  const now=Date.now(),owner={id:'123456',interop_messaging_user_fbid:'111111'},peer={id:'888888',interop_messaging_user_fbid:'222222'}
  const scope={viewer:owner.id,rows:[{key:'777777',fbid:'666666',since:now-86400000}]}
  const thread={thread_key:'777777',thread_fbid:'666666',viewer_id:owner.id,is_group:false,users:{__refs:['p']},viewer:{__ref:'v'},
    __IGDInbox__slide_messages_connection:{__ref:'conn'},last_activity_timestamp_ms:String(now)}
  const records={p:peer,v:owner,tr:thread,conn:{edges:{__refs:[]}}}
  for(let i=0;i<5;i++){
    records.conn.edges.__refs.push('edge'+i)
    records['edge'+i]={node:{__ref:'m'+i}}
    records['m'+i]={id:'id-'+i,sender_fbid:i===1?owner.interop_messaging_user_fbid:peer.interop_messaging_user_fbid,
      __typename:'SlideMessage',timestamp_ms:String(now-i*1000),content_type:'TEXT',text_body:'same',content:{__ref:'text'+i}}
    records['text'+i]={__typename:'SlideMessageText',text_body:'same'}
  }
  records.m3.timestamp_ms=String(now-86400001)
  records.m4.expiration_timestamp_ms='1'
  const env={getStore:()=>({getSource:()=>({get:key=>records[key]})})}
  const item={memoizedProps:{viewerThreadRef:{__id:'tr',thread_key:'777777',thread_fbid:'666666'}},
    dependencies:{firstContext:{memoizedValue:{environment:env}}}}
  const row={isConnected:true,closest:()=>null,getClientRects:()=>[{}],__reactFiber$mock:{
    memoizedProps:{threadKeyForSelection:'777777',threadFbidForSelection:'666666'},return:item}}
  row.__reactFiber$mock.stateNode=row
  const window={};window.top=window
  const document={hidden:true,querySelector:()=>null,querySelectorAll:()=>[row]}
  const location={href:'https://www.instagram.com/direct/inbox/'}
  const read=()=>JSON.parse(JSON.stringify(runInNewContext(code+'(scope)',{scope,window,document,location})))
  return {read,scope,document,location,peer,thread,records}
}
test('IG uses only already loaded text from the one verified sender, keeping distinct IDs',()=>{
  const {read,scope,records}=igDelivery()
  assert.deepEqual(read()[0].entries.map(x=>x.uid),['id-0','id-2'])
  // The viewer's own message is returned apart, never among the received ones.
  assert.deepEqual(read()[0].sent.map(x=>[x.uid,x.text]),[['id-1','same']])
  records.m1.is_unsent=true;assert.deepEqual(read()[0].sent,[])
  records.m1.is_unsent=false;records.m1.sender_fbid='333333';assert.deepEqual(read()[0].sent,[])
  records.text2.text_body='ambiguous'
  assert.deepEqual(read()[0].entries.map(x=>x.uid),['id-0'])
  scope.rows[0].since=Date.now()+60000
  assert.deepEqual(read(),[])
})
test('IG joins longer preloaded inbox slices once, never paging or taking messages from other records',()=>{
  const {read,thread,records}=igDelivery()
  records.more={edges:{__refs:['edge0','extra','edge2']}}
  records.extra={node:{__ref:'older'}}
  records.older={...records.m0,id:'extra-older',timestamp_ms:String(Date.now()-120000)}
  records.outside={edges:{__refs:['private']}}
  records.private={node:{__ref:'elsewhere'}}
  records.elsewhere={...records.older,id:'not-this-thread'}
  thread['slide_messages(first:20)']={__ref:'more'}
  thread.other_records={__ref:'outside'}
  assert.deepEqual(read()[0].entries.map(e=>e.uid),['id-0','id-2','extra-older'])
  assert.equal(read()[0].entries.filter(e=>e.latest).length,1)
})
test('IG fails closed on other routes, visible windows, accounts, aliases, groups, businesses and unsupported content',()=>{
  for(const mutate of [
    f=>f.document.hidden=false,f=>f.location.href='https://www.instagram.com/direct/t/777777/',
    f=>f.scope.viewer='other',f=>f.scope.rows[0].fbid='other',f=>f.scope.rows=[],
    f=>f.peer.is_business=true,f=>f.peer.is_verified=true,f=>f.thread.is_group=true,
    f=>f.thread.users.__refs.push('v'),f=>f.thread.last_activity_timestamp_ms='stale',
    f=>f.peer.interop_messaging_user_fbid='111111',f=>f.document.querySelector=()=>({})
  ]){const f=igDelivery();mutate(f);assert.deepEqual(f.read(),[])}
  const f=igDelivery()
  f.records.m0.content_type='PHOTO';f.records.m2.is_unsent=true
  assert.deepEqual(f.read()[0].entries,[])
})

const igBase={source:'instagram',direct:true,conversation:'bound',title:'Same display name',unread:true}
const igStart=new Date(2026,11,27,5,16).valueOf()
const digest=(key,seconds,n=2,extra={})=>({...igBase,key,preview:n+'則新訊息',igSummaryCount:n,at:igStart-seconds*1000,...extra})
const keys=rows=>rows.map(r=>r.item.key)
test('IG count-only rows never recycle an earlier body, including packets from previous desktop versions',()=>{
  const actual={...igBase,key:'old',preview:'earlier content',at:igStart-60000}
  const latest=digest('latest',0,2,{igPreviousKey:actual.key})
  assert.equal(notificationText(latest),'2 則新訊息 · 未提供內文')
  assert.equal(notificationText({...latest,preview:'2+ new messages'}),'2+ 則新訊息 · 未提供內文')
  assert.equal(notificationText(actual),'earlier content')
  for(const fields of [{source:'line'},{source:'messenger'},{windowsAt:igStart},{igSummaryCount:0}]){
    assert.equal(instagramCount({...latest,...fields}),0)
    assert.equal(notificationText({...latest,...fields}),'2則新訊息')
  }
})
test('IG counts are snapshots, not additive. Fold by thread and day and expand in original order',()=>{
  const items=[digest('new',0,4,{unread:false}),digest('another',1,2,{conversation:'other'}),digest('mid',2),digest('first',3000),digest('past',86400)]
  const original=structuredClone(items)
  const timeline=socialTimeline(items)
  const folded=visibleUpdates(timeline,new Set())
  assert.deepEqual(keys(folded),['new','another','past'])
  assert.equal(instagramCount(folded[0].item),4)
  assert.deepEqual(folded[0].updates,{id:'first',latest:'new',older:2,unread:2})
  assert.deepEqual(keys(visibleUpdates(timeline,new Set(['first']))),keys(timeline))
  const [sender]=recentSenders(timeline)
  assert.equal(sender.unread,3)
  assert.equal(sender.unreadItem?.key,'past')
  const [recent]=recentSenders(socialTimeline(items.slice(0,4)))
  assert.equal(recent.unread,2)
  assert.equal(recent.unreadItem,undefined)
  assert.deepEqual(items,original)
})
test('IG preserves repeated real deliveries, separates summary runs, leaves uncertain rows alone',()=>{
  const real=(key,age)=>({...igBase,key,at:igStart-age*1000,preview:'same text'})
  const input=[digest('a',0),digest('b',2),real('x',4),real('y',5),digest('c',6),digest('d',9)]
  const folded=visibleUpdates(socialTimeline(input),new Set())
  assert.deepEqual(keys(folded),['a','x','y','c'])
  assert.equal(folded.filter(r=>notificationText(r.item)==='same text').length,2)
  for(const extra of [{direct:false},{ignored:'manual'},{igGroup:true},{conversation:''},{windowsAt:igStart},{source:'line'},{source:'messenger'}]){
    assert.equal(visibleUpdates(socialTimeline([digest('a',0,2,extra),digest('b',1,2,extra)]),new Set()).length,2)
  }
})

test('coalesced LINE previews show the native count separately from older Hub unread notices',()=>{
  const now=new Date(2026,11,26,22,45)
  const base={source:'line',conversation:'A',direct:true,unread:false,at:+now-60000}
  const newest={...base,key:'inbox-new',nativeCount:3,preview:'last of three'}
  const old={...base,key:'inbox-old',nativeCount:4,preview:'last of four',unread:true,at:+now-120000,dayOnly:true}
  const [sender]=recentSenders(socialTimeline([old,newest],now),now)
  assert.equal(sender.item,newest)
  assert.equal(sender.unreadItem,old)
  assert.equal(sender.unread,1)
  assert.equal(linePreviewNote(newest),'當時 3 則未讀 · 僅末則預覽')
  for(const fields of [{windowsAt:+now},{listOnly:true},{source:'instagram'},{key:'line-1'}])
    assert.equal(linePreviewNote({...newest,...fields}),'')
})

test('LINE sync orders identical instants, counts each reply and removes the obsolete snapshot hint',()=>{
  const t=Date.now()
  const item={source:'line',conversation:'person',direct:true,unread:true,at:t,sourceAt:t-2000,
    preview:'same',lineSync:'synced',nativeCount:3}
  const group=socialTimeline([1,3,2].map(lineOrder=>({...item,key:'inbox-'+lineOrder,lineOrder})))
  assert.deepEqual(group.map(r=>r.item.lineOrder),[3,2,1])
  assert.equal(recentSenders(group)[0].unread,3)
  assert.equal(linePreviewNote(group[0].item),'')
  for(const lineSync of ['pending','partial','preview'])assert.ok(linePreviewNote({...item,lineSync}))
})

test('time hints distinguish a platform instant, Windows receipt, observation and coarse labels',()=>{
  const now=Date.now()
  const text=socialTimeHint({nativeAt:now-60000,windowsAt:now-30000,firstSeenAt:now})
  assert.match(text,/平台時間.*\nWindows 通知抵達.*\nHub 首次記錄/)
  assert.match(socialTimeHint({observed:true,estimated:true,firstSeenAt:now}),/首次看到/)
  assert.match(socialTimeHint({nativeAt:now,screenClock:true,resolution:60}),/LINE 列表時分（文字辨識）/)
  assert.match(socialTimeHint({estimated:true,sourceAt:now-3600000}),/相對時間推算/)
  assert.match(socialTimeHint({dayOnly:true}),/只提供日期/)
  assert.match(socialTimeHint({imported:true,at:now}),/無法確認/)
})

test('source time, not native unread or import order, determines the five latest senders',()=>{
  const now=new Date(2026,10,16,20,0)
  const make=(source,conversation,minutes,unread=false)=>({source,conversation,direct:true,at:+now-minutes*60000,key:conversation,unread})
  const list=[make('line','l',200,true),{...make('messenger','m',0),sourceAt:+now-3600000,estimated:true,imported:true,listOnly:true},
    {...make('instagram','i',2),imported:true,sourceAt:+now-60000,listOnly:true},make('threads','t',14),make('line','old',400,true),
    {...make('line','old-import',0,true),sourceAt:+now-60000000,imported:true},
    {...make('messenger','late-alert',1,true),sourceAt:+now-65000000,estimated:true}]
  const order=()=>recentSenders(socialTimeline(list,now),now)
  assert.deepEqual(order().map(r=>r.item.key),['i','t','m','l','old'])
  assert.match(order()[2].stamp,/約/)
  list.forEach(r=>r.unread=!r.unread)
  assert.deepEqual(order().map(r=>r.item.key),['i','t','m','l','old'])
})

test('IG list keeps verified titles beyond the fourth row, including title-only links, without opening anything',()=>{
  const code=readFileSync(new URL('../HubDesktop/inbox-list.js',import.meta.url),'utf8')
  const location=new URL('https://www.instagram.com/direct/inbox/')
  const window={};window.top=window
  const visible={isConnected:true,getClientRects:()=>[1],closest:()=>null,querySelector:()=>null}
  const anchors=Array.from({length:19},(_,i)=>{
    const label={...visible,innerText:'Person '+i,getBoundingClientRect:()=>({left:72,top:10})}
    return {...visible,origin:i===18?'https://other.invalid':location.origin,pathname:'/direct/t/'+(i+1)+'/',
      getBoundingClientRect:()=>({top:0,left:0,bottom:72,height:72,width:330}),
      closest(q){return q==='a[href]'||q==='[role=navigation]'?this:null},
      querySelector:q=>q==='img'?{}:null,
      querySelectorAll:q=>q==='[dir=auto]'?[label]:q==='img'?[{}]:[]}
  })
  const document={hidden:true,head:{querySelector:()=>null},querySelectorAll:q=>q.includes('href')?anchors:[]}
  const run=()=>runInNewContext(code,{location,window,document})
  const result=run()
  assert.equal(result.rows.length,0)
  assert.equal(result.identities.length,18)
  assert.equal(result.identities[17].id,'/direct/t/18')
  assert.equal(result.identities[17].title,'Person 17')
  document.hidden=false;assert.equal(run().state,'route')
  document.hidden=true;location.pathname='/direct/t/18/';assert.equal(run().state,'route')
})

test('IG button IDs require agreement inside the same inbox row, without visiting a thread',()=>{
  const code=readFileSync(new URL('../HubDesktop/inbox-list.js',import.meta.url),'utf8')
  const location=new URL('https://www.instagram.com/direct/inbox/'),window={}
  window.top=window
  function item(text,top){
    return {isConnected:true,getClientRects:()=>[1],innerText:text,contains(x){return this===x},
      querySelector:()=>null,closest:()=>null,childElementCount:0,
      getBoundingClientRect:()=>({left:70,top,right:150,width:80,height:14,bottom:top+14})}
  }
  const parts=[item('Test',10),item('你：sent',34)]
  const button={...item('',0),closest:q=>q==='[role=navigation]'?{}:null,
    getBoundingClientRect:()=>({top:0,left:0,right:320,width:320,height:72,bottom:72}),
    querySelectorAll:q=>q==='[dir=auto]'?parts:[]}
  const fb='12345678912345678',key='98765432112345678'
  const ref={thread_key:key,thread_fbid:fb}
  const list={key:fb,memoizedProps:{}}
  button.__reactFiber$fixture={stateNode:button,memoizedProps:{threadFbidForSelection:fb,threadKeyForSelection:key},
    return:{memoizedProps:{viewerThreadRef:ref},return:list}}
  const viewer={textContent:JSON.stringify(['PolarisViewer',[],{data:{other:{id:'9876543'},id:'1234567'}}])}
  const document={hidden:true,head:{querySelector:()=>null},querySelectorAll:q=>q.includes('data-sjs')?[viewer]:q.includes('href')?[button]:[]}
  const run=()=>runInNewContext(code,{location,window,document,getComputedStyle:()=>({fontWeight:'400'})})
  const parsed=run()
  assert.equal(parsed.viewer,'1234567')
  assert.equal(parsed.rows[0].id,'/direct/t/'+fb)
  assert.equal(parsed.rows[0].alt,'/direct/t/'+key)
  assert.equal(parsed.rows[0].incoming,false)
  const label=item('1 天前',34),instant=Date.now()-97200000
  parts.push(label);button.contains=x=>parts.includes(x)
  const activity={last_activity_timestamp_ms:String(instant)}
  list.memoizedProps.viewerThreadRef=activity
  label.__reactFiber$fixture={stateNode:label,memoizedProps:{timestampMsString:String(instant)}}
  assert.equal(run().rows[0].timestamp,new Date(instant).toISOString())
  assert.equal(run().rows[0].incoming,false)
  for(const [text,own] of [['你：sent','sent'],['You: 好，7: 30 見','好，7: 30 見'],['草稿：later',undefined],['Draft: later',undefined],
      ['你傳送了一張相片。',undefined],['你可以嗎',undefined],['你：',undefined]]){
    parts[1].innerText=text
    assert.equal(run().rows[0].sent,own,text)
  }
  parts[1].innerText='hello'
  assert.equal(run().rows[0].incoming,true)
  assert.equal(run().rows[0].sent,undefined)
  activity.last_activity_timestamp_ms=String(instant+2000)
  assert.equal(run().rows[0].timestamp,'ago:86400')
  activity.last_activity_timestamp_ms=label.__reactFiber$fixture.memoizedProps.timestampMsString=String(Date.now()+120000)
  assert.equal(run().rows[0].timestamp,'ago:86400')
  parts.pop();assert.equal(run().rows[0].timestamp,'')
  ref.thread_key='5555555';assert.equal(run().rows[0].id,'Test')
  ref.thread_key=key;list.key=key;assert.equal(run().rows[0].id,'Test')
  delete button.__reactFiber$fixture;assert.equal(run().rows[0].id,'Test')
})

test('Messenger observes intermediate text, emoji, unread bursts and same-tick order, not route changes',()=>{
  const code=readFileSync(new URL('../HubDesktop/inbox-list.js',import.meta.url),'utf8')
  const location=new URL('https://www.facebook.com/messages/')
  const window={};window.top=window
  let callback
  class MutationObserver{
    constructor(cb){callback=cb}
    observe(){}
    disconnect(){}
  }
  const box=(top=38)=>({left:55,top,right:187,height:16,width:132,bottom:top+16})
  const element=(innerText,top)=>({nodeType:1,innerText,isConnected:true,childElementCount:0,getClientRects:()=>[1],
    getBoundingClientRect:()=>box(top),closest:()=>null,querySelector:()=>null,contains:()=>false,getAttribute:()=>null})
  const label=element('Peer',10),leaf=element('old',38),clock=element('剛剛',38)
  const row={...element(''),origin:location.origin,pathname:'/messages/e2ee/t/123/',
    getBoundingClientRect:()=>({left:0,top:0,bottom:70,width:360,height:70,right:360}),
    closest:q=>q==='a[href]'||q.includes('/messages/')?row:null,
    querySelectorAll:q=>q==='[dir=auto]'?[label,leaf,clock]:[]}
  leaf.closest=q=>q.includes('/messages/')?row:null
  const body={nodeType:3,nodeValue:'old',parentElement:leaf}
  leaf.childNodes=[body];leaf.firstChild=body
  const document={hidden:true,body:{},head:{querySelector:()=>null},querySelectorAll:q=>q.includes('href')?[row]:[]}
  const ctx={window,document,location,MutationObserver,getComputedStyle:()=>({fontWeight:'700'})}
  const poll=()=>runInNewContext(code,ctx)
  const replace=(...texts)=>{
    const records=[]
    for(const text of texts){
      records.push({type:'characterData',target:body,oldValue:body.nodeValue})
      body.nodeValue=leaf.innerText=text
    }
    callback(records)
  }
  assert.equal(poll().messengerEvents.length,0)
  replace('A','B','A')
  replace('You: outgoing')
  replace('third')
  const events=Array.from(poll().messengerEvents)
  assert.deepEqual(events.map(v=>v.preview),['A','B','A','third'])
  assert.equal(new Set(events.map(v=>v.sequence)).size,4)
  assert.equal(poll().messengerEvents.length,0)
  const img={...element(''),tagName:'IMG',alt:'👍',getBoundingClientRect:()=>({width:16,height:16})}
  leaf.querySelector=s=>s==='img[alt]'?img:null;leaf.childNodes.push(img)
  replace('reply')
  const enriched=poll()
  assert.equal(enriched.rows[0].withoutEmoji,'reply')
  assert.equal(enriched.messengerEvents[0].preview,'reply👍')
  img.alt='🤝';replace('reply')
  assert.equal(poll().messengerEvents[0].preview,'reply🤝')
  location.pathname='/messages/e2ee/t/123/'
  replace('blocked')
  assert.equal(poll().state,'route')
  location.pathname='/messages/'
  assert.equal(poll().messengerEvents.length,0)
})

test('hidden inbox classifies timed incoming previews, outgoing drafts and presence without opening chats',()=>{
  const code=readFileSync(new URL('../HubDesktop/inbox-list.js',import.meta.url),'utf8')
  function parse(site,text,age,group=false,attributes={}){
    const location=new URL(site==='instagram'?'https://www.instagram.com/direct/inbox/':site==='messenger'?'https://www.facebook.com/messages/':'https://www.threads.com/messages')
    const window={};window.top=window
    const element=(innerText,top=0)=>({isConnected:true,innerText,childElementCount:0,getClientRects:()=>[1],closest:()=>null,
      querySelector:()=>null,contains(x){return x===this},getBoundingClientRect:()=>({top,left:50,right:200,height:15,width:150,bottom:top+15})})
    const parts=[element('Sample',10),element(text,38)]
    let time=null
    if(age?.includes('T'))time={...element('',38),getAttribute:()=>age}
    else if(age)parts.push({...element(age,38),getAttribute:k=>attributes[k]??null})
    const row={...element(''),origin:location.origin,pathname:'/messages/t/1234/',getBoundingClientRect:()=>({top:0,left:0,right:320,width:320,height:70,bottom:70}),
      closest(q){return q==='a[href]'&&site!=='instagram'?this:null},
      querySelectorAll(q){
        if(q==='[dir=auto]')return parts
        if(q==='time[datetime]'&&time)return [time]
        if(q==='[aria-label],[title]'&&group)return [{...element(''),getAttribute:()=> '群組聊天'}]
        return []
      }}
    const document={hidden:true,head:{querySelector:()=>null},querySelectorAll:q=>q.includes('href')?[row]:[]}
    return runInNewContext(code,{location,window,document,getComputedStyle:()=>({fontWeight:'400'})}).rows[0]
  }
  const messengerMs=Date.now()-7205000
  const fb=(attrs)=>parse('messenger','test','2 小時前',false,attrs)
  assert.equal(fb({'data-timestamp':String(messengerMs)}).timestamp,new Date(messengerMs).toISOString())
  assert.equal(fb({'data-utime':String(Math.floor(messengerMs/1000))}).resolution,0)
  assert.equal(fb({'data-timestamp':String(messengerMs),'data-utime':String(messengerMs+58000)}).timestamp,'ago:7200')
  const iso=new Date(messengerMs).toISOString()
  assert.equal(fb({'data-message-timestamp-ms':String(messengerMs)}).timestamp,iso)
  assert.equal(fb({'data-tooltip-content':iso}).timestamp,iso)
  assert.equal(fb({title:iso.slice(0,-1)}).timestamp,'ago:7200')
  assert.equal(fb({title:'上線 '+iso}).timestamp,'ago:7200')
  assert.equal(fb({title:iso,'data-timestamp-ms':String(messengerMs+1)}).timestamp,'ago:7200')
  assert.equal(fb({'data-timestamp-ms':String(Math.floor(messengerMs/1000))}).timestamp,'ago:7200')
  assert.equal(fb({'data-timestamp':String(Date.now()+60000)}).resolution,3600)
  for(const site of ['instagram','threads','messenger']){
    const r=parse(site,'嗨','2 小時前')
    assert.equal(r.incoming,true);assert.equal(r.unread,false);assert.equal(r.marked,false);assert.equal(r.timestamp,'ago:7200')
    for(const s of ['你：hello','You sent a photo','你分享了一則貼文','草稿：等等','2 分鐘前上線','Active now'])
      assert.equal(parse(site,s,'1m').incoming,false)
    assert.equal(parse(site,'你好','3 days ago').timestamp,'ago:259200')
    for(const s of ['你可以幫忙嗎？','你在嗎','You should see this'])
      assert.equal(parse(site,s,'5分鐘前').incoming,true)
    assert.equal(parse(site,'Hello','2026-10-08T02:00:00Z').incoming,true)
    assert.equal(parse(site,'1 小時前',null).incoming,false)
    assert.equal(parse(site,'Hello','3週',true).incoming,false)
  }
})

test('five direct senders stay after read, group notices never displace them, and new senders move to the top',()=>{
  const now=new Date(2026,11,26,11,9)
  const row=(source,id,order,extra={})=>({source,title:'Alex',direct:true,conversation:id,key:'n'+order,at:+now-order*60000,unread:true,...extra})
  const items=[row('line','same',8),row('line','a',2),row('instagram','same',3),row('threads','t',4),
    row('line','same',1,{unread:false}),row('messenger','m',0),row('line',null,-1),row('line','blocked',-2,{ignored:'manual'}),
    row('line','same',10),row('threads','late',5),row('line','other',11)]
  items.push(row('line','group',-3,{direct:false}),row('threads','unknown',-4,{direct:undefined}))
  const latest=()=>recentSenders(socialTimeline(items,now),now)
  const chats=latest()
  assert.deepEqual(chats.map(c=>c.id),['messenger/m','line/same','line/a','instagram/same','threads/t'])
  assert.equal(chats[1].item.key,'n1')
  assert.equal(chats[1].unread,2)
  assert.equal(chats[1].unreadItem.key,'n8')
  assert.equal(chats[1].unreadItem.source,'line')
  assert.equal(chats[3].unreadItem,undefined)
  assert.equal(chats[3].unread,1)
  items.forEach(x=>x.unread=false)
  assert.deepEqual(latest().map(c=>c.id),chats.map(c=>c.id))
  assert.ok(latest().every(c=>!c.unread))
  assert.ok(latest().every(c=>!c.unreadItem))
  items.push(row('line','a',-5))
  assert.deepEqual(latest().map(c=>c.id),['line/a','messenger/m','line/same','instagram/same','threads/t'])
  items.push(row('threads','new',-6))
  assert.deepEqual(latest().map(c=>c.id),['threads/new','line/a','messenger/m','line/same','instagram/same'])
  assert.equal(recentSenders(socialTimeline(items.filter(i=>!i.direct),now),now).length,0)
})

test('isolate styled letters and their point without rewriting the sender name',()=>{
  const display='小明 · 𝑇𝑒𝑠𝑡ִ ❤️'
  const runs=socialRuns(display)
  assert.deepEqual(runs.map(r=>r.kind),['','math-name','point','','emoji'])
  assert.equal(runs.map(r=>r.text).join(''),display)
  assert.equal(socialInitial('小明'),'小')
  assert.equal(socialInitial('alex'),'A')
  assert.equal(socialInitial('𝑇𝑒𝑠𝑡ִ'),'𝑇')
  for(const emoji of ['👩🏽‍💻','👨‍👩‍👧‍👦','❤️','1️⃣','🇹🇼','👍🏿']){
    assert.equal(socialInitial(emoji+' A'),emoji)
    assert.deepEqual(socialRuns(emoji),[{kind:'emoji',text:emoji}])
  }
})

test('group by local day across platforms, retaining receipt order for date-only ties',()=>{
  const now=new Date(2026,0,1,16,0)
  const at=(day,hour)=>+new Date(2026,0,day,hour,0)
  const items=[
    {key:'line-a',imported:true,at:at(1,8),sourceAt:at(0,0),dayOnly:true},
    {key:'missing',imported:true,at:at(1,15)},
    {key:'line-b',imported:true,at:at(1,9),sourceAt:at(0,0),dayOnly:true},
    {key:'ig',at:at(1,10)},
    {key:'messenger',at:at(0,23)},
    {key:'threads',imported:true,at:at(1,14),sourceAt:at(1,13)}
  ]
  const result=socialTimeline(items,now)
  assert.deepEqual(result.map(r=>r.item.key),['threads','ig','messenger','line-b','line-a','missing'])
  assert.equal(result.filter(r=>r.heading).length,3)
  assert.match(result[0].heading,/今天/)
  assert.equal(result[1].gap,true)
  assert.match(result[2].heading,/昨天/)
  assert.equal(result[3].clock,'僅日期')
  assert.equal(result[5].clock,'時間不詳')
  assert.equal(items[0].key,'line-a')
  assert.equal(items[0].at,at(1,8))
})
