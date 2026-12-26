// Isolated content world. Only the extension worker can target the dedicated tab.
(() => {
  const page=crypto.randomUUID()
  const pause=ms=>new Promise(resolve=>setTimeout(resolve,ms))
  let action=0, prepared, turn, watcher
  for(const name of ['pointerdown','keydown','beforeinput','paste','drop'])
    window.addEventListener(name,e=>{if(e.isTrusted)action++},true)
  const one=(root,sel)=>{const a=root.querySelectorAll(sel);return a.length===1?a[0]:null}
  const hash=async s=>Array.from(new Uint8Array(await crypto.subtle.digest('SHA-256',new TextEncoder().encode(s))),
    b=>b.toString(16).padStart(2,'0')).join('')
  function activity(host){
    const signals=['.typing-indicator','.typing-bubble','.working-indicator'].map(s=>one(host,s))
    if(signals.some(e=>!e||!['true','false'].includes(e.dataset.visible)))return null
    return signals.some(e=>e.dataset.visible==='true'||e.dataset.active==='true')
  }
  function composer(){
    if(window.top!==window||location.origin!=='https://chatgpt.com'||location.search||location.hash||
       !/^\/dots\/[a-f0-9-]+~[a-f0-9-]+$/.test(location.pathname))return
    const host=one(document,'[data-role="messages-scroll"]'),box=one(document,'[data-role="composer"]')
    if(!host||!box||!host.getClientRects().length||!box.getClientRects().length)return
    const field=one(box,'.ProseMirror[role="textbox"][contenteditable="true"]')
    const send=one(box,'button[aria-label="傳送"],button[aria-label="Send"],button[aria-label="发送"]')
    const articles=[...host.querySelectorAll('article.message-row[data-message-id]')]
    const tail=articles.at(-1), busy=activity(host)
    const ref=articles.find(a=>!a.classList.contains('pending'))?.dataset.messageId.split('~')
    if(!field||!send||!tail||busy===null||ref?.length!==4||!ref.slice(0,2).every(x=>/^[a-f0-9]{32}$/.test(x)))return
    const prefix=ref.slice(0,2).join('~')
    const live=articles.filter(a=>!a.classList.contains('pending'))
    if(!live.every(a=>a.dataset.messageId.startsWith(prefix+'~')))return
    const unsafe=[...document.querySelectorAll('[role="dialog"],[aria-modal="true"]')].some(e=>e.getClientRects().length&&e.getBoundingClientRect().width>0)||
      box.querySelector('[aria-busy="true"],[role="progressbar"],[role="alert"],img,video,audio,[aria-expanded="true"]')||
      [...box.querySelectorAll('input[type=file]')].some(f=>f.files?.length)||
      [...box.querySelectorAll('button')].some(b=>/停止|移除|取消|刪除|stop|remove|cancel|delete/i.test(b.getAttribute('aria-label')||''))||
      [...box.querySelectorAll('button')].filter(b=>b.getClientRects().length).length!==3
    const draft=field.textContent!==''||field.querySelector('img,[contenteditable=false]')||!send.disabled
    const state=!document.hidden?'visible':unsafe?'blocked':busy||tail.classList.contains('pending')?'busy':draft?'draft':'ready'
    return {field,box,host,send,articles,tail,busy,unsafe,state,path:location.pathname+'|'+prefix}
  }
  function readEditor(e){
    return [...e.children].map(p=>p.innerText==='\n'?'':p.innerText).join('\n')
  }
  function content(row){
    const b=one(row,'.message-body[data-message-id]')
    if(!b||b.dataset.messageId!==row.dataset.messageId||!row.querySelector('[data-action=reply]'))return null
    const t=one(b,'.message-text')
    if(!t||b.querySelector('img,video,audio,iframe,canvas,.message-attachment,[role=progressbar]'))return null
    return t.innerText.replace(/\r\n?/g,'\n')
  }
  async function snapshot(job,c){
    // Locate by hash first. Never read text before the recorded boundary.
    const ids=await Promise.all(c.articles.map(e=>hash(e.dataset.messageId)))
    const i=ids.indexOf(job.anchor)
    if(i<0)return {error:'lost'}
    const rows=[{id:ids[i]}]
    for(let n=i+1;n<ids.length;n++){
      const e=c.articles[n]
      if(!e.isConnected)return {wait:true}
      const self=e.classList.contains('self'),dot=e.dataset.dotMessage==='true'
      rows.push({id:ids[n],role:self===dot?'unknown':self?'me':'dot',pending:e.classList.contains('pending'),text:content(e)})
    }
    return DotTurn.match(job,rows)
  }
  function guard(p,c){
    return c&&c.path===p.path&&c.field===p.field&&p.tail===c.tail&&c.tail.isConnected&&
      document.hidden&&action===p.seq&&!c.busy&&!c.unsafe&&readEditor(c.field)===p.text&&
      !c.send.disabled&&c.send.getAttribute('aria-disabled')!=='true'&&Date.now()<p.until
  }
  function watch(c,job){
    watcher?.disconnect()
    turn={ticket:job.ticket,manual:false,active:false,seq:action,path:c.path}
    watcher=new MutationObserver(()=>{
      if(!turn||!c.host.isConnected)return
      if(activity(c.host)===true){
        if(turn.quiet&&turn.signature&&!turn.shared)turn.overlap=true
        if(!turn.observedAnswer)turn.active=true
      }
      const last=[...c.host.querySelectorAll('article.message-row')].at(-1)
      if(last?.dataset.dotMessage==='true'&&last!==c.tail)turn.observedAnswer=true
    })
    watcher.observe(c.host,{subtree:true,childList:true,attributes:true,attributeFilter:['data-visible','data-active']})
    setTimeout(()=>{if(turn?.ticket===job.ticket){watcher.disconnect();turn=null}},620000)
  }
  async function handle(job){
    const c=composer()
    if(!c)return {state:'offline'}
    const finger=await hash(c.path),last=await hash(c.tail.dataset.messageId)
    if(job.op==='probe'){
      const result={state:c.state,finger,page,last}
      if(globalThis.agentHubPrivateWorld===true&&globalThis.agentHubHiddenHost===true&&
         job.history===finger&&c.state==='ready'){
        const rows=[],seen=new Map()
        let size=0
        for(const el of c.articles.slice(-300).reverse()){
          const self=el.classList.contains('self'),dot=el.dataset.dotMessage==='true'
          if(self===dot||el.classList.contains('pending'))continue
          const body=content(el)
          if(!body?.trim()||body.length>65536)continue
          if((size+=body.length)>110000)break
          const ts=Date.parse(el.querySelector('time[datetime]')?.dateTime)
          const row={key:await hash(el.dataset.messageId),body,ts:ts||null,role:self?'me':'agent'}
          rows.push(row)
          seen.set(el,row)
        }
        // The row before each one, so the Hub can tell an unbroken run of Dot's own
        // messages. Only Dot's own unreadable cards may be stepped over.
        for(const [el,row] of seen){
          let i=c.articles.indexOf(el)-1
          while(i>=0&&!seen.has(c.articles[i])&&c.articles[i].dataset.dotMessage==='true'&&
            !c.articles[i].classList.contains('self'))i--
          if(i>=0)row.prev=await hash(c.articles[i].dataset.messageId)
        }
        if(rows.length&&composer()?.tail===c.tail)result.history={rows:rows.reverse()}
      }
      return result
    }
    if(page!==job.page||finger!==job.finger||!job.ticket)return {error:'changed'}
    if(job.op==='prepare'){
      if(last!==job.anchor||c.state!=='ready'||!job.text||job.text.length>16000)return {error:'blocked'}
      const p={ticket:job.ticket,path:c.path,field:c.field,seq:action,tail:c.tail,text:job.text,until:Date.now()+12000}
      prepared=null
      const fresh=composer()
      if(!fresh||fresh.state!=='ready'||fresh.field!==p.field||fresh.tail!==p.tail||fresh.path!==p.path)return {error:'blocked'}
      const data=new DataTransfer()
      data.setData('text/plain',job.text)
      fresh.field.dispatchEvent(new ClipboardEvent('paste',{clipboardData:data,bubbles:true,cancelable:true}))
      await pause(160)
      if(!guard(p,composer()))return {error:'draft'}
      prepared=p
      return {prepared:true}
    }
    if(job.op==='click'){
      const p=prepared
      prepared=null
      if(!p||p.ticket!==job.ticket||!guard(p,c)||!guard(p,composer()))return {error:'draft'}
      watch(c,job)
      c.send.click()
      return {clicked:true}
    }
    if(job.op==='read'){
      if(job.manual&&turn?.ticket!==job.ticket){
        watcher?.disconnect()
        turn={ticket:job.ticket,manual:true,seq:action,path:c.path}
      }
      if(turn?.ticket!==job.ticket||turn.overlap||action!==turn.seq||turn.path!==c.path)return {error:'changed'}
      const pair=await snapshot(job,c)
      const after=composer()
      if(!after||after.path!==c.path||after.tail!==c.tail||turn.seq!==action)return {wait:true}
      turn.shared=job.shared===true
      const result=DotTurn.observe(turn,pair,c.busy||after.busy,Date.now())
      if(result.answers||result.error)watcher?.disconnect()
      return result
    }
    return {error:'changed'}
  }
  // WebView2 loads this file only inside its private, top-frame execution world.
  if(globalThis.agentHubPrivateWorld===true){
    globalThis.agentHubHandle=handle
    return
  }
  const session=chrome.runtime.id
  chrome.runtime.onMessage.addListener((msg,sender,reply)=>{
    if(sender.id!==session||sender.tab||!msg)return
    handle(msg).then(reply,()=>reply({error:'changed'}))
    return true
  })
})()
