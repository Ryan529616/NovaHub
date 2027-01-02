const math=/[\u{1d400}-\u{1d7ff}]/u
const emoji=/\p{Emoji_Presentation}|\uFE0F|\u20E3/u
const segmenter=new Intl.Segmenter('zh-Hant',{granularity:'grapheme'})

// A math letter followed by a Hebrew point can make DirectWrite use
// the missing glyph for the entire run. Keep both scalars in the DOM,
// but give the combining point its own shaping context.
export function socialRuns(text){
  if(!math.test(text)&&!emoji.test(text))return [{kind:'',text}]
  const runs=[]
  function add(kind,value){
    const last=runs.at(-1)
    if(last?.kind===kind&&kind!=='point')last.text+=value
    else runs.push({kind,text:value})
  }
  for(const {segment} of segmenter.segment(text)){
    if(math.test(segment)){
      const [letter,...marks]=Array.from(segment)
      add('math-name',letter)
      for(const mark of marks)add(mark==='\u05b4'?'point':'',mark)
    }else add(emoji.test(segment)&&!segment.includes('\uFE0E')?'emoji':'',segment)
  }
  return runs
}

export function socialInitial(name){
  const text=name.trim()
  for(const {segment} of segmenter.segment(text)){
    if(/[\p{L}\p{N}\p{Extended_Pictographic}\p{Regional_Indicator}]/u.test(segment))
      return segment.toUpperCase()
  }
  return segmenter.segment(text).containing(0)?.segment||''
}

const dayStart=d=>new Date(d.getFullYear(),d.getMonth(),d.getDate()).getTime()
const clock=new Intl.DateTimeFormat('zh-TW',{hour:'2-digit',minute:'2-digit',hourCycle:'h23'})
const calendar=new Intl.DateTimeFormat('zh-TW',{month:'long',day:'numeric',weekday:'short'})
export const conversationId=item=>item.conversation?item.source+'/'+item.conversation:''
// Unrouted receipts stay separate, including identically named senders.
export const inboxId=item=>conversationId(item)||'receipt/'+item.source+'/'+(item.anchorKey||item.key)
export const inboxText=item=>item.lineBody||item.messengerBody||item.igBody||notificationText(item)||''
export function inboxGroups(ordered,{unreadOnly=false,query='',now=new Date()}={}){
  const groups=new Map(),matches=new Map(),term=query.trim().toLocaleLowerCase()
  const today=dayStart(now),yesterday=new Date(today)
  yesterday.setDate(yesterday.getDate()-1)
  for(const row of ordered){
    const {item,day,time,clock}=row,id=item.ignored?'ignored/'+item.key:inboxId(item)
    const group=groups.get(id)||{id,count:0,unread:0}
    group.count++
    if(item.unread&&!item.ignored)group.unread++
    groups.set(id,group)
    if(matches.has(id)||unreadOnly&&!item.unread)continue
    if(term&&![item.title,inboxText(item),item.listCaption?.text].some(v=>v?.toLocaleLowerCase().includes(term)))continue
    const date=new Date(day)
    const stamp=!day?'時間不詳':today===day?(time?clock:'今天'):
      (item.estimated?'約 ':'')+(day===+yesterday?'昨天':
        (date.getFullYear()===now.getFullYear()?'':date.getFullYear()+'/')+(date.getMonth()+1)+'/'+date.getDate())
    group.item=item
    group.stamp=stamp
    matches.set(id,group)
  }
  return [...matches.values()]
}
// Only the desktop receiver can classify a count-only Instagram inbox row.
// A real push may contain the same literal words. Never infer from the body.
export function instagramCount(item){
  return item.source==='instagram'&&!item.windowsAt&&Number.isSafeInteger(item.igSummaryCount)&&item.igSummaryCount>0
    ?item.igSummaryCount:0
}
export function notificationText(item){
  const n=instagramCount(item)
  if(!n)return item.preview
  const plus=/[0-9]\+/.test(item.preview)?'+':''
  return n+plus+' 則新訊息 · 未提供內文'
}

// Annotate transient timeline rows only. The original receipts, unread states,
// per-item commands and chronological order remain intact, even when folded.
function groupInstagramUpdates(ordered){
  const runs=new Map()
  for(const row of ordered){
    const x=row.item,id=conversationId(x)
    if(!id||x.source!=='instagram')continue
    if(!instagramCount(x)||!x.direct||x.igGroup||x.ignored||!row.day){
      runs.delete(id)
      continue
    }
    const first=runs.get(id)
    if(!first||first.day!==row.day){
      runs.set(id,row)
      continue
    }
    const batch=first.updates??={latest:first.item.key,older:0,unread:0}
    batch.id=x.key
    batch.older++
    if(x.unread)batch.unread++
    row.olderUpdate=batch
  }
}
export function visibleUpdates(timeline,expanded){
  return timeline.filter(row=>!row.olderUpdate||expanded.has(row.olderUpdate.id))
}
// A LINE list badge is a snapshot of the conversation at capture time,
// not the number of messages present in this Hub notification.
export function linePreviewNote(item){
  if(item?.source==='line'&&item.lineSync){
    if(item.lineSync==='synced')return ''
    if(item.lineSync==='partial')return '部分來訊無法核對'
    if(item.lineSync==='pending')return '正在同步私訊…'
    if(item.lineSync==='preview')return '未能核對 · 保留預覽'
  }
  if(item?.source!=='line'||!item.key?.startsWith('inbox-')||item.windowsAt||item.listOnly)return ''
  return item.nativeCount>1?'當時 '+item.nativeCount+' 則未讀 · 僅末則預覽':'LINE 列表預覽'
}
export function socialTimeHint(item){
  const show=(at,seconds=true)=>new Date(at).toLocaleString('zh-TW',{year:'numeric',month:'2-digit',day:'2-digit',
    hour:'2-digit',minute:'2-digit',...(seconds?{second:'2-digit'}:{}),hourCycle:'h23'})
  const lines=[]
  if(item.nativeAt>0)lines.push((item.screenClock?'LINE 列表時分（文字辨識） ':'平台時間 ')+show(item.nativeAt,item.resolution!==60))
  if(item.windowsAt>0)lines.push('Windows 通知抵達 '+show(item.windowsAt))
  if(!lines.length){
    if(item.dayOnly)lines.push('平台只提供日期，當天的順序無法確定')
    else if(item.observed)lines.push('依 Hub 首次看到來訊的時間排序')
    else if(item.estimated)lines.push('依平台相對時間推算，約 '+show(item.sourceAt,false))
    else if(item.sourceAt>0)lines.push('平台時間 '+show(item.sourceAt))
    else if(item.imported)lines.push('無法確認來訊時間')
  }
  if(item.firstSeenAt>0)lines.push('Hub 首次記錄 '+show(item.firstSeenAt))
  else if(item.imported&&item.at>0)lines.push('Hub 匯入 '+show(item.at))
  return lines.join('\n')
}

// Overlay native chat-list text only on the latest receipt of an exact LINE
// thread. Keep the receipt itself intact for history, marks and AI selection.
export function conversationRows(ordered){
  const seen=new Set()
  const rows=ordered.map(row=>{
    const item=row.item,id=conversationId(item)
    if(!id||item.source!=='line'||seen.has(id))return row
    seen.add(id)
    const caption=item.lineCaption
    if(!item.direct||item.ignored||!caption?.text||!Number.isSafeInteger(caption.at)||caption.at<=0)return row
    const day=dayStart(new Date(caption.at))
    if(!Number.isFinite(day)||day<row.day||(!caption.dayOnly&&Math.floor(caption.at/60000)<Math.floor(row.time/60000)))return row
    const known=!caption.dayOnly
    const sortAt=Math.max(caption.at,row.time)
    return {...row,day,sortAt,time:known?caption.at:0,clock:known?clock.format(new Date(caption.at)):'僅日期',
      item:{...item,estimated:false,listCaption:caption}}
  })
  return rows.sort((a,b)=>b.day-a.day||(b.sortAt??b.time)-(a.sortAt??a.time))
}
// Input is the entire, already sorted inbox. Count older unread notifications
// even after reaching the display limit, without grouping by name or picture.
export function recentSenders(ordered,now=new Date()){
  const found=new Map(),today=dayStart(now)
  for(const row of ordered){
    const {item,day,time,clock}=row,id=conversationId(item)
    if(!id||!item.direct||item.ignored)continue
    let current=found.get(id)
    if(!current){
      if(found.size>=5)continue
      const d=new Date(day)
      const stamp=!day?'匯入':today===day?(time?clock:'今天'):
        (d.getFullYear()!==now.getFullYear()?d.getFullYear()+'/':'')+(d.getMonth()+1)+'/'+d.getDate()
      current={id,item,stamp:item.estimated&&day!==today?'約 '+stamp:stamp,unread:0}
      found.set(id,current)
    }
    if(item.unread){
      current.unread++
      // The newest notification and the newest *unread* can be different
      // records. Never put the unread marker on a read preview.
      if((!current.item.unread||current.item.listCaption)&&!current.unreadItem&&row.olderUpdate?.latest!==current.item.key)current.unreadItem=item
    }
  }
  return [...found.values()]
}
export function socialTimeline(items,now=new Date()){
  const today=dayStart(now),yesterday=new Date(today)
  yesterday.setDate(yesterday.getDate()-1)
  const ordered=items.map(item=>{
    const time=item.sourceAt>0||item.imported?item.sourceAt:item.at
    const date=new Date(time)
    const known=time>0&&Number.isFinite(date.getTime())
    const day=known?dayStart(date):0
    const precise=known&&!item.dayOnly
    return {item,day,time:precise?time:0,clock:precise?(item.estimated?'約 ':'')+clock.format(date):known?'僅日期':'時間不詳'}
  }).sort((a,b)=>b.day-a.day||b.time-a.time||(b.item.lineOrder||0)-(a.item.lineOrder||0)||
    b.item.at-a.item.at||(b.item.messengerOrder||0)-(a.item.messengerOrder||0)||a.item.key.localeCompare(b.item.key))
  let prev
  for(const row of ordered){
    if(row.day!==prev?.day){
      const d=new Date(row.day)
      const prefix=row.day===today?'今天 · ':row.day===+yesterday?'昨天 · ':d.getFullYear()!==now.getFullYear()?d.getFullYear()+'年':''
      row.heading=row.day?prefix+calendar.format(d):'匯入時未提供原始時間'
    }else if(row.time&&prev.time-row.time>=3600000)row.gap=true
    prev=row
  }
  groupInstagramUpdates(ordered)
  return ordered
}
