// Only loaded into the top frame's private WebView2 execution world.
// Duet textarea handling is adapted from Agent TinCan (LICENSE-TinCan.txt).
(() => {
  const agent=location.origin==='https://claude.ai'?'duet':location.origin==='https://muse.ai'?'muse':null
  const page=crypto.randomUUID(), route=location.href
  const hash=async s=>Array.from(new Uint8Array(await crypto.subtle.digest('SHA-256',new TextEncoder().encode(s))),
    b=>b.toString(16).padStart(2,'0')).join('')
  const visible=e=>e.isConnected&&e.getClientRects().length&&getComputedStyle(e).visibility!=='hidden'
  const all=(el,q)=>[...el.querySelectorAll(q)].filter(visible)
  const one=(el,q)=>{const a=all(el,q);return a.length===1?a[0]:null}
  const label=b=>(b.getAttribute('aria-label')||b.getAttribute('title')||b.textContent||'').trim()
  const sendLabel=/^(send( message)?|傳送(訊息)?|送出(訊息)?|发送(消息)?)$/i
  const stopLabel=/^(stop|cancel|remove|delete|停止|取消|移除|刪除|中止|删除)/i
  const editors='textarea,[contenteditable="true"][role=textbox],[contenteditable="true"][data-lexical-editor],[data-hatch-composer-root] [contenteditable="true"]'
  const article='article,[role=article]'
  let prepared,inserting,turn,seq=0,museTail='',stableSince=0,localEditor=false
  const started=Date.now()
  for(const event of ['pointerdown','keydown','beforeinput','paste','drop'])
    window.addEventListener(event,e=>{
      if(!e.isTrusted)return
      if(event==='beforeinput'&&inserting&&!inserting.entered&&e.target===inserting.field&&
          e.inputType==='insertText'&&e.data===inserting.text){
        inserting.entered=true
        return
      }
      seq++
    },true)
  function author(e){
    if(agent==='muse'&&e.hasAttribute('data-message-item')){
      if(e.dataset.messageRole==='user'&&e.dataset.messageSide==='user')return 'me'
      if(e.dataset.messageRole==='assistant'&&e.dataset.messageSide==='agent')return 'agent'
      return 'unknown'
    }
    if(agent==='duet'&&e.hasAttribute('data-row-id'))e=e.closest('[role=article]')||e
    const name=(e.dataset.messageAuthorRole||e.dataset.authorRole||e.dataset.senderRole||e.getAttribute('aria-label')||'').trim()
    if(/^(you|me|user|您|你|我|本人)$/i.test(name))return 'me'
    if(name==='assistant'||(agent==='duet'?/^(Claude|Claude Duet)$/i:/^(Muse|Meta Muse)$/i).test(name))return 'agent'
    return 'unknown'
  }
  function body(e){
    let el
    if(agent==='duet'&&e.hasAttribute('data-row-id')){
      el=one(e,'[data-row-bubble] [data-prose-font]')
    }else if(agent==='muse'&&e.hasAttribute('data-message-item')){
      el=author(e)==='me'?one(e,'.hatch-chat-groupable-bubble > p'):
         one(e,'[data-hatch-assistant-message-body] [data-hatch-plain-text],[data-hatch-assistant-message-body] [data-hatch-markdown-streaming]')
    }else el=one(e,'[data-message-body],[data-role="message-body"],.message-text')||
       one(e,':scope > [role="group"]')
    if(!el||el.querySelector('video,audio,iframe,img,canvas,[role=progressbar],button,time,[contenteditable=true]'))return null
    return el.innerText.replace(/\r\n?/g,'\n')
  }
  // Suggested replies under Duet's last message are drawn as one more article,
  // but they are temporary controls. Their ID must never stand for a message.
  const suggestion=e=>e.dataset.rowId?.startsWith('stock:')&&!e.querySelector('[data-row-bubble]')
  function screen(confirming=false){
    // Input.insertText gives the embedded editor DOM focus. The Win32 host
    // checks its own hidden/non-foreground state on every worker command.
    const painting=globalThis.agentHubHiddenHost===true&&(!document.hasFocus()||
      agent==='muse'&&localEditor&&globalThis.agentHubPrivateWorld===true)
    if(!agent||window!==window.top||(!confirming&&!document.hidden&&!painting)||location.href!==route||location.search||location.hash)return null
    if(all(document,'[role=dialog],[aria-modal=true],input[type=password]').length)return null
    const museRoot=agent==='muse'&&one(document,'[data-hatch-composer-root]')
    const field=one(museRoot||document,editors)
    if(!field||field.readOnly||field.disabled||field.getAttribute('aria-disabled')==='true')return null
    const prompt=field.getAttribute('aria-label')||field.getAttribute('placeholder')||''
    if(agent==='duet'){
      if(!/^\/(duet|messages)\/?$/.test(location.pathname)||!['傳送訊息給 Claude Duet','Message Claude Duet','发送消息给 Claude Duet'].includes(prompt))return null
    }else if(museRoot){
      if(!sendLabel.test(prompt)&&!/Muse/i.test(prompt)&&!field.isContentEditable)return null
    }else if(!/Muse/i.test(prompt)||/#/.test(prompt))return null
    let box=museRoot||field.parentElement
    for(let i=0;box&&i<7;i++,box=box.parentElement)if(all(box,'button').length)break
    if(!box||box===document.body||box.querySelector(article))return null
    const buttons=all(box,'button')
    if(!buttons.length||buttons.length>9||all(box,editors).length!==1)return null
    const send=buttons.filter(b=>sendLabel.test(label(b)))
    const unsafe=send.length>1||buttons.some(b=>stopLabel.test(label(b)))||
      all(box,'[aria-busy=true],[role=progressbar],[role=alert],img,video,audio,[aria-expanded=true]').length||
      [...box.querySelectorAll('input[type=file]')].some(e=>e.files?.length)
    const chat=agent==='duet'?one(document,'[data-messages-chat]'):one(document,'[data-hatch-chat-content] [role=log][data-hatch-chat-column]')
    let rows=all(document,article).slice(-24)
    if(chat&&agent==='duet'){
      const articles=all(chat,'[role=article]')
      const end=articles.at(-1)
      if(!end||!end.dataset.messagePosition||end.dataset.messagePosition!==end.dataset.messageCount)return null
      while(articles.length&&suggestion(articles.at(-1)))articles.pop()
      const tail=articles.at(-1),extra=end===tail?0:+end.dataset.messagePosition-+tail?.dataset.messagePosition
      if(!tail||end!==tail&&extra!==all(chat,'[role=article]').length-articles.length)return null
      rows=articles.flatMap(el=>el.hasAttribute('data-row-id')?[el]:all(el,'[data-row-id]'))
        .filter(el=>!suggestion(el)&&!(el.dataset.rowId.startsWith('day:')&&el.querySelector(':scope > h2')&&!el.querySelector('[data-row-bubble]'))).slice(-24)
      if(!rows.length||rows.at(-1).closest('[role=article]')!==tail)return null
    }else if(chat&&agent==='muse'){
      if(!museRoot||location.pathname!=='/')return null
      rows=all(chat,'[data-message-item][data-message-id]').filter(e=>!e.hasAttribute('data-message-search-surrogate')&&!e.hasAttribute('data-message-accessibility-surrogate')).slice(-24)
    }
    if(!rows.length||rows.some(e=>e.querySelector(article))||author(rows.at(-1))==='unknown')return null
    const failed=agent==='duet'&&rows.some(e=>e.dataset.rowUnsent==='true'||e.querySelector('[data-failed-line]'))
    const busy=all(document,'[data-is-streaming=true],[data-streaming=true],[data-typing=true],[data-hatch-markdown-streaming=true]').length>0||
      all(rows.at(-1),'[aria-busy=true]').length>0
    const draft=!!((field.value??field.textContent)||field.querySelector('img,[contenteditable=false]'))
    const main=!!chat&&rows.some(e=>author(e)==='me')&&rows.some(e=>author(e)==='agent')&&
      rows.every(e=>e.dataset.rowId||e.dataset.messageId)
    return {field,box,rows,main,tail:rows.at(-1),send:send[0],state:unsafe||failed?'blocked':busy?'busy':draft?'draft':'ready'}
  }
  async function identity(e){
    const k=e.dataset.rowId||e.dataset.messageId||e.dataset.messageUuid||e.dataset.mid
    const text=k?null:body(e)
    if(!k&&!text)return null
    const stamp=e.querySelector('time[datetime]')?.dateTime||''
    return hash(JSON.stringify([agent,route,author(e),k||[stamp,text]]))
  }
  const pause=ms=>new Promise(r=>setTimeout(r,ms))
  // Only on the next owner-initiated delivery. Duet virtualizes the list
  // (often just 20 rows). Seek the exact saved ID, never compare snippets.
  async function findWitness(job,c,last,finger){
    if(!job.seek||job.seek!==finger||!globalThis.agentHubHiddenHost||!globalThis.agentHubPrivateWorld||
       !/^[0-9a-f]{64}$/.test(job.witness)||document.hasFocus())return false
    const chat=one(document,'[data-messages-chat]'),original=seq
    if(!chat||!chat.contains(c.tail))return false
    let scroller=c.tail.parentElement
    while(scroller&&!(scroller.scrollHeight>scroller.clientHeight+10&&
      /^(auto|scroll)$/.test(getComputedStyle(scroller).overflowY)))scroller=scroller.parentElement
    if(!scroller||scroller.scrollHeight-scroller.scrollTop-scroller.clientHeight>60)return false
    let found=false
    try{
      for(let i=0;i<4&&!found;i++){
        if(!chat.isConnected||seq!==original||document.hasFocus()||route!==location.href)return false
        scroller.scrollTop=Math.max(0,scroller.scrollTop-Math.max(300,scroller.clientHeight*.85))
        await pause(scroller.scrollTop<5?900:400)
        const rows=all(chat,'[data-row-id]').filter(e=>e.closest('[role=article]')&&
          e.dataset.rowId&&!e.dataset.rowId.startsWith('day:')&&author(e)!=='unknown').slice(-160)
        const ids=await Promise.all(rows.map(identity))
        found=ids.some((id,n)=>id===job.witness&&rows[n].isConnected)
      }
    }finally{
      if(scroller.isConnected&&seq===original&&!document.hasFocus()){
        scroller.scrollTop=scroller.scrollHeight
        await pause(500)
      }
    }
    const after=screen()
    return !!(found&&after?.main&&after.state==='ready'&&seq===original&&
      after.tail.isConnected&&await identity(after.tail)===last)
  }
  // innerText omits list markers, emphasis and link targets. Read only the
  // already-loaded main transcript, using the same IDs as NativeHistory.
  async function museSource(c){
    if(agent!=='muse'||!c.main||c.state!=='ready'||route!=='https://muse.ai/'||
        globalThis.agentHubPrivateWorld!==true||globalThis.agentHubHiddenHost!==true)return null
    const read=async()=>{
      const name='hatch-chat-cache'
      if(!(await indexedDB.databases()).some(x=>x.name===name))return null
      const req=q=>new Promise((resolve,reject)=>{
        q.onsuccess=()=>resolve(q.result)
        q.onerror=()=>reject(q.error)
      })
      const open=indexedDB.open(name)
      open.onupgradeneeded=()=>open.transaction.abort()
      const db=await req(open)
      try{
        const store=db.transaction('main-transcripts','readonly').objectStore('main-transcripts')
        const all=await req(store.getAll(undefined,2))
        if(all.length!==1||!Array.isArray(all[0].messageIds)||!all[0].messagesById)return null
        const {messageIds,messagesById}=all[0]
        const source=new Map()
        for(const el of c.rows){
          const role=author(el)==='me'?'user':author(el)==='agent'?'assistant':null
          if(!role)continue
          const id=el.dataset.messageId
          if(!id||!messageIds.includes(id)||messageIds.indexOf(id)!==messageIds.lastIndexOf(id))continue
          const m=messagesById[id]
          if(m?.messageId!==id||m.role!==role||m.isTextStreaming||m.contentElision!=null||m.delivery!=null)continue
          if(typeof m.content==='string'&&m.content.trim()&&m.content.length<=65536&&!m.content.includes('\0'))
            source.set(id,m.content)
        }
        return source
      }finally{db.close()}
    }
    try{return await Promise.race([read(),pause(1200).then(()=>null)])}catch{return null}
  }
  function transcriptText(el,source){
    if(source&&((author(el)==='agent'&&el.querySelector('[data-hatch-assistant-message-body]'))||author(el)==='me')){
      const text=source.get(el.dataset.messageId)
      if(text!==undefined)return text
    }
    return body(el)
  }
  // Duet turns "1. …" into <ol><li>…</li></ol>. innerText drops
  // the markers. Rebuild only visible, flat lists and require full equality.
  function duetQuestion(row,rendered,expected){
    if(!rendered||rendered===expected)return rendered
    const root=one(row,'[data-row-bubble] [data-prose-font]')
    if(!root||!root.querySelector(':scope > ol'))return rendered
    const lines=[]
    for(const child of root.childNodes){
      if(child.nodeType===Node.TEXT_NODE&&!child.textContent.trim())continue
      if(child.nodeType!==Node.ELEMENT_NODE||!visible(child))return rendered
      if(child.tagName==='P'){lines.push(child.innerText);continue}
      if(child.tagName!=='OL'||child.reversed||child.querySelector('ol,ul'))return rendered
      let n=child.start
      for(const li of child.childNodes){
        if(li.nodeType===Node.TEXT_NODE&&!li.textContent.trim())continue
        if(li.nodeName!=='LI'||li.hasAttribute('value')||!visible(li))return rendered
        lines.push(n+'. '+li.innerText)
        n++
      }
    }
    const candidate=lines.join('\n')
    return candidate===expected?candidate:rendered
  }
  function museReady(c,last){
    // The textarea retains its prehydration attribute until the first input.
    // Check transcript readiness separately. sameDraft then verifies the live
    // editor (including a replacement editor), final text and enabled button.
    return c.main&&navigator.onLine&&document.readyState==='complete'&&
      last===museTail&&Date.now()-started>=12000&&Date.now()-stableSince>=8000
  }
  function sameDraft(p,c){
    const value=c?.field.value??c?.field.innerText
    const editor=c&&(c.field===p.field||agent==='muse'&&p.field.hasAttribute('data-hatch-composer-prehydration-input')&&
      !p.field.isConnected&&p.box===c.box&&c.field.isContentEditable)
    return editor&&c.tail===p.tail&&seq===p.seq&&c.state==='draft'&&value===p.text&&
      c.send&&!c.send.disabled&&c.send.getAttribute('aria-disabled')!=='true'&&Date.now()<p.until
  }
  function museEditorReady(c,p){
    return !!c&&c.main&&navigator.onLine&&document.readyState==='complete'&&
      (!c.field.hasAttribute('data-hatch-composer-prehydration-input')||
       p.entered===true&&localEditor&&document.activeElement===c.field&&p.field===c.field)&&
      (c.field.isContentEditable||c.field instanceof HTMLTextAreaElement)
  }
  async function handle(job){
    if(job.op==='verifyInsert'&&inserting?.entered&&job.ticket===inserting.ticket&&job.page===page&&
       inserting.seq===seq&&job.text===inserting.text)localEditor=true
    let c=screen(job.op==='bind')
    if(!c&&job.op==='verifyInsert'){
      for(let n=0;n<6&&!c;n++){await pause(100);c=screen()}
      if(!c)return {error:'draft'}
    }
    if(!c&&job.op==='read'&&job.page===page&&location.href===route)return {wait:true}
    if(!c)return {state:/just a moment|請稍候|verify you are/i.test(document.title)?'verification':
      all(document,'input[type=password],input[type=email]').length?'login':'unsupported'}
    const finger=await hash(agent+'|'+route)
    const museIds=agent==='muse'?c.rows.map(el=>el.dataset.messageId):null
    const ids=await Promise.all(c.rows.map(identity))
    const last=ids.at(-1)
    if(!last||!c.tail.isConnected)return job.op==='read'?{wait:true}:{state:'unsupported'}
    if(job.op==='bind')return {state:c.state,proof:last}
    if(job.op==='probe'){
      const result={state:c.state,page,agent,finger,last,recent:ids.filter(Boolean),main:c.main}
      // Earlier IDs are proof only. Do not expand the private import window.
      if(agent==='duet'&&c.main&&c.state==='ready'&&job.witness&&!ids.includes(job.witness)){
        const chat=one(document,'[data-messages-chat]')
        const rows=chat?all(chat,'[data-row-id]').filter(e=>e.closest('[role=article]')&&
          e.dataset.rowId&&!e.dataset.rowId.startsWith('day:')&&author(e)!=='unknown').slice(-160):[]
        const refs=await Promise.all(rows.map(identity))
        if(screen()?.tail!==c.tail||!rows.every(e=>e.isConnected))return {state:'loading'}
        if(refs.includes(job.witness)||await findWitness(job,c,last,finger))
          result.earlier=job.witness
      }
      // Muse initially renders the previous disk snapshot before live chat hydrates.
      if(agent==='muse'){
        if(last!==museTail||c.state!=='ready'){museTail=last;stableSince=Date.now()}
        if(c.state==='ready'&&!museReady(c,last))return {state:'loading'}
      }
      if(globalThis.agentHubPrivateWorld===true&&globalThis.agentHubHiddenHost===true&&
          job.history===finger&&c.state==='ready'&&c.main){
        const source=await museSource(c)
        if(source&&c.rows.some((el,i)=>!el.isConnected||el.dataset.messageId!==museIds[i]))return result
        const rows=[],kept=new Map()
        let size=0
        for(let i=c.rows.length-1;i>=0;i--){
          const el=c.rows[i],role=author(el)
          if(!ids[i]||role==='unknown'||el.dataset.rowUnsent==='true'||el.querySelector('[data-failed-line]'))continue
          const text=transcriptText(el,source)
          if(!text?.trim()||text.length>65536)continue
          if((size+=text.length)>110000)break
          const ts=Date.parse(el.querySelector('time[datetime]')?.dateTime)
          const row={key:ids[i],body:text,ts:ts||null,role}
          kept.set(i,row)
          const article=el.closest('[role=article]')
          if(agent==='duet'&&role==='agent'&&i>0&&article&&c.rows[i-1].closest('[role=article]')===article&&
              author(c.rows[i-1])==='agent')row.continues=ids[i-1]
          rows.push(row)
        }
        // The row before each one, so the Hub can tell an unbroken run of the
        // agent's own messages. Only its own unreadable cards may be stepped over.
        for(const [i,row] of kept){
          let k=i-1
          while(k>=0&&!kept.has(k)&&author(c.rows[k])==='agent')k--
          if(ids[k])row.prev=ids[k]
        }
        if(rows.length&&screen()?.tail===c.tail)result.history={rows:rows.reverse()}
      }
      return result
    }
    if(job.page!==page||job.finger!==finger||!job.ticket)return {error:'changed'}
    if(job.op==='prepare'||job.op==='verifyInsert'){
      let p
      if(job.op==='verifyInsert'){
        p=inserting;inserting=null
        if(!p||agent!=='muse'||job.ticket!==p.ticket||p.text!==job.text||p.seq!==seq||
            job.anchor!==last||!p.entered)return {error:'draft'}
      }else{
        if(agent==='muse'&&!museReady(c,last))return {error:'changed'}
        if(c.state!=='ready'||last!==job.anchor||!job.text||job.text.length>16000||
           ids.indexOf(last)!==ids.length-1)return {error:'blocked'}
        p={ticket:job.ticket,text:job.text,field:c.field,box:c.box,tail:c.tail,seq,until:Date.now()+12000}
        prepared=inserting=null
        const fresh=screen()
        if(!fresh||fresh.field!==p.field||fresh.tail!==p.tail||fresh.state!=='ready')return {error:'changed'}
        if(agent==='muse'&&c.field.hasAttribute('data-hatch-composer-prehydration-input')){
          if(!globalThis.agentHubHiddenHost||document.activeElement!==c.field||job.manual)
            return {error:'changed'}
          inserting=p
          return {insert:true}
        }else if(c.field instanceof HTMLTextAreaElement){
          Object.getOwnPropertyDescriptor(HTMLTextAreaElement.prototype,'value').set.call(c.field,job.text)
          c.field.dispatchEvent(new InputEvent('input',{bubbles:true,inputType:'insertText',data:job.text}))
        }else{
          const data=new DataTransfer()
          data.setData('text/plain',job.text)
          c.field.dispatchEvent(new ClipboardEvent('paste',{clipboardData:data,bubbles:true,cancelable:true}))
        }
      }
      let stable=null,first=-1
      for(let n=0;n<(agent==='muse'?60:35);n++){
        await pause(160)
        const draft=screen()
        if(!sameDraft(p,draft)){stable=null;continue}
        if(agent==='muse'){
          if(first<0)first=n
          // Accept the live editor or a confirmed WebView text insertion
          // into the same active field, never the button state alone.
          if(!museEditorReady(draft,p)){stable=null;continue}
          if(!stable||stable.field!==draft.field||stable.button!==draft.send){
            stable={field:draft.field,button:draft.send,since:Date.now()}
            continue
          }
          if(Date.now()-stable.since<2200)continue
          p.button=draft.send
        }
        p.field=draft.field;prepared=p
        return agent==='muse'?{prepared:true,first,settled:n,rich:draft.field.isContentEditable}:{prepared:true}
      }
      return {error:'draft',first,pre:!!screen()?.field.hasAttribute('data-hatch-composer-prehydration-input')}
    }
    if(job.op==='click'){
      const p=prepared
      prepared=null
      if(!p||p.ticket!==job.ticket||job.manual||job.text!==p.text||last!==job.anchor||
          agent==='muse'&&(!museEditorReady(c,p)||p.button!==c.send)||
          !sameDraft(p,c)||!sameDraft(p,screen()))return {error:'changed'}
      turn={ticket:job.ticket,seq,active:false}
      c.send.click()
      return {clicked:true}
    }
    if(job.op!=='read')return {error:'changed'}
    if(job.manual&&job.ticket!==turn?.ticket)turn={ticket:job.ticket,seq,manual:true}
    if(!turn||turn.ticket!==job.ticket||turn.seq!==seq)return {error:'changed'}
    const i=ids.indexOf(job.anchor)
    if(agent==='muse'&&job.echo&&!ids.includes(job.echo)&&c.main&&c.state==='ready'){
      if(!turn.missing)turn.missing=Date.now()
      return Date.now()-turn.missing>8000?{error:'echo_missing'}:{wait:true}
    }
    turn.missing=0
    if(i<0||i!==ids.lastIndexOf(job.anchor))return {error:'lost'}
    const source=i+1<c.rows.length?await museSource(c):null
    if(source&&c.rows.some((el,j)=>!el.isConnected||el.dataset.messageId!==museIds[j]))return {wait:true}
    const rows=[{id:ids[i]}]
    for(let ix=i+1;ix<c.rows.length;ix++){
      const el=c.rows[ix],role=author(el)
      if(el.dataset.rowUnsent==='true'||el.querySelector('[data-failed-line]'))return {error:'unsent'}
      if(el.dataset.rowId&&!el.dataset.rowId.startsWith('cmsg_'))return {wait:true}
      if(role==='unknown'||!ids[ix])return {error:'overlap'}
      const rendered=transcriptText(el,source)
      const text=agent==='duet'&&role==='me'&&ix===i+1?duetQuestion(el,rendered,job.text):rendered
      if(!text||!el.isConnected||el.dataset.rowId&&!el.querySelector('[role=status]'))return {wait:true}
      const box=agent==='duet'&&role==='agent'&&el.closest('[role=article]')
      rows.push({id:ids[ix],role:role==='me'?'me':'dot',text,
        joined:!!box&&author(c.rows[ix-1])==='agent'&&c.rows[ix-1].closest('[role=article]')===box})
    }
    const pair=DotTurn.match(job,rows)
    if(pair.error||pair.wait)return pair
    if(screen()?.tail!==c.tail)return {wait:true}
    const receipt={echo:pair.echo}
    if(agent==='muse'&&c.state==='ready')receipt.persisted=source?.get(museIds[i+1])===job.text
    if(!pair.answers.length||c.state!=='ready'){
      turn.sample=null
      return receipt
    }
    const signature=JSON.stringify(pair)
    if(turn.sample!==signature){turn.sample=signature;turn.since=Date.now()}
    // Duet can publish a progress message, run a tool, then append several paragraphs.
    const said=pair.answers.map(a=>a.text).join('\n'),tail=pair.answers.at(-1).text
    const open=agent==='duet'&&job.shared&&said.split('〔起').length>said.split('〔止').length
    const more=!!job.shared&&(open||DotTurn.promise(tail.replace(/〔[起止][0-9a-f]{16}〕/g,'').trim()))
    const progress=more||agent==='duet'&&/(再看一下|我先|查一下|查一查|找一下|正在|稍等|let me (check|look)|checking now)/i.test(tail)
    const settle=progress?75000:agent==='duet'&&job.shared?22000:10000
    return Date.now()-turn.since<=settle?receipt:more?{...pair,more:true}:pair
  }
  globalThis.agentHubHandle=handle
})()
