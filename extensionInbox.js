import {inboxId,inboxText,instagramCount,socialTimeline} from './socialDisplay.js'

// The owner's side of a chat: replies sent from Hub with their state, and what was written in the
// original app. A time read from a label such as "2 hours ago" is marked as approximate.
const exchanged=item=>[...item.exchanges||[],...(item.sent||[]).map(m=>({id:m.id,text:m.text,at:m.at,estimated:m.slack>1,mine:true}))]

// Keep the native part of the timeline inside the owner document. Only opaque,
// explicitly selected receipt keys are saved by the desktop service.
export const brands={discord:'Discord',telegram:'Telegram',line:'LINE',instagram:'Instagram',messenger:'Messenger',threads:'Threads'}
export function localThreads(packet,now=Date.now()){
  if(!packet?.agreed)return []
  const official=id=>['instagram','messenger'].includes(id)
  const fresh=id=>{
    const latest=packet.checks?.successes?.[id]
    return packet.sources?.[id]==='ready'&&Number.isSafeInteger(latest)&&now-latest>=-5000&&now-latest<45000
  }
  const groups=new Map()
  for(const row of socialTimeline(packet.items,new Date(now))){
    const i=row.item
    if(!brands[i.source]||packet.off?.includes(i.source)||!i.direct||i.ignored||i.igPending||i.igGroup||
       !i.conversation||!i.title||instagramCount(i)||!inboxText(i)?.trim())continue
    if(packet.sources?.[i.source]==='account')continue
    const id=inboxId(i)
    if(!groups.has(id))groups.set(id,{id,source:i.source,title:i.title,platform:brands[i.source],avatar:i.avatar,
      messages:[],verified:false,stale:official(i.source)&&!fresh(i.source)})
    const group=groups.get(id)
    if(i.archivedWeb)group.archive=i.conversation
    const verified=fresh(i.source)&&(i.source==='instagram'&&!!i.igConfirmed||i.source==='messenger'&&!!i.fbConfirmed)
    if(verified)group.verified=true
    group.messages.push({id:i.key,at:row.time||row.day,dayOnly:!!row.day&&!row.time,estimated:!!i.estimated,
      text:inboxText(i),mine:!!i.mine,replyTo:i.replyTo,verified,hasReply:!!i.hasReply,held:!!i.exchanges?.some(m=>['submitted','unknown'].includes(m.delivery)),exchanges:exchanged(i)})
  }
  return [...groups.values()]
}

export function channels(extensions){
  return extensions.filter(e=>e.enabled&&e.kind==='messaging'&&e.account)
    .flatMap(e=>e.chats.filter(c=>c.direct&&!c.missing).map(c=>({
      id:JSON.stringify([e.instance,e.account.id,c.id]),platform:e.name,title:c.title,messages:c.messages,
      entry:e,accountId:e.account.id,chat:c.id
    })))
}

// `shown` holds the receipts this link already followed in this window. They stay
// while the source reconnects. Nothing new is added until it is verified again.
export function resolveLink(link,local,connected,shown){
  if(!link.source)return connected.find(c=>c.entry.instance===link.instance&&c.accountId===link.accountId&&
    c.chat===link.chat&&c.title===link.title)
  if(link.archive)return local.find(c=>c.archive===link.archive&&c.source===link.source)||null
  const keys=new Set(link.keys)
  const candidates=local.filter(c=>c.source===link.source&&c.messages.some(m=>keys.has(m.id)))
  if(candidates.length!==1)return null
  const c=candidates[0]
  // A name is never a routing key. Only extend IG history while a selected
  // anchor and each new receipt are bound to the verified active account.
  const follow=['instagram','messenger'].includes(c.source)&&c.verified&&c.messages.some(m=>m.verified&&keys.has(m.id))
  const waiting=!follow&&!!c.stale&&!!shown?.size
  return {...c,follow,waiting,messages:c.messages.filter(m=>keys.has(m.id)||follow&&m.verified||waiting&&shown.has(m.id))}
}

export function personTimeline(routes){
  const keys=new Set(), timeline=[]
  for(const route of routes.filter(Boolean)){
    for(const item of route.messages){
      for(const m of [item,...item.exchanges||[]]){
        const key=JSON.stringify([route.id,m.id])
        if(keys.has(key))continue
        keys.add(key)
        timeline.push({...m,key,route:route.id,anchor:item.id,platform:route.platform,sample:!!route.entry?.sample,
          original:route.source?(m===item?item.id:'local/'+route.id+'/'+m.id):m.id,
          quote:m.quote||route.messages.find(x=>x.id===m.replyTo)?.text})
      }
    }
  }
  return timeline.sort((a,b)=>a.at-b.at)
}

// Keep a selected receipt stable when a newer message arrives. Never
// silently switch to the next chat when a saved route becomes unavailable.
export function composeAnchor(route){
  const rows=route?.source?route.messages:[]
  return (rows.find(m=>m.held)||rows.find(m=>m.hasReply)||rows[0])?.id||''
}

export function linkedOriginal(line,feed){
  if(!line.replyTo)return null
  return feed.find(m=>m.route===line.route&&m.id===line.replyTo)||null
}

export function originalKey(item,rows){
  if(!item.replyTo)return ''
  return rows.find(r=>inboxId(r.item)===inboxId(item)&&r.item.exchangeId===item.replyTo)?.item.key||''
}

export function linkRequest(target){
  if(target.archive)return {source:target.source,archive:target.archive}
  if(target.source)return {source:target.source,keys:target.messages.map(m=>m.id)}
  return {id:target.entry.id,instance:target.entry.instance,accountId:target.accountId,chat:target.chat,title:target.title}
}

export function combineHistory(items){
  const extra=[],known=new Set()
  for(const item of items){
    for(const m of exchanged(item)){
      const key='local/'+inboxId(item)+'/'+m.id
      if(known.has(key))continue
      known.add(key)
      extra.push({key,exchangeId:m.id,replyTo:m.replyTo,anchorKey:item.key,source:item.source,conversation:item.conversation,title:item.title,avatar:item.avatar,
        remindAt:item.remindAt,
        at:m.at,sourceAt:m.at,estimated:!!m.estimated,preview:m.text,mine:m.mine,localEvent:true,quote:m.quote,image:m.image,delivery:m.delivery})
    }
  }
  return [...items,...extra]
}

export function deliveryLabel(state,en=false){
  return ({
    unknown:['結果待核對','Unconfirmed'],submitted:['已按送出 · 待核對','Submitted · Check status'],
    accepted:['平台已接受','Accepted'],delivered:['已送達','Delivered'],read:['已讀','Read'],
    checked:['已自行核對','Manually checked'],manual:['自行確認已送出','Sent · Manually confirmed'],
    unsent:['自行確認未送出','Not sent · Manually confirmed']
  })[state]?.[en?1:0]||''
}
