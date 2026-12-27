import {inboxId,inboxGroups,notificationText,instagramCount} from './socialDisplay.js'

export function socialGroups(ordered,{source='',tab='all',query='',now=new Date()}={}){
  const subset=ordered.filter(({item})=>(!source||item.source===source)&&
    (tab==='ignored'?!!item.ignored:!item.ignored)&&
    (tab!=='later'||item.remindAt>0))
  const groups=inboxGroups(subset,{query,unreadOnly:tab==='unread',now})
  if(tab==='later')return groups.sort((a,b)=>a.item.remindAt-b.item.remindAt)
  if(tab==='ignored')return groups
  return groups.sort((a,b)=>Number(!!b.item.pinned)-Number(!!a.item.pinned))
}
export function dueReminders(ordered,at){
  const out=new Map()
  for(const {item} of ordered){
    if(item.ignored||!Number.isSafeInteger(item.remindAt)||item.remindAt<=0||item.remindAt>at)continue
    if(!out.has(inboxId(item)))out.set(inboxId(item),item)
  }
  return [...out.values()].sort((a,b)=>a.remindAt-b.remindAt)
}
export function eligibleDraftTargets(rooms,catalog,agents){
  const eligible=[]
  for(const r of rooms){
    if(r.archived||r.role||r.inviteLinks?.length||r.visitors?.length)continue
    if(r.kind==='dm'&&['dot','duet','muse'].includes(r.id)&&agents[r.id]&&
       (r.id==='dot'?agents[r.id].direct?.enabled:agents[r.id].native?.enabled)){
      eligible.push({room:r.id,name:r.name,agent:r.id,dm:true})
    }else if(r.kind==='group'&&Array.isArray(r.visitors)&&Array.isArray(r.inviteLinks)&&r.members?.length===1&&
      Array.isArray(r.policy?.[r.members[0]])&&!r.policy[r.members[0]].length&&
      ['claude','codex','neon'].includes(r.members[0])&&catalog[r.members[0]]){
      eligible.push({room:r.id,name:r.name,agent:r.members[0],dm:false})
    }
  }
  return eligible
}
export function privatePrompt(text,target){
  // Keep @all and @mentions in quoted material from changing recipients.
  const clean=text.replace(/(?<![a-z0-9_.+@＠-])[@＠](?=[a-z])/ig,'@\u200b')
  return target.dm?clean:'@'+target.agent+' '+clean
}
export function brief(item,en=false){
  if(en&&instagramCount(item))return instagramCount(item)+(/[0-9]\+/.test(item.preview)?'+':'')+' new messages · No text provided'
  return notificationText(item)
}
export function localDateInput(date){
  const n=x=>String(x).padStart(2,'0')
  return date.getFullYear()+'-'+n(date.getMonth()+1)+'-'+n(date.getDate())+'T'+n(date.getHours())+':'+n(date.getMinutes())
}
