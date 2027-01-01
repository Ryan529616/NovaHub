// Runs only in a non-visible WebView at a selected inbox root. No clicks,
// focus, scrolling, history requests, input fields or conversation bodies.
(() => {
  const base=location.origin+location.pathname.replace(/\/$/,'')
  const site=base==='https://www.instagram.com/direct/inbox'?'instagram':
    /^https:\/\/www\.threads\.(net|com)\/messages$/.test(base)?'threads':
    base==='https://www.facebook.com/messages'?'messenger':''
  if(!site||location.search||location.hash||window!==window.top||!document.hidden)return {state:'route'}
  if(typeof navigator!=='undefined'&&navigator.onLine===false)return {state:'offline'}
  const shown=e=>e&&e.isConnected&&e.getClientRects().length&&!e.closest('[aria-hidden=true],[hidden],[inert]')
  const has=q=>[...document.querySelectorAll(q)].some(shown)
  if(has('input[type=password],[autocomplete=current-password]'))return {state:'login'}
  if(has('[aria-modal=true],[role=dialog]'))return {state:'prompt'}
  if(has('[role=log],[contenteditable=true][role=textbox]'))return {state:'route'}
  const ig=site==='instagram',fb=site==='messenger'
  const query=ig?'[role=navigation] [role=button][tabindex],a[href*="/direct/t/"]':'a[href*="/messages/"]'
  // Only the active inbox's viewer identifier. No cookie, browser storage,
  // network request, conversation data or traversal of the application's store.
  function instagramViewer(){
    const found=new Set()
    for(const node of document.querySelectorAll('script[type="application/json"][data-sjs]')){
      const s=node.textContent||'',at=s.indexOf('"PolarisViewer",[],{')
      if(at<0)continue
      const viewer=s.slice(at,at+4096)
      const data=/^"PolarisViewer",\[\],\{[^{}]{0,240}"data":\{/.exec(viewer)
      if(!data)continue
      let depth=1
      for(let i=data[0].length;i<viewer.length&&depth;i++){
        if(viewer[i]==='{'||viewer[i]==='['){depth++;continue}
        if(viewer[i]==='}'||viewer[i]===']'){depth--;continue}
        if(viewer[i]!=='"')continue
        if(depth===1&&viewer.startsWith('"id":"',i)){
          const match=/^"id":"([1-9]\d{3,23})"[,}]/.exec(viewer.slice(i,i+34))
          if(match)found.add(match[1])
        }
        while(++i<viewer.length&&viewer[i]!=='"')if(viewer[i]==='\\')i++
      }
    }
    return found.size===1?[...found][0]:''
  }
  // Some IG inboxes use buttons instead of anchors. Only trust fields
  // belonging to this exact rendered row. Never select the row to learn its URL.
  function instagramIds(row){
    if(!row.closest('[role=navigation]'))return null
    const k=Object.keys(row).find(key=>key.startsWith('__reactFiber$'))
    if(!k||row[k]?.stateNode!==row)return null
    const valid=v=>typeof v==='string'&&/^[1-9]\d{4,39}$/.test(v)
    let id='',alt='',confirmed=false
    for(let f=row[k],d=0;f&&d<24;f=f.return,d++){
      if(f!==row[k]&&f.stateNode?.nodeType===1&&f.stateNode.getAttribute('role')==='navigation')break
      const p=f.memoizedProps
      if(!p)continue
      if(p.threadFbidForSelection!=null||p.threadKeyForSelection!=null){
        if(id||!valid(p.threadFbidForSelection)||!valid(p.threadKeyForSelection))return null
        id=p.threadFbidForSelection;alt=p.threadKeyForSelection
      }
      const ref=p.viewerThreadRef
      if(id&&ref&&(ref.thread_fbid!=null||ref.thread_key!=null)){
        if(ref.thread_fbid!==id||ref.thread_key!==alt)return null
        confirmed=true
      }
      if(confirmed&&f.key===id)return {id:'/direct/t/'+id,alt:'/direct/t/'+alt}
    }
    return null
  }
  function facebookViewer(){
    const ids=new Set()
    for(const node of document.querySelectorAll('script[type="application/json"][data-sjs]')){
      for(const match of (node.textContent||'').matchAll(/"CurrentUserInitialData",\[\],\{[^{}]{0,1500}?"USER_ID":"([1-9]\d{3,23})"/g))ids.add(match[1])
    }
    return ids.size===1?[...ids][0]:''
  }
  const viewer=ig?instagramViewer():fb?facebookViewer():''
  const link=ig?/^\/direct\/t\/\d+\/?$/:fb?/^\/messages\/(?:e2ee\/)?t\/\d+\/?$/:/^\/messages\/(?:t\/)?\d+\/?$/
  const clean=e=>(e?.innerText||'').replace(/[\u200e\u200f]/g,'').trim()
  // Only interpret a dedicated time label after the preview, never digits
  // in the sender's name or in their message. Prefer absolute <time> values.
  const relative=(s,unitOnly=false)=>{
    s=(s||'').trim().toLowerCase().replace(/\s+/g,'')
    if(/^(?:剛剛|剛才|justnow|now)$/.test(s))return unitOnly?60:'ago:0'
    const match=/^(\d{1,5})([a-z]+|分鐘|分|秒鐘?|小時|天|日|星期|週|周|個月|月|年)(?:之?前)?$/.exec(s.replace(/ago$/,''))
    if(!match)return ''
    const scale=({秒:1,秒鐘:1,s:1,sec:1,secs:1,second:1,seconds:1,分鐘:60,分:60,m:60,min:60,mins:60,minute:60,minutes:60,
      小時:3600,h:3600,hr:3600,hrs:3600,hour:3600,hours:3600,天:86400,日:86400,d:86400,day:86400,days:86400,
      週:604800,周:604800,星期:604800,w:604800,wk:604800,wks:604800,week:604800,weeks:604800,
      個月:2592000,月:2592000,mo:2592000,months:2592000,month:2592000,年:31536000,y:31536000,year:31536000,years:31536000})[match[2]]
    return typeof scale==='number'?(unitOnly?scale:'ago:'+Number(match[1])*scale):''
  }
  // Only inspect the visible time label's own component, up to the row.
  // An activity timestamp alone might mean presence or a read receipt.
  function withinAge(ms,age,step){
    const elapsed=Date.now()-ms
    if(!Number.isSafeInteger(ms)||ms<1e12||elapsed<0||Math.abs(elapsed/1000-Number(age.slice(4)))>step+90)return ''
    return new Date(ms).toISOString()
  }
  function preciseTime(row,label,age,step){
    const k=Object.keys(label).find(key=>key.startsWith('__reactFiber$'))
    if(!k||label[k]?.stateNode!==label||!row.contains(label))return ''
    let stamp='',activity=''
    for(let f=label[k],d=0;f&&d<18;d++,f=f.return){
      if(f.stateNode===row)break
      const p=f.memoizedProps
      if(p?.timestampMsString!=null){
        if(stamp&&stamp!==p.timestampMsString)return ''
        stamp=p.timestampMsString
      }
    }
    for(let f=row[k],d=0;f&&d<20;d++,f=f.return){
      const value=f.memoizedProps?.viewerThreadRef?.last_activity_timestamp_ms
      if(value!=null){activity=value;break}
    }
    if(typeof stamp!=='string'||!/^\d{13}$/.test(stamp)||activity!==stamp)return ''
    return withinAge(Number(stamp),age,step)
  }
  function messengerTime(label,age,step){
    // A wrapper may carry the machine-readable timestamp when the abbr
    // itself only contains a relative label. Stay inside this time chip.
    const tags=[label,...(label.querySelectorAll?.('abbr,time')||[])]
    for(let parent=label.parentElement;parent&&tags.length<6;parent=parent.parentElement){
      if(parent.childElementCount!==1||clean(parent)!==clean(label)||parent.matches?.('a,[role=link],[role=row]'))break
      tags.push(parent)
    }
    const found=new Set()
    for(const el of tags){
      for(const attr of ['data-utime','data-timestamp','data-timestamp-ms','data-message-timestamp-ms']){
        const raw=el.getAttribute?.(attr)
        if(/^[1-9]\d{9}(?:\d{3})?$/.test(raw||'')&&(!attr.endsWith('-ms')||raw.length===13))
          found.add(Number(raw)*(raw.length===10?1000:1))
      }
      for(const attr of ['datetime','title','aria-label','data-tooltip-content']){
        const raw=el.getAttribute?.(attr)
        if(!/^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d(?:\.\d{1,3})?(?:Z|[+-]\d\d:\d\d)$/.test(raw||''))continue
        const date=raw.slice(0,10),day=new Date(date+'T00:00:00Z')
        if(Number.isFinite(day.valueOf())&&day.toISOString().slice(0,10)===date&&Number(raw.slice(11,13))<24)
          found.add(Date.parse(raw))
      }
    }
    return found.size===1?withinAge([...found][0],age,step):''
  }
  function direction(text){
    // Match the UI's self labels, not conversational "你可以…", "你在嗎"
    // or "You should…". Those are ordinary incoming messages.
    const own=/^(?:(?:你|您|You|Me|草稿|Draft)\s*[：:]|(?:你|您)(?:已經?|剛剛|曾經)?(?:傳送|發送|发送|分享了|回覆|回應|回復|收回|按了|向.+傳送|對.+(?:按了|回應|傳送)|轉傳了|送出|傳了|新增了|變更了|設定了|建立了|儲存了|邀請了|開始了)|You (?:sent|shared|replied|reacted|forwarded|unsent|added|changed|started|called|invited)\b)/i.test(text)
    const activity=/^(?:已讀|已送達|上線中|目前在線|正在輸入|使用中|未接來電|尚未有訊息|傳送第一則訊息|Seen|Delivered|Typing|Send a message|Start a conversation)[.…。 ]*$|^(?:Active (?:now|\d)|You can now (?:message|chat)|你們(?:現在|已經?)可以(?:互相)?(?:傳送|聊天)|你可以(?:開始聊天|傳送訊息給))|(?:上次上線|前上線|前活躍|前曾上線|前在線|已收回訊息|建立了群組|剛剛上線|目前上線|目前活躍|最近上線)/i.test(text)
    return {own,activity}
  }
  // innerText omits inline emoji images. Accept only a single displayed
  // emoji, and only when all the surrounding text agrees with innerText.
  function messengerText(el,plain){
    if(!fb||!el.querySelector('img[alt]'))return plain
    const segmenter=new Intl.Segmenter('zh-Hant',{granularity:'grapheme'})
    let base='',expanded=''
    function visit(node){
      if(node.nodeType===3){base+=node.nodeValue;expanded+=node.nodeValue;return}
      if(node.nodeType!==1||node.hidden||!node.getClientRects().length)return
      if(node.tagName==='IMG'){
        const value=node.alt?.trim()||''
        const rect=node.getBoundingClientRect()
        if(value.length<=32&&rect.width>0&&rect.width<=32&&rect.height>0&&rect.height<=32&&
           /[\p{Extended_Pictographic}\p{Emoji_Presentation}\u20e3]/u.test(value)&&
           Array.from(segmenter.segment(value)).length===1)expanded+=value
        return
      }
      for(const child of node.childNodes)visit(child)
    }
    visit(el)
    const normalize=s=>s.replace(/[\u200e\u200f]/g,'').replace(/\s+/g,' ').trim()
    return normalize(base)===normalize(plain)?normalize(expanded):plain
  }
  function scan(pictures,leaves){
    const rows=[],identities=[]
    for(const row of document.querySelectorAll(query)){
      if(!shown(row)||row.closest('[role=log],article,[role=article],form,header,[role=dialog]')||
         row.querySelector('textarea,input,[contenteditable=true]'))continue
      const a=row.closest('a[href]')
      if(a?(a!==row||a.origin!==location.origin||!link.test(a.pathname)):(!ig||row.querySelector('a[href]')))continue
      const b=row.getBoundingClientRect()
      if(b.height<44||b.height>114||b.width<140||b.width>850)continue
      const parts=[...row.querySelectorAll('[dir=auto]')].filter(e=>shown(e)&&!e.querySelector('[dir=auto]'))
      const first=parts[0],second=parts[1]
      if(!first)continue
      const top=first.getBoundingClientRect()
      if(top.top-b.top<0||top.top-b.top>b.height*.44||top.left-b.left<30)continue
      const title=clean(first)
      if(!title||title.length>100)continue
      const ids=ig&&!a?instagramIds(row):null
      const id=a?a.pathname.replace(/\/$/,''):ids?.id||title
      const alt=ids?.alt||''
      // A thread link can carry a name even if its preview is absent. Never
      // treat such a row as a new arrival or a read receipt.
      const bottom=second?.getBoundingClientRect()
      if(!second||bottom.top<top.top+9||bottom.top>b.bottom||second.closest('time')||
         !clean(second)&&!(fb&&second.querySelector('img[alt]'))){
        if(ig&&(a||ids)&&row.closest('[role=navigation]')&&row.querySelector('img')&&!first.closest('time')){
          const group=row.querySelectorAll('img').length>1||!!row.querySelector('[aria-label="群組聊天"],[aria-label="Group chat"]')
          identities.push({id,alt,title,group})
        }
        continue
      }
      // Instagram marks decorative avatar containers aria-hidden even though
      // the round picture is displayed to the left of the title.
      const images=[...row.querySelectorAll('img')].filter(e=>{
        const r=e.getBoundingClientRect()
        return e.isConnected&&r.width>=32&&r.width<=80&&r.right<=top.left+4&&Math.abs(r.width-r.height)<2
      })
      const pic=images.length===1?images[0]:null
      let image=''
      if(pictures&&pic&&pic.complete&&pic.naturalWidth>0&&pic.naturalWidth===pic.naturalHeight){
        const url=new URL(pic.currentSrc||pic.src,location.href)
        if(url.protocol==='https:'&&!url.port&&!url.username&&!url.password&&
           /\.(?:fbcdn\.net|cdninstagram\.com)$/i.test(url.hostname)){
          const cache=globalThis.__agentHubInboxPics??=new WeakMap()
          let item=cache.get(pic)
          if(!item||item.src!==url.href){
            const copy=new Image()
            item={src:url.href,data:''}
            cache.set(pic,item)
            copy.crossOrigin='anonymous'
            copy.referrerPolicy='no-referrer'
            copy.onload=()=>{
              if(!document.hidden||copy.naturalWidth<24||copy.naturalWidth>1024||
                 copy.naturalWidth!==copy.naturalHeight)return
              try{
                const tile=document.createElement('canvas')
                tile.width=tile.height=72
                tile.getContext('2d').drawImage(copy,0,0,72,72)
                item.data=tile.toDataURL('image/jpeg',.86)
              }catch{}
            }
            copy.src=url.href
          }
          image=item.data
        }
      }
      const markers=[...row.querySelectorAll('[aria-label],span')].filter(el=>
        !first.contains(el)&&!second.contains(el)&&!el.contains(first)&&!el.contains(second))
        .map(el=>(el.getAttribute('aria-label')||(!el.childElementCount?el.textContent:'')).trim())
        .map(s=>/^(?:(\d{1,6})\+?\s*)?(?:(?:則)?未讀(?:訊息|消息)?|unread(?: messages?)?|新訊息)$/i.exec(s)).filter(Boolean)
      const count=Math.max(0,...markers.map(m=>Number(m[1]||0)))
      const unread=markers.length>0||
        [...row.querySelectorAll('span,div')].some(el=>{
          const r=el.getBoundingClientRect()
          if(r.width<6||r.width>15||r.width!==r.height||r.x<b.right-60||el.childElementCount)return false
          const color=getComputedStyle(el).backgroundColor.match(/^rgb\((\d+), (\d+), (\d+)\)$/)
          return color&&+color[3]>170&&+color[3]-color[1]>55
        })||parseInt(getComputedStyle(second).fontWeight,10)>=600
      const plain=clean(second),text=messengerText(second,plain)
      if(!text)continue
      const {own,activity}=direction(text)
      // The user's own last message. Not a draft, and not a status such as "You sent a photo".
      const self=/^(?:你|您|You|Me)\s*[：:]\s*(?=\S)/i.exec(text)
      const types=[...row.querySelectorAll('[aria-label],[title]')].filter(el=>
        !second.contains(el)&&!el.contains(second)&&!first.contains(el))
        .map(el=>(el.getAttribute('aria-label')||el.getAttribute('title')||'').trim())
      const business=types.some(v=>/^(?:商家帳號|企業帳號|官方帳號|business account|official account|business chat)$/i.test(v))
      const group=images.length>1||types.some(v=>/^(?:群組|群組聊天|群組對話|group chat|group conversation)$/i.test(v))
      const dates=[...row.querySelectorAll('time[datetime]')].filter(t=>!first.contains(t)&&!second.contains(t)&&shown(t))
      const timeLabels=parts.slice(2).filter(e=>relative(clean(e)))
      const ageLabels=[...new Set(timeLabels.map(e=>relative(clean(e))))]
      const step=timeLabels.length===1?relative(clean(timeLabels[0]),true):0
      let timestamp=dates.length===1?dates[0].getAttribute('datetime').slice(0,48):
        dates.length===0&&ageLabels.length===1?ageLabels[0]:''
      if(ig&&ids&&step&&timestamp.startsWith('ago:'))timestamp=preciseTime(row,timeLabels[0],timestamp,step)||timestamp
      if(fb&&step&&timestamp.startsWith('ago:'))timestamp=messengerTime(timeLabels[0],timestamp,step)||timestamp
      // In the direct inbox the user's own messages carry a self prefix.
      // Untimed presence labels and possible group sender prefixes are ambiguous.
      const incoming=!!timestamp&&!own&&!activity&&!group&&!business&&
        !/^(?:你|您)(?:已|在.+(?:回應|按了|分享|傳送)|從.+分享|將.+設為|剛剛(?:傳|分享))|^[^:：\s]{1,32}[:：]\s/.test(text)
      if(leaves&&second.childNodes.length===1&&second.firstChild?.nodeType===3)leaves.set(id,second.firstChild)
      rows.push({id,alt,title,group,business,timestamp,incoming,resolution:timestamp.startsWith('ago:')?step:0,
        withoutEmoji:plain&&plain!==text?Array.from(plain).slice(0,180).join(''):undefined,
        sent:self&&timestamp?Array.from(text.slice(self[0].length)).slice(0,fb?512:180).join(''):undefined,
        preview:Array.from(text).slice(0,fb?512:180).join(''),unread:!!unread&&!own&&!activity,marked:!!unread,count:own||activity?0:count,image:image.length<=24000?image:''})
    }
    return {rows,identities}
  }
  const {rows,identities}=scan(true)
  // Snapshot polling alone misses A and B if C replaces them before the
  // next desktop tick. Record only incoming, unread transitions of an
  // already identified direct inbox row. No thread navigation or storage.
  let messengerEvents=[],messengerWatching=false,messengerDropped=0
  if(fb&&typeof MutationObserver!=='undefined'&&document.body){
    const slot=Symbol.for('AgentHub.messenger.inbox.v1')
    function install(){
      let last=new Map(),queue=[],dropped=0,serial=Date.now()*1000
      function usable(){
        return document.hidden&&window===window.top&&location.origin==='https://www.facebook.com'&&
          /^\/messages\/?$/.test(location.pathname)&&!location.search&&!location.hash&&
          !has('input[type=password],[autocomplete=current-password],[aria-modal=true],[role=dialog],[role=log],[contenteditable=true][role=textbox]')
      }
      function reset(){last.clear();queue=[]}
      function remember(row,text){
        const {own,activity}=direction(text)
        if(!text||own||activity||/^[^:：\s]{1,32}[:：]\s/.test(text))return
        if(queue.length>=128){queue.shift();dropped++}
        queue.push({id:row.id,title:row.title,preview:text,unread:true,incoming:true,count:row.count,
          timestamp:row.timestamp,resolution:row.resolution,eventAt:Date.now(),sequence:++serial})
      }
      function capture(list,records=[],leaves=null){
        const next=new Map()
        for(const r of list){
          if(r.group||r.business||list.some(x=>x!==r&&x.id===r.id))continue
          const prior=last.get(r.id)
          const delayedBadge=!r.unread&&r.incoming&&prior?.title===r.title?
            (prior.preview!==r.preview?Date.now():prior.delayedBadge):0
          next.set(r.id,{title:r.title,preview:r.preview,unread:r.unread,count:r.count,delayedBadge})
          if(!prior||prior.title!==r.title||!r.incoming||!r.unread)continue
          // A relative clock ticking, a rerender, or a reappearing row
          // cannot by itself prove a second delivery.
          const age=r.timestamp.startsWith('ago:')?Number(r.timestamp.slice(4))*1000:Date.now()-Date.parse(r.timestamp)
          if(!Number.isFinite(age)||age< -10000||age>120000)continue
          const node=leaves?.get(r.id)
          const earlier=node?records.filter(m=>m.type==='characterData'&&m.target===node&&m.oldValue!=null)
            .map(m=>Array.from(m.oldValue.replace(/[\u200e\u200f]/g,'').trim()).slice(0,512).join('')):[]
          let previous=prior.preview
          if(earlier.length>1&&earlier[0]===previous){
            for(const value of earlier.slice(1)){
              if(value!==previous)remember({...r,count:0,timestamp:'ago:0',resolution:60},value)
              previous=value
            }
          }
          if(previous!==r.preview||r.count>prior.count&&prior.count>0&&prior.unread||
             prior.delayedBadge&&Date.now()-prior.delayedBadge<=3000)remember(r,r.preview)
        }
        last=next
      }
      capture(rows)
      const observer=new MutationObserver(records=>{
        try{
          if(!usable()){reset();return}
          if(!records.some(m=>m.target?.parentElement?.closest(query)||m.target?.closest?.(query)||
            [...m.addedNodes,...m.removedNodes].some(n=>n.matches?.(query)||n.querySelector?.(query))))return
          const leaves=new Map()
          capture(scan(false,leaves).rows,records,leaves)
        }catch{reset();dropped++}
      })
      observer.observe(document.body,{subtree:true,childList:true,characterData:true,characterDataOldValue:true,
        attributes:true,attributeFilter:['aria-label','href','class','style','alt']})
      return {body:document.body,close(){observer.disconnect();reset()},drain(current){
        if(!usable()){reset();return {events:[],dropped:0}}
        capture(current)
        const result={events:queue,dropped}
        dropped=0;queue=[]
        return result
      }}
    }
    try{
      if(globalThis[slot]?.body!==document.body){
        globalThis[slot]?.close()
        globalThis[slot]=install()
      }
      const result=globalThis[slot].drain(rows)
      messengerEvents=result.events
      messengerDropped=result.dropped
      messengerWatching=true
    }catch{messengerDropped=1}
  }
  // Compare the Windows notification icon to Instagram's own icon, never
  // to a user's story, post or profile outside the inbox list.
  let brand=''
  if(ig&&rows.length){
    const link=document.head.querySelector('link[rel~="apple-touch-icon"]')||
      document.head.querySelector('link[rel~="icon"]')
    if(link?.href){
      const url=new URL(link.href)
      if(url.protocol==='https:'&&!url.port&&!url.username&&!url.password&&
         /^(?:static\.cdninstagram\.com|static\.xx\.fbcdn\.net|www\.instagram\.com)$/i.test(url.hostname)){
        let icon=globalThis.__hubSitePicture
        if(!icon||icon.link!==url.href){
          const copy=new Image()
          icon={link:url.href,data:''}
          globalThis.__hubSitePicture=icon
          copy.crossOrigin='anonymous'
          copy.referrerPolicy='no-referrer'
          copy.onload=()=>{
            if(!document.hidden||copy.naturalWidth<16||copy.naturalWidth>512||
               copy.naturalWidth!==copy.naturalHeight)return
            try{
              const tile=document.createElement('canvas')
              tile.width=tile.height=72
              tile.getContext('2d').drawImage(copy,0,0,72,72)
              icon.data=tile.toDataURL('image/jpeg',.9)
            }catch{}
          }
          copy.src=url.href
        }
        brand=icon.data
      }
    }
  }
  return {state:rows.length||identities.length?'ready':'empty',rows,brand,identities,viewer,messengerEvents,messengerWatching,messengerDropped}
})()
