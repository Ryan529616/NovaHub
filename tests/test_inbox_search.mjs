import test from 'node:test'
import assert from 'node:assert/strict'
import {searchMessages,highlightParts,readingOrder,unpackPhoto} from '../web/inboxSearch.js'
import {sourceReport,diagnosticSummary} from '../web/inboxDiagnostics.js'
import {socialTimeline,conversationRows} from '../web/socialDisplay.js'
import {sourceHealth} from '../web/inboxHealth.js'

const now=new Date(2026,11,28,15),base=+now
const item=(source,n,preview,extra={})=>({source,key:'inbox-'+n,title:'Ｋai',preview,at:base-n*60000,conversation:'one',direct:true,...extra})
const rows=[item('line',1,'看海 🧑‍🚀',{unread:true}),item('line',2,'舊 preview',{lineBody:'星期六 看海',remindAt:base}),
  item('threads',3,'看海',{unread:true}),item('messenger',4,'看海',{ignored:'promotion'}),
  item('instagram',5,'看海',{igBody:'Another day 看海'}),item('instagram',6,'2 new messages',{igSummaryCount:2})]
const ordered=socialTimeline(rows,now)
const search=(query,opts={})=>searchMessages(ordered,{query,now,...opts})
test('hits are per message, normalized across apps and bounded by source, tab and precise identity',()=>{
  assert.deepEqual(search('kai　看海').map(r=>r.hit),['inbox-1','inbox-2','inbox-3','inbox-5'])
  assert.equal(search('看海',{source:'line'}).length,2)
  assert.equal(search('看海',{tab:'unread'}).length,2)
  assert.equal(search('看海',{tab:'later'}).length,1)
  assert.equal(search('看海',{tab:'ignored'}).length,1)
  assert.equal(search('preview').length,0)
  assert.equal(search('2 new').length,0)
  assert.equal(search('新訊息').length,0)
  assert.equal(search('星期六')[0].id,'line/one')
  assert.notEqual(search('看海')[0].id,search('看海')[2].id)
  assert.equal(search('  ').length,0)
  assert.equal(rows[0].unread,true)
})
test('local calendar cutoffs exclude undated imports, do not promote a LINE caption to a message',()=>{
  const supplied=[item('line',9,'already read',{lineCaption:{text:'list only',at:base}}),
    item('instagram',10,'already read',{imported:true}),item('threads',11,'already read',{at:+new Date(2026,11,22)}),
    item('threads',12,'already read',{at:+new Date(2026,11,21,23,59)})]
  const all=socialTimeline(supplied,now)
  const captions=new Map(conversationRows(all).filter(r=>r.item.listCaption).map(r=>[r.item.key,r.item.listCaption]))
  const hits=(query,days=0,tab='all')=>searchMessages(all,{query,days,now,tab,captions})
  assert.equal(hits('already').length,4)
  assert.equal(hits('already',7).length,2)
  assert.equal(hits('already',1).length,1)
  assert.equal(hits('list')[0].caption,true)
  assert.equal(hits('list',0,'unread').length,0)
  assert.equal(supplied[0].listCaption,undefined)
  const timeline=readingOrder(all)
  assert.equal(timeline.filter(r=>r.heading).length,4)
  assert.deepEqual(timeline.map(r=>r.item.key),all.map(r=>r.item.key).reverse())
})
test('Unicode highlighting preserves original text and never parses HTML or regular expressions',()=>{
  for(const [text,query,match] of [['麵包 ＡＢＣ','abc','ＡＢＣ'],['abc🧑‍🚀','🧑','🧑‍🚀'],['e\u0301x','é','e\u0301'],['<b>(x)*','(x)*','(x)*']]){
    const parts=highlightParts(text,query)
    assert.equal(parts.map(p=>p.text).join(''),text)
    assert.equal(parts.find(p=>p.match).text,match)
  }
  assert.ok(highlightParts('word '.repeat(100)+'final','final',true).some(p=>p.match))
  assert.equal(unpackPhoto({avatar:'@0'},['data:image/jpeg;base64,AAAA']).avatar,'data:image/jpeg;base64,AAAA')
  assert.equal(unpackPhoto({avatar:'@0'},['https://remote.invalid/']).avatar,null)
})
test('support report excludes sensitive fields, protects unknown states and distinguishes timeouts and missing text',()=>{
  const packet={items:rows,off:['messenger'],sources:{instagram:'timeout',line:'private-raw-error'},usage:{instagram:{limit:512,removed:5}},
    checks:{attempts:{instagram:base-12},successes:{instagram:base-80000},retries:{instagram:base+3000},
    diagnostics:{instagram:{reason:'timeout',interruptions:2,consecutive:3,lastProblem:base-12},line:{reason:'private-raw-error'}}}}
  const ig=sourceReport(packet,'instagram',base)
  assert.equal(ig.reason,'timeout')
  assert.equal(ig.countOnly,1)
  assert.equal(ig.individual,1)
  assert.equal(ig.removed,5)
  assert.equal(ig.retryAt,base+3000)
  assert.equal(sourceHealth(packet,'instagram',base,true,true).retry,true)
  assert.deepEqual(sourceReport(packet,'messenger',base),{code:'off'})
  assert.doesNotMatch(diagnosticSummary(packet,base),/看海|Ｋai|inbox-1|private-raw-error|Another day/)
  assert.equal(sourceReport(packet,'instagram',base,false).retryAt,0)
})

import {combineHistory} from '../web/extensionInbox.js'
test('saved messages and quoted text are searchable, with source-scoped keys and no draft leaks',()=>{
  const entries=[
    {id:'A',text:'回覆手帳',mine:true,delivery:'read',at:base},
    {id:'B',text:'收到手帳',mine:false,quote:'藍色筆記本',at:base-1},
    {id:'C',text:'未傳手帳',mine:true,delivery:'unsent',at:base-2},
    {id:'D',text:'待查手帳',mine:true,delivery:'submitted',at:base-3}]
  const saved=[item('instagram',7,'海邊',{exchanges:entries}),item('messenger',8,'午後',{exchanges:entries}),
    item('instagram',10,'早上',{exchanges:entries,hasReply:true})]
  const view=socialTimeline(combineHistory(saved),now)
  const find=(query,opts={})=>searchMessages(view,{query,now,...opts})
  assert.equal(find('手帳').length,8)
  assert.equal(find('手帳',{direction:'sent'}).length,2)
  assert.equal(find('手帳',{direction:'received'}).length,2)
  const quote=find('藍色 收到',{source:'messenger'})
  assert.equal(quote.length,1)
  assert.equal(quote[0].id,'messenger/one')
  assert.ok(quote[0].quoteHit&&quote[0].item.anchorKey==='inbox-8')
  assert.equal(find('手帳',{tab:'unread'}).length,0)
  const packet={items:saved.slice(0,2),sources:{messenger:'ready'},checks:{},off:[]}
  const report=sourceReport(packet,'messenger',base)
  assert.deepEqual([report.localMessages,report.waiting,report.receipts,report.incoming],[4,1,1,1])
  assert.doesNotMatch(diagnosticSummary(packet,base),/筆記本|手帳|inbox-8|Ｋai/)
  packet.sources.line='route'
  packet.checks.retries={line:base+6000}
  assert.match(sourceHealth(packet,'line',base).help,/6 秒/)
})
