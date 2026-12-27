export const defaults=['dot','duet','muse']
const personal=['codex','claude','neon']
export function agentEntries(rooms,catalog,bindings={}){
  const direct=rooms.filter(r=>r.kind==='dm'&&!r.archived)
    .map(room=>({id:room.id,name:room.name,room}))
  for(const id of personal){
    if(!catalog[id]||direct.some(x=>x.id===id))continue
    const name=catalog[id].name
    // Do not turn a class or a shared room into a private shortcut.
    const eligible=rooms.filter(r=>r.kind==='group'&&!r.archived&&r.preset==='custom'&&!r.role&&
      Array.isArray(r.members)&&r.members.length===1&&r.members[0]===id&&Array.isArray(r.visitors)&&!r.visitors.length&&
      !r.inviteLinks?.length)
    const named=eligible.filter(r=>r.name===name)
    const room=eligible.find(r=>r.id===bindings[id])||(!bindings[id]&&named.length===1?named[0]:null)
    direct.push({id,name,room})
  }
  return direct
}
export function slots(saved,entries){
  const ids=new Set(entries.map(x=>x.id))
  return [...new Set([...(Array.isArray(saved)?saved:[]),...defaults,...ids])].filter(k=>ids.has(k)).slice(0,3)
}
export function moveSlot(before,from,to){
  if(from===to||!(from in before)||!(to in before))return before
  const next=[...before]
  next.splice(to,0,...next.splice(from,1))
  return next
}
export function replaceSlot(before,index,key){
  if(index<0||index>=before.length)return before
  const next=[...before],other=next.indexOf(key)
  if(other>=0)next[other]=next[index]
  next[index]=key
  return next
}
export function directorySections(sections,entries){
  const agents=new Set(entries.map(a=>a.room?.id).filter(Boolean))
  return sections.map(section=>{
    const list=section.list.filter(room=>room.kind!=='dm'&&!agents.has(room.id))
    return {...section,list,unread:list.reduce((n,r)=>n+(r.notifyUnread??r.unread??0),0)}
  }).filter(section=>section.id!=='direct'||section.list.length)
}
