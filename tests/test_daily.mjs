// 日常使用的規則：側欄最後一句、未送出的訊息、原文直送的限制。不開瀏覽器，只用虛構內容。
import test from 'node:test'
import assert from 'node:assert/strict'
import {ref} from 'vue'
import {preview,shortTime,unsent,retryable,putBackText,joinDraft,directBlock,lineFor,groupLine,stateText,receipts,arrange} from '../web/daily.js'
import {useLayout,initial,orderRows,reordered} from '../web/organize.js'
test('manual order survives new messages and keeps pinned rooms separate',()=>{
  const ids=['dot','muse','duet']
  const list=ids.map((id,i)=>({id,latest:3-i}))
  const order=reordered(ids,[],'duet','dot',false)
  assert.deepEqual(order,['duet','dot','muse'])
  list[1].latest=30
  assert.deepEqual(orderRows(list,[],order).map(v=>v.id),order)
  assert.deepEqual(orderRows(list,[],undefined).map(v=>v.id),['muse','dot','duet'])
  assert.deepEqual(orderRows(list,['muse'],order).map(v=>v.id),['muse','duet','dot'])
  assert.equal(reordered(ids,['dot'],'dot','duet',true),null)
  assert.equal(reordered(ids,[],'dot','foreign',true),null)
  assert.deepEqual(reordered(ids,[],'dot','duet',true),['muse','duet','dot'])
})
import {agentStatus} from '../web/status.js'
import {channelHint,channelModes,discussionLabel} from '../web/daily.js'
import {recipients,omitMember} from '../web/mentions.js'

test('全體標記限可用成員，拒絕和未送出不得被全員重送',()=>{
  const members=['dot','duet','muse'].map(id=>({id,name:id,access:id==='dot'?'deny':'ask'}))
  for(const text of ['＠ALL 資料','@all @Duet @all 一次','@all請回答']){
    assert.deepEqual(recipients(text,members).map(m=>m.id),['duet','muse'])
  }
  assert.deepEqual(recipients('a@all.example @@all @all-else @all2',members),[])
  assert.equal(recipients('@all @Dot',members).some(a=>a.access==='deny'),true)
  assert.equal(omitMember('@all 主題','duet',members),'@dot @muse 主題')
  const m={mode:'group',author:'me',status:{dot:'dot_replied',duet:'native_unavailable',muse:'native_replied'},body:'@all 主題'}
  assert.equal(putBackText(m),'@Duet 主題')
  assert.equal(retryable(m),false)
})

test('顯示含首輪的總上限，點名一位不啟動互評',()=>{
  const room={participation:'free',members:['dot','duet','muse'],roundLimit:3}
  assert.match(channelHint(room,'一起討論',x=>x),/最多 3 輪/)
  assert.match(channelHint(room,'@all',x=>x),/最多 3 輪/)
  assert.doesNotMatch(channelHint(room,'@Duet only',x=>x),/互評/)
  assert.match(discussionLabel({number:2,cap:3,state:'quiet'}),/第 2 .*無新意見/)
  assert.match(discussionLabel({number:3,cap:3,state:'limit'}),/已達上限/)
})

test('頻道提示和收件狀態分清楚未通知、略過和未確認送達',()=>{
  const names=a=>a, room={members:['dot','muse']}
  const hint=(participation,text)=>channelHint({...room,participation},text,names)
  assert.equal(Object.keys(channelModes).length,4)
  assert.match(hint('passive','@dot'),/不通知/)
  assert.match(hint('mention','a@dot.com'),/不通知/)
  assert.equal(hint('free','＠Dot @dot'), '請 dot 回答')
  assert.match(hint('free','筆記'),/略過/)
  assert.match(hint('all','@dot'),/dot、muse/)
  assert.match(hint('mention','@all'),/dot、muse/)
  assert.match(hint('free','@duet'),/不在頻道/)
  const rows=receipts({dot:'channel_pass',duet:'native_replied',muse:'native_unconfirmed'},{channel:true,names})
  assert.deepEqual(rows.map(r=>r.kind),['pass','done','unconfirmed'])
})

const mine=(status,more={})=>({id:'m1',author:'me',body:'請看這題',mode:'dm',files:[],parent:null,status,...more})

test('last line drops Markdown marks and stays on one line',()=>{
  assert.equal(preview('## 結論\n\n**先做** `A`，再看 [說明](https://example.org)\n\n- 一\n- 二'),'結論 先做 A，再看 說明 一 二')
  assert.equal(preview('|項目|值|\n|---|---|\n|R|10|'),'項目 值 R 10')
  assert.equal(preview('> 引言\n\n1. 第一步'),'引言 第一步')
  assert.equal(preview('```hub-figure\n{"type":"plot"}\n```\n\n如圖'),'〔圖〕 如圖')
  assert.equal(preview('**重點：**先存檔'),'重點：先存檔')
  assert.equal(preview('**沒有收尾的粗體'),'沒有收尾的粗體')
  assert.equal(preview('`f(**kwargs)` 是 2**3'),'f(**kwargs) 是 2**3')
  assert.equal(preview('snake_case_name 和 3 * 4 * 5'),'snake_case_name 和 3 * 4 * 5')
  assert.equal(preview('字'.repeat(500)).length,120)
  assert.equal(preview(null),'')
})

test('time is short: clock today, then yesterday, then date',()=>{
  const now=new Date(2026,11,22,9,30).getTime()
  assert.equal(shortTime(new Date(2026,11,22,8,5).getTime(),now),'08:05')
  assert.equal(shortTime(new Date(2026,11,21,23,59).getTime(),now),'昨天')
  assert.equal(shortTime(new Date(2026,10,3,12,0).getTime(),now),'11/3')
  assert.equal(shortTime(new Date(2025,10,3,12,0).getTime(),now),'2025/11/3')
})

test('unsent covers only states where nothing left the Hub',()=>{
  for(const s of ['native_expired','native_failed','dot_expired','dot_draft'])assert.deepEqual(unsent(mine({duet:s})),['duet'],s)
  for(const s of ['native_uncertain','dot_uncertain','native_cancelled','dot_cancelled',
    'native_queue','native_waiting','native_replied','failed','replied'])assert.deepEqual(unsent(mine({duet:s})),[],s)
  assert.deepEqual(unsent({...mine({dot:'dot_expired'}),author:'guest'}),[])
  assert.deepEqual(unsent({...mine({dot:'dot_expired'}),body:null}),[])
})

test('retry repeats only a plain question nobody received',()=>{
  assert(retryable(mine({muse:'native_expired'})))
  assert(retryable(mine({dot:'dot_expired',duet:'native_expired'},{mode:'group',body:'@Dot @Duet 比較'})))
  for(const s of ['native_uncertain','dot_uncertain','native_cancelled'])assert(!retryable(mine({muse:s})),s)
  assert(!retryable(mine({dot:'dot_expired',duet:'native_uncertain'},{mode:'group'})))
  assert(!retryable(mine({dot:'dot_expired',codex:'replied'},{mode:'group'})))
  assert(!retryable(mine({dot:'dot_expired'},{files:[{id:'f'}]})))
  assert(!retryable(mine({dot:'dot_expired'},{parent:'m0'})))
  assert(!retryable(mine({})))
})

test('put back gives text only, and never asks again an agent that may have it',()=>{
  assert.equal(putBackText(mine({muse:'native_expired'})),'請看這題')
  assert.equal(putBackText(mine({muse:'native_uncertain'})),'')
  const both=mine({dot:'dot_expired',duet:'native_uncertain',codex:'replied'},{mode:'group',body:'@Dot 請和 @Duet、＠Codex 比較'})
  assert.equal(putBackText(both),'@Dot 請和 Duet、Codex 比較')
})

test('put back never replaces a draft',()=>{
  assert.equal(joinDraft('','問題'),'問題')
  assert.equal(joinDraft('  \n','問題'),'問題')
  assert.equal(joinDraft('打到一半','問題'),'打到一半\n\n問題')
  assert.equal(joinDraft('打到一半\n\n問題','問題'),'打到一半\n\n問題')
  assert.equal(joinDraft('字'.repeat(7990),'這一段放不下了啊啊啊啊啊'),null)
})

test('direct delivery blocks attachments and quotes before anything is uploaded',()=>{
  const base={targets:['dot'],direct:['dot'],mode:'group',files:0,quote:false}
  assert.equal(directBlock(base),null)
  assert.deepEqual(directBlock({...base,files:2}),{agents:['dot'],files:true,quote:false})
  assert.deepEqual(directBlock({...base,quote:true}),{agents:['dot'],files:false,quote:true})
  assert.equal(directBlock({...base,files:1,mode:'blind'}),null)
  assert.equal(directBlock({...base,files:1,direct:['muse']}),null)
  assert.deepEqual(directBlock({...base,files:1,targets:['codex','dot','duet'],direct:['duet','dot']}).agents,['dot','duet'])
})

test('sidebar line prefers trouble, then waiting, then offline, then the last sentence',()=>{
  const last={id:'m9',author:'muse',body:'**好**，明天見',ts:new Date(2026,11,22,8,5).getTime()}
  const now=new Date(2026,11,22,9,0).getTime()
  const line=o=>lineFor({id:'muse',last,inbox:[],outbox:[],offline:'',now,...o})
  assert.deepEqual(line(),{text:'好，明天見',time:'08:05',tone:''})
  assert.equal(line({last:{...last,author:'me'}}).text,'你：好，明天見')
  assert.deepEqual(line({offline:'需要重新登入'}),{text:'需要重新登入',time:'08:05',tone:'off'})
  const wait={mid:'m9',agent:'muse',state:'native_waiting'},bad={mid:'m9',agent:'muse',state:'native_expired',kind:'issue'}
  assert.deepEqual(line({offline:'x',outbox:[wait]}),{text:'等待回覆',time:'08:05',tone:'wait'})
  assert.deepEqual(line({offline:'x',outbox:[wait],inbox:[bad]}),{text:'未送出',time:'08:05',tone:'bad'})
  assert.equal(line({inbox:[{...bad,mid:'older'}]}).text,'好，明天見')
  assert.deepEqual(line({last:null}),{text:'還沒有訊息',time:'',tone:''})
})

test('group line shows who is there, or that something waits for the owner',()=>{
  const now=new Date(2026,11,22,9,0).getTime(),latest=new Date(2026,11,21,9,0).getTime()
  const line=o=>groupLine({id:'g1',latest,inbox:[],members:'小安、Muse',now,...o})
  assert.deepEqual(line(),{text:'小安、Muse',time:'昨天',tone:''})
  assert.deepEqual(line({inbox:[{room:'g1',kind:'approve'}]}),{text:'等你確認',time:'昨天',tone:'wait'})
  assert.equal(line({inbox:[{room:'g1',kind:'tool'}]}).text,'等你確認')
  assert.equal(line({inbox:[{room:'other',kind:'tool'},{room:'g1',kind:'issue'}]}).text,'小安、Muse')
  assert.deepEqual(line({latest:null,members:''}),{text:'只有你',time:'',tone:''})
})

test('every state the Hub can store has a short label',()=>{
  const all=['tool_approval','approval','preparing','declined','interrupted','demo','queued','answer','pending','sending','delivered','read','working','replied','sent','failed','expired','cancelled',
    ...['queue','preparing','sending','waiting','read','replied','uncertain','failed','expired','cancelled'].map(x=>'native_'+x),
    ...['queue','preparing','sending','waiting','cancelled','read','replied','draft','uncertain','expired','check'].map(x=>'dot_'+x)]
  for(const s of all)assert(/^[^a-z_]{2,8}$/.test(stateText(s)),s+' '+stateText(s))
  assert.equal(stateText('something_new'),'狀態不明')
})

test('receipts disappear once answered and stay loud when nothing was sent',()=>{
  const names=a=>({muse:'Muse',dot:'Dot',duet:'Duet',codex:'Codex'})[a]
  const dm=s=>receipts({muse:s},{dm:true,names}),group=status=>receipts(status,{dm:false,names})
  for(const s of ['replied','native_replied','dot_replied','sent','demo','approval','tool_approval'])assert.deepEqual(dm(s),[],s)
  assert.equal(dm('native_queue')[0].text,'傳送中')
  assert.equal(dm('native_waiting')[0].text,'等待回覆')
  assert.deepEqual([dm('native_expired')[0].text,dm('native_expired')[0].tone],['未送出','unsent'])
  assert.equal(dm('dot_draft')[0].text,'未送出，Dot 可能留有草稿')
  // 不確定有沒有送到時，畫面上一定要看得到「先別重送」，不能只藏在提示裡。
  for(const s of ['native_uncertain','dot_uncertain']){
    assert.match(dm(s)[0].text,/先別重送/,s);assert.equal(dm(s)[0].tone,'failed',s)}
  assert.deepEqual(group({dot:'dot_waiting',muse:'native_waiting',codex:'replied'}).map(r=>r.text),['等待 Dot、Muse 回覆'])
  assert.deepEqual(group({dot:'dot_expired',duet:'native_uncertain'}).map(r=>r.text),['沒有送到 Dot','無法確認 Duet 的回覆，先別重送'])
})

test('messages in a row read as one turn, and a reply right below its question needs no quote',()=>{
  const at=(h,m)=>new Date(2026,11,22,h,m).getTime()
  const say=(id,author,ts,parent=null)=>({id,author,ts,parent,mode:'dm',quote:parent?{author:'me',body:'x'}:undefined})
  const flat=list=>arrange(list).map(x=>[x.day,x.first,x.last,x.quote].map(Number).join(''))
  assert.deepEqual(flat([say('q','me',at(9,0)),say('a','muse',at(9,1),'q')]),['1110','0110'])
  assert.deepEqual(flat([say('a','me',at(9,0)),say('b','me',at(9,2)),say('c','me',at(9,20))]),['1100','0010','0110'])
  // 兩題一起問時，回答不在題目正下方，要保留引用。
  assert.deepEqual(arrange([say('q1','me',at(9,0)),say('q2','me',at(9,1)),say('a1','muse',at(9,2),'q1'),say('a2','muse',at(9,3),'q2')]).map(x=>x.quote),[false,false,true,true])
  // 多位 Agent 接連回答同一題，都算緊接在題目下方。
  assert.deepEqual(arrange([say('q','me',at(9,0)),say('a','dot',at(9,1),'q'),say('b','muse',at(9,2),'q')]).map(x=>x.quote),[false,false,false])
  // 自己主動引用的一律顯示。
  assert.equal(arrange([say('a','muse',at(9,0)),say('b','me',at(9,1),'a')])[1].quote,true)
  const next=arrange([say('a','me',at(23,59)),{...say('b','me',at(23,59)+120000)}])
  assert.deepEqual([next[0].last,next[1].day,next[1].first],[true,true,true])
})

test('Dot, Duet and Muse sit in the private section below the rooms, latest first',()=>{
  const saved={sections:[{id:'rooms',name:'聊天室'},{id:'direct',name:'私訊'}],map:{},pins:[],collapsed:[]}
  globalThis.localStorage={getItem:()=>JSON.stringify(saved),setItem(){}}
  const dm=(id,latest)=>({id,name:id,kind:'dm',latest,unread:1,members:[id]})
  const rooms=ref([{id:'g1',name:'g',kind:'group',latest:1},dm('dot',2),dm('duet',5),dm('muse',9)])
  const read=()=>useLayout(rooms).sections.value.map(s=>[s.id,s.list.map(r=>r.id),s.closed])
  assert.deepEqual(read(),[['rooms',['g1'],false],['direct',['muse','duet','dot'],false]])
  assert.deepEqual(useLayout(rooms).all.value.map(r=>r.id),['g1','dot','duet','muse'])
  // 自己排過的分類、置頂和收合照舊有效。
  Object.assign(saved,{map:{duet:'rooms'},pins:['dot'],collapsed:['direct']})
  assert.deepEqual(read(),[['rooms',['duet','g1'],false],['direct',['dot','muse'],true]])
})

test('a room without its own icon uses the first readable character of its name',()=>{
  assert.equal(initial('旅行規劃'),'旅')
  assert.equal(initial('「小工具」開發'),'小')
  assert.equal(initial('  #ic design'),'I')
  assert.equal(initial('🎧 音樂'),'🎧')
  assert.equal(initial('…'),'…')
})

test('connection status is one short word, with a reason only when the owner must act',()=>{
  const see=(a,agent)=>agentStatus(a,{ready:true,agent})
  const native=state=>({native:{enabled:true,state}}),dot=(state,more)=>({direct:{enabled:true,state,...more}})
  assert.deepEqual(see('muse',native('standby')),{text:'待命',tone:'ok',detail:''})
  assert.equal(see('muse',native('login')).text,'需要重新登入')
  for(const s of ['draft','blocked','wrong','occupied','verification','unpaired','login','unsupported','fault','not_listed']){
    const v=see('duet',native(s));assert.equal(v.tone,'warn',s);assert(v.detail.length>5,s);assert(v.text.length<=8,s)}
  assert.equal(see('dot',dot('ready')).tone,'ok')
  assert.equal(see('dot',dot('offline')).tone,'warn')
  assert.equal(see('dot',dot('offline',{worker:'starting'})).tone,'idle')
  assert.equal(see('dot',dot('offline',{worker:'login'})).text,'需要重新登入')
  // Off until the owner connects it. That is a choice, not a fault.
  assert.deepEqual(see('dot',{direct:{enabled:false}}),{text:'還沒連接',tone:'idle',detail:''})
  assert.equal(see('muse',{}).text,'還沒連接')
  assert.equal(agentStatus('muse',{ready:false,agent:native('standby')}).tone,'off')
  assert.equal(see('codex',{}),null)
})
