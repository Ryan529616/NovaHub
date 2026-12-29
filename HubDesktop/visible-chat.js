// Only invoked by the desktop review form, never the background reader, and
// only in the foreground except for 'idle'. The native host owns the review,
// the durable hold and the one click.
(function checkChat(q){
  const no={ok:false}
  const url=location.href.replace(/\/$/,'')
  const ig=/^https:\/\/www\.instagram\.com\/direct\/t\/[1-9]\d{0,39}$/.test(url)
  if((!ig&&!/^https:\/\/www\.facebook\.com\/messages\/(?:e2ee\/)?t\/[1-9]\d{0,39}$/.test(url))||
     url!==q.url.replace(/\/$/,'')||window!==top||q.op!=='idle'&&(document.visibilityState!=='visible'||!navigator.onLine))return no
  const norm=s=>(s||'').replace(/[\u200e\u200f]/g,'').trim()
  const live=e=>e.isConnected&&e.getClientRects().length&&!e.closest('[aria-hidden=true],[hidden],[inert]')&&getComputedStyle(e).visibility!=='hidden'
  const all=(root,sel)=>[...root.querySelectorAll(sel)].filter(live)
  if(all(document,'[aria-modal=true],[role=dialog],input[type=password],[autocomplete=current-password]').length)return no
  const composer=b=>!b.closest('nav,aside,[role=navigation],[role=search],[role=log],[role=article],article')&&
    (/message|訊息|消息|傳送|輸入文字/i.test([b.getAttribute('aria-label'),b.getAttribute('aria-placeholder'),b.placeholder].join(' '))||b.dataset.lexicalEditor==='true')
  const attached=root=>!!root.querySelector('[data-attached],[data-attachment-preview],[data-reply-preview],[aria-label="Remove attachment"],[aria-label="移除附件"],[aria-label="Cancel reply"],[aria-label="取消回覆"]')||
    all(root,'[aria-label]').some(e=>!e.closest('[role=log],[role=grid],article,[role=article]')&&
      /^(?:remove (?:photo|file|image|video|attachment)|cancel (?:reply|edit|recording)|移除(?:相片|照片|圖片|檔案|影片|附件)|取消(?:回覆|編輯|錄音))/iu.test(norm(e.getAttribute('aria-label'))))||
    [...root.querySelectorAll('input[type=file]')].some(f=>f.files?.length)
  // Asked while the page is out of sight: may the host close it? Yes only when the message box was found and
  // nothing typed, pasted or attached would be lost. Never returns any of it.
  if(q.op==='idle'){
    const edits=[...document.querySelectorAll('[contenteditable=true],textarea')]
    return {ok:edits.some(composer)&&!attached(document)&&!edits.some(b=>
      String(b.value??b.innerText??'').replace(/[\s\u200b-\u200f\ufeff]/g,'')||b.querySelector('img,video,audio'))}
  }
  // Only the site's current viewer field. Never inspect credentials or storage.
  const accounts=new Set()
  for(const n of document.querySelectorAll('script[type="application/json"][data-sjs]')){
    const re=ig?/"PolarisViewer",\[\],\{[^{}]{0,240}"data":\{[^{}]{0,1000}?"id":"([1-9]\d{3,23})"/g:
      /"CurrentUserInitialData",\[\],\{[^{}]{0,1500}?"USER_ID":"([1-9]\d{3,23})"/g
    for(const m of n.textContent.matchAll(re))accounts.add(m[1])
  }
  const viewer=accounts.size===1?[...accounts][0]:''
  if(!viewer||q.viewer&&viewer!==q.viewer||!q.name)return no
  const boxes=all(document,'[contenteditable=true][role=textbox],textarea').filter(b=>
    composer(b)&&!b.disabled&&b.getAttribute('aria-disabled')!=='true')
  if(boxes.length!==1)return no
  const box=boxes[0]
  let panel
  for(let r=box.parentElement;r&&r!==document.body;r=r.parentElement){
    if(r.querySelector('nav,aside,[role=navigation],a[href*="/direct/t/"],a[href*="/messages/t/"],a[href*="/messages/e2ee/t/"]'))break
    const labels=all(r,'header h1,header h2,header [dir=auto],h1,h2,[role=heading],[role=banner] [dir=auto],a[href*="/profile/"] [dir=auto],a[href*="/user/"] [dir=auto]')
      .filter(e=>!e.closest('[role=log],[role=grid],[role=article],[role=row],article,[contenteditable=true]'))
    if(!labels.length)continue
    const matching=labels.filter(e=>norm(e.innerText)===q.name)
    if(matching.filter(e=>!matching.some(x=>x!==e&&e.contains(x))).length===1)panel=r
    break
  }
  if(!panel)return no
  const logs=all(panel,'[role=log],[role=grid],div[aria-label*="Messages in"],div[aria-label*="這個對話中的訊息"]')
  const roots=logs.filter(e=>!logs.some(x=>x!==e&&x.contains(e)))
  if(roots.length>1)return no
  const candidates=all(roots[0]||panel,'[role=row],[role=article],article,[data-message-id]')
    .filter(e=>!e.contains(box)&&!e.closest('nav,aside,header,blockquote,[contenteditable=true]'))
  const nodes=candidates.filter(e=>!candidates.some(x=>e!==x&&e.contains(x))).slice(-48)
  function message(el,includeImage){
    const eligible=all(el,'[data-message-text],[dir=auto],[data-lexical-text=true]')
      .filter(e=>!e.closest('button,[role=button],time,blockquote,[role=toolbar],[role=heading],[role=status]'))
    const body=eligible.filter(e=>!eligible.some(x=>x!==e&&e.contains(x))).map(e=>norm(e.innerText)).filter(Boolean).join('\n')
    const label=norm(el.getAttribute('aria-label'))
    const mine=/^(?:You sent(?: a message)?(?:\b|:)|你傳送了|你傳送的訊息)/iu.test(label)
    const peer=[' sent a message',' 傳送了訊息','傳送了訊息'].some(end=>label===q.name+end)
    const quote=norm(el.querySelector('blockquote')?.innerText).slice(0,260)
    const at=Date.parse(el.querySelector('time[datetime]')?.getAttribute('datetime'))||0
    let image=''
    if(includeImage){
      const photos=all(el,'img').filter(i=>i.complete&&i.naturalWidth>=80&&i.naturalHeight>=80&&
        i.clientWidth>=70&&i.clientHeight>=70&&!i.closest('a,blockquote,header,[role=heading]'))
      if(photos.length===1)try{
        const img=photos[0],c=document.createElement('canvas'),s=Math.min(1,360/Math.max(img.naturalWidth,img.naturalHeight))
        c.width=Math.round(s*img.naturalWidth);c.height=Math.round(s*img.naturalHeight)
        c.getContext('2d').drawImage(img,0,0,c.width,c.height)
        const jpg=c.toDataURL('image/jpeg',.77)
        if(jpg.length<90000)image=jpg
      }catch{/* Cross-origin images stay on the official page. */}
    }
    const status=all(el,'[role=status][aria-label],svg[aria-label],[data-delivery-status]')
      .filter(e=>!e.closest('[data-message-text],blockquote,button,[role=button],[dir=auto]'))
      .map(e=>e.getAttribute('data-delivery-status')||e.getAttribute('aria-label'))
    const delivery=status.length!==1?'':/^(Delivered|已送達)$/i.test(status[0])?'delivered':
      /^(Read|Seen|已讀)$/i.test(status[0])?'read':/^(Sent|已傳送|已送出)$/i.test(status[0])?'accepted':''
    const id=el.getAttribute('data-message-id')||''
    const ref=el.getAttribute('data-reply-to-message-id')||el.querySelector('blockquote')?.getAttribute('data-message-id')
    const replyTo=ref&&ref!==id&&ref.length<=256?ref:null
    return {id,replyTo,text:body,quote,at,mine,known:mine!==peer,image,delivery:mine?delivery:''}
  }
  const messages=nodes.map(e=>message(e,false))
  if(!messages.length||!['history','receipt','track'].includes(q.op)&&!messages.at(-1).text)return no
  const signature=m=>[m.id,m.text,m.mine,m.known,m.quote,m.at]
  const tail=JSON.stringify(messages.slice(-3).map(signature))
  const value=()=>String(box.value??box.innerText??'').replace(/\r\n/g,'\n')
  if(q.op==='history'){
    let bytes=0
    const history=nodes.slice(-24).reverse().map(e=>message(e,true)).filter(m=>{
      if(!m.known||!m.id||m.id.length>256||m.text.length>2000||!m.at||(!m.text&&!m.image)||
         messages.filter(x=>x.id===m.id).length!==1)return false
      if(bytes+m.image.length>300000){if(!m.text)return false;m.image=''}
      bytes+=m.image.length
      return true
    }).reverse()
    return {ok:true,viewer,history,examined:Math.min(24,nodes.length)}
  }
  if(q.op==='receipt'||q.op==='track'){
    // The echo must immediately follow the reviewed tail. Later incoming
    // messages can be present, but neither repeated tails nor duplicate echoes
    // are sufficient evidence. Never use a clipped prefix for acknowledgement.
    if(!q.viewer||!q.tail||!q.text||value().trim())return no
    const matches=[]
    for(let i=1;i<messages.length;i++){
      const prior=messages.slice(Math.max(0,i-3),i)
      if(JSON.stringify(prior.map(signature))===q.tail)matches.push(i)
    }
    if(matches.length!==1)return no
    const i=matches[0],m=messages[i]
    if(!m.id||m.id.length>256||!m.mine||!m.known||m.text!==q.text||
       messages.filter(x=>x.id===m.id).length!==1||
       messages.slice(i).filter(x=>x.mine&&x.text===q.text).length!==1||
       (!m.delivery&&q.op!=='track'))return no
    return {ok:true,viewer,delivery:m.delivery,receiptId:m.id}
  }
  // The automated path is text only. Never click through the site's own
  // attachment, recording, edit or reply workflows.
  if(attached(panel))return no
  if(q.op==='probe')return value().trim()||tail.length>24000?no:{ok:true,viewer,tail}
  if(!q.viewer||!q.text||q.text!==q.text.trim()||q.text.length>2000||tail!==q.tail)return no
  if(q.op==='fill'){
    if(value().trim())return no
    box.focus()
    if(!box.isConnected||document.activeElement!==box||value().trim()||document.hidden||location.href.replace(/\/$/,'')!==url)return no
    const again=checkChat({...q,op:'probe'})
    if(!again.ok||again.tail!==q.tail||!live(box)||document.activeElement!==box)return no
    return {ok:!!document.execCommand('insertText',false,q.text),viewer}
  }
  if(q.op!=='commit'||value()!==q.text)return no
  for(let r=box.parentElement;r&&r!==panel;r=r.parentElement){
    const buttons=all(r,'button,[role=button]').filter(b=>!b.disabled&&b.getAttribute('aria-disabled')!=='true'&&
      !b.closest('article,[role=article],[role=log],[role=grid]')&&
      /^(Send|Send message|傳送|送出|傳送訊息|发送)$/i.test(norm(b.getAttribute('aria-label')||b.innerText||b.querySelector('svg[aria-label]')?.getAttribute('aria-label'))))
    if(buttons.length>1)return no
    if(buttons.length===1){
      if(!r.contains(box)||value()!==q.text||document.hidden||!live(buttons[0]))return no
      buttons[0].click()
      return {ok:true,viewer}
    }
  }
  return no
})
