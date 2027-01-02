// Column widths. What the owner dragged is kept as is. What is shown always leaves the chat readable.
export const limits={directory:[200,440],details:[220,440]}
const rail=60,chat=400,key='hub.columns.v1'
const clamp=(n,low,high)=>Math.max(low,Math.min(high,n))
export function fitColumns(saved,inner,{list=true,info=false}={}){
  const free=inner-rail-chat,[a,b]=limits.directory,[c,d]=limits.details
  const directory=Math.round(clamp(saved.directory??(inner<=1030?238:272),a,Math.max(a,Math.min(b,free-(info?c:0)))))
  const details=Math.round(clamp(saved.details??264,c,Math.max(c,Math.min(d,free-(list?directory:0)))))
  return {directory,details}
}
// Well past the minimum the list folds away, and comes back on the same drag.
export const folds=width=>width<limits.directory[0]*.6
export function readColumns(store=globalThis.localStorage){
  try{
    const v=JSON.parse(store.getItem(key))||{}
    return Object.fromEntries(Object.keys(limits).filter(k=>Number.isFinite(v[k])).map(k=>[k,v[k]]))
  }catch{return {}}
}
export function saveColumns(value,store=globalThis.localStorage){
  try{store.setItem(key,JSON.stringify(value))}catch{}
}
