const tags=/(?<![a-z0-9_.+@＠-])[@＠]([a-z][a-z0-9_-]*)/ig
export const mentions=text=>new Set([...text.matchAll(tags)].map(m=>m[1].toLowerCase()))
export function recipients(text,members){
  const set=mentions(text)
  return members.filter(m=>set.has(m.id)||(set.has('all')&&m.access!=='deny'))
}
export function omitMember(text,id,members){
  const others=members.filter(m=>m.id!==id).map(m=>'@'+m.name).join(' ')
  let used=false
  return text.replace(tags,(token,name)=>{
    name=name.toLowerCase()
    if(name==='all'){
      if(used)return ''
      used=true
      return others
    }
    return name===id?'':token
  }).trimStart()
}
export function forMissing(text,missing){
  let used=false
  return text.replace(tags,(token,name)=>{
    if(name.toLowerCase()!=='all')return token
    if(used)return ''
    used=true
    return missing.map(a=>'@'+a[0].toUpperCase()+a.slice(1)).join(' ')
  })
}
