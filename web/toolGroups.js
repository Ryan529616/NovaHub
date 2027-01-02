// The owner's own tools are shown per server: a room decides about the whole server, single tools are switched on their own page.
export function toolGroups(keys,info={},titles={}){
  const out=[],servers={}
  for(const k of keys||[]){
    if(!info[k]?.own){out.push({id:k,title:titles[k]||info[k]?.title||k,keys:[k]});continue}
    const id=k.slice(0,k.indexOf('.'))
    if(!servers[id])out.push(servers[id]={id,title:info[k].provider,keys:[],own:true})
    servers[id].keys.push(k)
  }
  return out
}
export const groupTitles=(keys,info,titles)=>toolGroups(keys,info,titles).map(g=>g.title).join('、')
