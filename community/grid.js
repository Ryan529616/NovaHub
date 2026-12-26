export const keys=['stream','tasks','hub','pins','people','poll','agents','friends']
export const minW=k=>['stream','tasks'].includes(k)?4:2
export const minH=k=>k==='stream'?4:2
export const rect=(key,x,y,w,h)=>({key,x,y,w,h})
const intersects=(a,b)=>a.x<b.x+b.w&&b.x<a.x+a.w&&a.y<b.y+b.h&&b.y<a.y+a.h
export const clamp=(n,min,max)=>Math.max(min,Math.min(n,max))
export const bottom=grid=>Math.max(0,...grid.map(v=>v.y+v.h))
export function defaults(view){
  if(view==='board')return [rect('tasks',0,0,8,5),rect('stream',0,5,8,7),rect('hub',8,0,4,4),rect('agents',8,4,4,4),rect('people',8,8,4,4)]
  return [rect('stream',0,0,8,12),rect('hub',8,0,4,4),rect('poll',8,4,4,5),rect('people',8,9,4,3)]
}
export function validGrid(grid){
  return Array.isArray(grid)&&grid.length>0&&grid.length<=keys.length&&grid.every((r,i)=>{
    if(!r||!keys.includes(r.key)||Object.keys(r).length!==5||![r.x,r.y,r.w,r.h].every(Number.isInteger))return false
    return r.x>=0&&r.y>=0&&r.w>=minW(r.key)&&r.h>=minH(r.key)&&r.x+r.w<=12&&r.y+r.h<=96&&
      grid.slice(0,i).every(v=>r.key!==v.key&&!intersects(r,v))
  })
}
export function place(rows,target){
  const grid=rows.map(v=>({...v}))
  const old=grid.find(v=>v.key===target.key)
  if(!old)return rows
  const next={...target}
  next.w=clamp(next.w,minW(next.key),12)
  next.h=clamp(next.h,minH(next.key),96)
  next.x=clamp(next.x,0,12-next.w)
  next.y=clamp(next.y,0,96-next.h)
  const others=grid.filter(v=>v!==old).sort((a,b)=>a.y-b.y||a.x-b.x)
  const hit=others.filter(v=>intersects(v,next))
  if(hit.length===1&&old.w===hit[0].w&&old.h===hit[0].h&&next.x===hit[0].x&&next.y===hit[0].y)
    Object.assign(hit[0],{x:old.x,y:old.y})
  Object.assign(old,next)
  const done=[old]
  for(const item of others){
    let blocked
    while((blocked=done.find(b=>intersects(item,b))))item.y=blocked.y+blocked.h
    done.push(item)
  }
  return validGrid(grid)?grid:rows
}
export function addBlock(rows,key){
  const w=['stream','tasks'].includes(key)?8:4,h=key==='stream'?10:key==='tasks'||key==='poll'?5:4
  for(let y=0;y<=96-h;y++)for(let x=0;x<=12-w;x++){
    const item=rect(key,x,y,w,h)
    if(!rows.some(r=>intersects(r,item)))return [...rows,item]
  }
  return rows
}
export function pack(rows){
  const out=[]
  for(const item of [...rows].sort((a,b)=>a.y-b.y||a.x-b.x)){
    let next={...item,y:0}
    while(out.some(r=>intersects(r,next)))next.y++
    out.push(next)
  }
  return validGrid(out)?out:rows
}
