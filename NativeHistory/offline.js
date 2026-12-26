// Only the main Muse transcript is in scope. Never open side-chat, credential or outbox stores.
if(location.origin!=='https://muse.ai')throw Error('origin')
const req=q=>new Promise((resolve,reject)=>{q.onsuccess=()=>resolve(q.result);q.onerror=()=>reject(q.error)})
async function main(){
 const name='hatch-chat-cache'
 if(!(await indexedDB.databases()).some(d=>d.name===name))return null
 const open=indexedDB.open(name)
 open.onupgradeneeded=()=>open.transaction.abort()
 const db=await req(open)
 try{
   const store=db.transaction('main-transcripts','readonly').objectStore('main-transcripts')
   if(await req(store.count())!==1)return null
   return (await req(store.openCursor())).value
 }finally{db.close()}
}
const v=await main()
if(!v||!Array.isArray(v.messageIds)||!v.messagesById)return null
const hash=async x=>Array.from(new Uint8Array(await crypto.subtle.digest('SHA-256',new TextEncoder().encode(x))),b=>b.toString(16).padStart(2,'0')).join('')
const route=location.origin+'/'
const rows=[]
for(const id of v.messageIds){
 const m=v.messagesById[id]
 const role=m?.role==='user'?'me':m?.role==='assistant'?'agent':null
 if(!role||m.messageId!==id||m.isTextStreaming||m.contentElision||!m.content?.trim?.()||m.content.length>65536||!Number.isSafeInteger(Date.parse(m.createdAt)))continue
 rows.push({key:await hash(JSON.stringify(['muse',route,role,id])),role,body:m.content,ts:Date.parse(m.createdAt)})
}
rows.sort((a,b)=>a.ts-b.ts)
return {rows,finger:await hash('muse|'+route),partial:v.hasMore!==false||rows.length!==v.messageIds.length}

