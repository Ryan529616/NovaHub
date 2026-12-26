// A resumable transfer never persists the file or message body in browser storage.
const KiB=1024
const min=16*KiB
const digest=async bytes=>Array.from(new Uint8Array(await crypto.subtle.digest('SHA-256',bytes)),
    v=>v.toString(16).padStart(2,'0')).join('')
const scope=async identity=>'hub.upload.'+await digest(new TextEncoder().encode(identity))+'.'
export async function hasPending(identity){
  if(!identity)return false
  const prefix=await scope(identity)
  try{
    let found=false
    for(let i=sessionStorage.length-1;i>=0;i--){
      const key=sessionStorage.key(i)
      if(!key?.startsWith(prefix))continue
      if(JSON.parse(sessionStorage.getItem(key)||'null')?.until>Date.now())found=true
      else sessionStorage.removeItem(key)
    }
    return found
  }catch{return false}
}
const problem=(text,status=0)=>Object.assign(new Error(text),{status})
const retryable=e=>[0,408,429,500,502,503,504].includes(e.status)
const delay=(ms,signal)=>new Promise(ok=>{
  let timer
  const done=()=>{
    clearTimeout(timer)
    signal?.removeEventListener('abort',done)
    ok()
  }
  timer=setTimeout(done,ms)
  if(signal?.aborted)done()
  else signal?.addEventListener('abort',done,{once:true})
})

export function read(file,signal){
  return new Promise((resolve,reject)=>{
    const reader=new FileReader()
    const abort=()=>reader.abort()
    const timer=setTimeout(abort,20000)
    function finish(err){
      clearTimeout(timer)
      signal.removeEventListener('abort',abort)
      if(err)reject(err)
      else resolve(reader.result)
    }
    reader.onload=()=>finish()
    reader.onerror=()=>finish(problem('無法讀檔，請先下載到裝置再重新選取',400))
    reader.onabort=()=>finish(problem('讀取逾時或已中止，請確認檔案在裝置上',400))
    signal.addEventListener('abort',abort,{once:true})
    try{reader.readAsArrayBuffer(file)}catch(e){finish(e)}
  })
}

function exchange(headers,packet,signal,progress,timeout=45000){
  return new Promise((resolve,reject)=>{
    const xhr=new XMLHttpRequest()
    const abort=()=>xhr.abort()
    xhr.open('POST','/hub/uploads')
    xhr.timeout=timeout
    const binary=packet instanceof Uint8Array
    xhr.setRequestHeader('Content-Type',binary?'application/octet-stream':'application/json')
    for(const [k,v] of Object.entries(headers))xhr.setRequestHeader(k,v)
    xhr.responseType='json'
    xhr.onerror=()=>reject(problem('連線中斷'))
    xhr.ontimeout=()=>reject(problem('傳輸逾時',408))
    xhr.onabort=()=>reject(problem('已中止'))
    xhr.onloadend=()=>signal?.removeEventListener('abort',abort)
    if(progress)xhr.upload.onprogress=e=>progress(e.loaded)
    xhr.onload=()=>{
      if(xhr.status===200&&xhr.response)resolve(xhr.response)
      else reject(problem(xhr.response?.error||'上傳服務暫時無法使用',xhr.status||0))
    }
    if(signal?.aborted)return reject(problem('已中止'))
    signal?.addEventListener('abort',abort,{once:true})
    xhr.send(binary?packet:JSON.stringify(packet))
  })
}

// Server offsets, not local progress events, are authoritative after any interruption.
export async function transfer({room,ticket,items,id,update,commit,controls,transport=exchange,load=read,sleep=delay}){
  const guest=!!ticket
  const headers={'X-Agent-Hub':'1',...(guest?{Authorization:'Bearer '+ticket}:{'X-Upload-Room':room})}
  const total=items.reduce((n,x)=>n+x.file.size,0)
  if(!total||total>10*1024**2||items.length>3)throw Error('每則最多 3 個附件，合計 10 MB')
  let paused=false,cancelled=false,active,unblock,retryAbort,wakeRetry,batch,key,step=32*KiB,confirmed=0,speed=0
  let phase='reading',name='',sent=0,retries=0,prior=0,start=0,finalizing=false
  const publish=()=>update({room,total,confirmed,speed,phase:paused?'paused':phase,name,sent,retries})
  function stop(){
    if(cancelled)throw Object.assign(new Error('已取消上傳'),{cancelled:true})
  }
  async function ready(){
    stop()
    while(paused&&!cancelled)await new Promise(ok=>{unblock=ok})
    stop()
  }
  controls.pause=()=>{
    if(finalizing||cancelled)return
    paused=true
    active?.abort()
    publish()
  }
  controls.resume=()=>{
    paused=false
    unblock?.();unblock=null
    start=performance.now();prior=confirmed;speed=0
    publish()
  }
  controls.cancel=()=>{
    if(finalizing)return
    cancelled=true;active?.abort();unblock?.();retryAbort?.abort();wakeRetry?.()
  }
  const forget=()=>{try{if(key)sessionStorage.removeItem(key)}catch{}}
  async function request(data,extra,progress){
    await ready()
    active=new AbortController()
    try{return await transport({...headers,...extra},data,active.signal,progress)}
    finally{active=null}
  }
  try{
    const buffers=[],files=[]
    for(const {file} of items){
      name=file.name;publish()
      for(;;){
        await ready()
        active=new AbortController()
        try{
          const bytes=new Uint8Array(await load(file,active.signal))
          if(bytes.length!==file.size)throw Error('未讀到完整檔案，請重新選取')
          buffers.push(bytes)
          files.push({name,size:bytes.length,sha256:await digest(bytes)})
          break
        }catch(e){stop();if(!paused)throw e}finally{active=null}
      }
    }
    // Browser refresh: reselect the same files in this tab. Only an opaque message ID is retained.
    key=await scope(ticket||room)+await digest(new TextEncoder().encode(JSON.stringify(files)))
    try{
      const record=JSON.parse(sessionStorage.getItem(key)||'null')
      if(record?.until>Date.now()&&/^[a-f0-9]{32}$/.test(record.id))id=record.id
      sessionStorage.setItem(key,JSON.stringify({id,until:Date.now()+4*3600000}))
    }catch{}
    const begin={op:'begin',id,files}
    let offsets=null,budget=0
    while(true){
      await ready()
      try{
        if(!offsets){
          phase=retries?'retry':'checking';sent=0;publish()
          const result=await request(begin)
          if(result.posted){
            forget()
            return {alreadyPosted:true}
          }
          batch=result.batch
          offsets=result.offsets
          if(!batch||offsets?.length!==files.length||
             offsets.some((p,i)=>!Number.isInteger(p)||p<0||p>files[i].size))throw Error('伺服器回傳的上傳進度異常')
          confirmed=offsets.reduce((a,b)=>a+b,0)
          prior=confirmed;start=performance.now()
        }
        const idx=files.findIndex((f,i)=>f.size>offsets[i])
        if(idx<0)break
        name=files[idx].name;phase='sending';sent=0;publish()
        const pos=offsets[idx],part=buffers[idx].subarray(pos,pos+step)
        const signature=await digest(part)
        const t=performance.now()
        const {offset}=await request(part,{
          'X-Upload-Id':batch,'X-File-Index':idx,'X-File-Offset':pos,'X-Chunk-SHA256':signature
        },bytes=>{sent=Math.min(bytes,part.length);publish()})
        if(!Number.isInteger(offset)||offset<=pos||offset>files[idx].size)throw problem('需要重新確認上傳進度')
        offsets[idx]=offset
        confirmed+=offset-pos;sent=0;budget=0;retries=0
        const now=performance.now(),seconds=(now-t)/1000
        speed=(confirmed-prior)*1000/Math.max(1,now-start)
        if(seconds<1.8)step=Math.min(256*KiB,step*2)
        else if(seconds>6)step=Math.max(min,step/2)
        publish()
      }catch(e){
        stop()
        offsets=null;sent=0
        if(paused)continue
        if((!retryable(e)&&e.status!==404)||++budget>4)throw e
        retries=budget;phase='retry';step=Math.max(min,step/2);publish()
        stop()
        retryAbort=new AbortController()
        const cancelledWait=new Promise(ok=>{wakeRetry=ok})
        try{
          await Promise.race([sleep(600*2**(budget-1),retryAbort.signal),cancelledWait])
        }finally{
          retryAbort.abort();retryAbort=null;wakeRetry=null
        }
        stop()
      }
    }
    await ready()
    finalizing=true
    phase='processing';sent=0;publish()
    let result
    try{
      result=await commit({id,upload:batch})
    }catch(e){
      // The chat POST may have committed before a timeout. Check the existing ID, never resend blindly.
      const known=await transport(headers,begin,null,null,6000).catch(()=>null)
      if(!known?.posted)throw e
      result={alreadyPosted:true}
    }
    forget()
    return result
  }catch(e){
    if(cancelled){
      forget()
      if(batch) await transport(headers,{op:'cancel',batch},null,null,5000).catch(()=>{})
      stop()
    }
    throw e
  }finally{
    controls.pause=controls.resume=controls.cancel=null
  }
}
