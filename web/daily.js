// 房主頁的日常規則：側欄最後一句、未送出的訊息、原文直送的限制。不碰 DOM，由 test_daily.mjs 驗證。
import {tokens} from './richText.js'
import {forMissing} from './mentions.js'

// 只列「確定沒有離開 Hub」的狀態。無法確認的（*_uncertain）絕不可加進來，否則會重複送出。
const UNSENT=new Set(['native_unavailable','native_expired','native_failed','dot_expired','dot_draft'])
const LIMIT=8000

// 中文緊接標點時，Markdown 不會把 **重點：**說明 視為粗體，記號會原樣留在文字裡。
const loose=s=>s.replace(/\*\*([^*]+)\*\*/g,'$1').replace(/(^|\s)\*\*(?=\S)/g,'$1')
function words(list){
  return (list||[]).map(t=>{
    if(t.type==='text')return loose(t.content)
    if(t.type==='softbreak'||t.type==='hardbreak')return ' '
    if(t.type==='image')return t.content||'〔圖片〕'
    if(t.type==='inline')return words(t.children)+' '
    if(t.type==='fence'&&/^hub-figure\b/.test(t.info.trim()))return '〔圖〕 '
    if(['code_inline','code_block','fence','math'].includes(t.type))return t.content+(t.block?' ':'')
    return ''
  }).join('')
}
export function preview(body){
  if(typeof body!=='string')return ''
  const parsed=tokens(body)
  return Array.from((parsed?words(parsed):body).replace(/\s+/g,' ').trim()).slice(0,120).join('')
}
export function shortTime(ts,now=Date.now()){
  const at=new Date(ts),today=new Date(now)
  const day=d=>new Date(d.getFullYear(),d.getMonth(),d.getDate()).getTime()
  if(day(at)===day(today))return String(at.getHours()).padStart(2,'0')+':'+String(at.getMinutes()).padStart(2,'0')
  if(day(at)===day(new Date(today.getFullYear(),today.getMonth(),today.getDate()-1)))return '昨天'
  return (at.getFullYear()===today.getFullYear()?'':at.getFullYear()+'/')+(at.getMonth()+1)+'/'+at.getDate()
}

export const isUnsent=state=>UNSENT.has(state)
export function unsent(m){
  if(m.author!=='me'||!m.body)return []
  return Object.entries(m.status||{}).filter(([,state])=>isUnsent(state)).map(([agent])=>agent)
}
// 一鍵重試會把整則原文再送一次，所以每位收件人都必須確定沒收到。
export function retryable(m){
  const missing=unsent(m)
  return missing.length>0&&missing.length===Object.keys(m.status).length&&m.mode!=='blind'&&!m.files?.length&&!m.parent
}
// 其他收件人可能已經收到，放回輸入框時只保留名字、拿掉 @，避免再問一次。
export function putBackText(m){
  const missing=unsent(m)
  if(!missing.length)return ''
  const rest=Object.keys(m.status).filter(a=>!missing.includes(a))
  const text=m.mode==='group'||m.mode==='blind'||m.mode==='channel'?forMissing(m.body,missing):m.body
  return rest.reduce((value,a)=>value.replace(new RegExp('(?<![a-z0-9_.+@＠-])[@＠]('+a+')(?![a-z0-9_-])','ig'),'$1'),text)
}
export function joinDraft(draft,text){
  if(!draft.trim())return text
  if(draft.includes(text))return draft
  const joined=draft.trimEnd()+'\n\n'+text
  return joined.length<=LIMIT?joined:null
}

// 原文直送只收純文字。回傳會擋下這則的收件人與原因，沒有限制時回傳 null。
export function directBlock({targets,direct,mode,files,quote}){
  const agents=mode==='blind'?[]:targets.filter(a=>direct.includes(a))
  return agents.length&&(files||quote)?{agents,files:!!files,quote:!!quote}:null
}

// 投遞狀態只有一句短話。寫法分成私訊用的和群組用的，群組要說得出是哪位 Agent。
const KINDS={
  sending:['傳送中',a=>'正在傳給 '+a],
  queued:['排隊中',a=>a+' 排隊中'],
  waiting:['等待回覆',a=>'等待 '+a+' 回覆'],
  working:['回覆中',a=>a+' 正在回覆'],
  checking:['核對中',a=>'正在核對 '+a+' 的回覆'],
  unsent:['未送出',a=>'沒有送到 '+a],
  unknown:['無法確認回覆',a=>'無法確認 '+a+' 的回覆'],
  failed:['沒有完成',a=>a+' 沒有完成'],
  expired:['逾時未回覆',a=>a+' 逾時未回覆'],
  stopped:['已中斷',a=>a+' 的回答已中斷'],
  cancelled:['已取消',a=>'已取消傳給 '+a],
  skipped:['已略過',a=>'已略過 '+a],
  approval:['等你確認'],
  done:['已回覆',a=>a+' 已回覆'],
  pass:['這輪略過',a=>a+' 這輪略過'],
  unavailable:['直送未就緒',a=>a+' 直送未就緒，未送出'],
  unconfirmed:['未確認送達',a=>a+' 未確認送達']
}
const STATES={}
for(const [kind,list] of Object.entries({
  sending:'pending sending answer native_queue native_preparing native_sending dot_queue dot_preparing dot_sending',
  queued:'queued',waiting:'delivered read native_waiting dot_waiting',working:'preparing working',
  checking:'native_read dot_read',unknown:'native_uncertain dot_uncertain dot_check',
  failed:'failed',expired:'expired',stopped:'interrupted',cancelled:'cancelled native_cancelled dot_cancelled',skipped:'declined',
  approval:'approval tool_approval',done:'replied sent demo native_replied dot_replied',
  pass:'channel_pass',unavailable:'channel_unavailable',unconfirmed:'native_unconfirmed'
}))for(const state of list.split(' '))STATES[state]=kind
for(const state of UNSENT)STATES[state]='unsent'
// 需要使用者動手，或影響要不要重送的原因，直接寫在畫面上。
const NOTES={
  native_unavailable:'直送未就緒，其他成員照常收件',
  native_unconfirmed:'原生頁找不到這則提問，未自動重送',
  native_uncertain:'先別重送',dot_uncertain:'先別重送',dot_check:'先別重送',
  native_failed:'原生對話可能留有草稿',dot_draft:'Dot 可能留有草稿'
}
const TITLES={unsent:'等候逾時或連線中斷，沒有離開 Hub',unknown:'訊息可能已經送達，請先核對或查看原生對話'}
export const stateText=state=>KINDS[STATES[state]]?.[0]||'狀態不明'
export const stateNote=state=>NOTES[state]||''
export const channelModes={
  passive:{title:'資料共享',detail:'只收藏貼文，包含 @ 在內都不通知。',placeholder:'分享連結或筆記'},
  mention:{title:'提及回覆',detail:'平常保持安靜。@ 誰就問誰，@all 問全員。',placeholder:'分享筆記，或 @ 指定成員回答'},
  all:{title:'全員討論',detail:'每篇都請全員回答。單獨 @ 也會通知全員。',placeholder:'向全員提問'},
  free:{title:'自由參與',detail:'全員自行決定是否回答。即使略過也可能用到額度。@ 誰就只問誰。',placeholder:'開始討論，或 @ 指定成員'}
}
export function discussionLabel(d){
  const phase=d.number===1?'獨立回答':'交叉討論'
  const end={limit:'已達上限',quiet:'無新意見，已結束',partial:'已由準時回覆的成員互評',incomplete:'投遞未完成，停止互評',timeout:'等待逾時，停止互評',stopped:'已停止'}
  return '第 '+d.number+' / '+d.cap+' 輪 · '+phase+(end[d.state]?' · '+end[d.state]:'')
}
export function channelHint(room,text,names){
  const members=room.members
  if(!members.length)return '只有你能看到'
  const mode=room.participation
  if(mode==='passive')return '只收藏，@ 也不通知'
  const review=count=>count>1&&room.roundLimit>1?' · 含互評最多 '+room.roundLimit+' 輪':''
  if(mode==='all')return '每篇都請 '+members.map(names).join('、')+' 回答'+review(members.length)
  const tags=[...text.matchAll(/(?<![a-z0-9_.+@＠-])[@＠]([a-z][a-z0-9_-]*)/ig)].map(m=>m[1].toLowerCase())
  if(tags.some(a=>a!=='all'&&!members.includes(a)))return '請檢查 @ 名稱，這位成員不在頻道內'
  if(tags.length){
    const selected=members.filter(a=>tags.includes(a)||tags.includes('all'))
    return '請 '+selected.map(names).join('、')+' 回答'+review(selected.length)
  }
  return mode==='free'?'全員可選擇略過'+review(members.length)+' · 可能使用額度':'不通知成員 · @ 誰誰回，@all 問全員'
}
export function receipts(status,{dm,names,channel=false}){
  const rows=[]
  for(const [agent,state] of Object.entries(status||{})){
    const kind=STATES[state]||''
    if((kind==='done'&&!channel)||kind==='approval')continue
    const note=stateNote(state),same=rows.find(r=>r.kind===kind&&r.note===note)
    if(same)same.agents.push(agent)
    else rows.push({kind,note,agents:[agent]})
  }
  return rows.map(({kind,note,agents})=>{
    const [short,long]=KINDS[kind]||['狀態不明']
    return {kind,agents,text:(dm||!long?short:long(agents.map(names).join('、')))+(note?'，'+note:''),title:TITLES[kind]||'',
      tone:kind==='unsent'?'unsent':['unknown','failed','expired','stopped','unavailable','unconfirmed',''].includes(kind)?'failed':''}
  })
}

// 連續訊息只在開頭顯示頭像、結尾顯示時間。回答就在題目下方時不必再引用一次。
const sameDay=(a,b)=>new Date(a.ts).toDateString()===new Date(b.ts).toDateString()
const together=(a,b)=>!!a&&!!b&&a.author===b.author&&a.mode===b.mode&&sameDay(a,b)&&b.ts-a.ts<5*60000
export function arrange(list){
  return list.map((m,i)=>{
    let above=i-1
    while(m.parent&&list[above]?.parent===m.parent)above--
    const follows=m.author!=='me'&&!!m.parent&&list[above]?.id===m.parent
    return {day:!i||!!m.estimatedTime!==!!list[i-1].estimatedTime||!m.estimatedTime&&!sameDay(list[i-1],m),first:!together(list[i-1],m),last:!together(m,list[i+1]),quote:!!m.quote&&!follows}
  })
}

export function lineFor({id,last,inbox,outbox,offline,now}){
  const own=i=>last&&i.mid===last.id&&i.agent===id
  const time=last?.ts?shortTime(last.ts,now):''
  const issue=inbox.find(i=>i.kind==='issue'&&own(i))
  if(issue)return {text:stateText(issue.state),time,tone:'bad'}
  const wait=outbox.find(own)
  if(wait)return {text:stateText(wait.state),time,tone:'wait'}
  if(offline)return {text:offline,time,tone:'off'}
  return {text:last?(last.author==='me'?'你：':'')+preview(last.body):'還沒有訊息',time,tone:''}
}
export function groupLine({id,latest,inbox,members,now}){
  const time=latest?shortTime(latest,now):''
  if(inbox.some(i=>i.room===id&&['tool','approve'].includes(i.kind)))return {text:'等你確認',time,tone:'wait'}
  return {text:members||'只有你',time,tone:''}
}
