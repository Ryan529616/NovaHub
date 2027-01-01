// Called only from the hidden Instagram inbox. Read already delivered inbox
// edges for approved, rendered one-to-one rows. No navigation, network,
// mutation of the site's state, conversation loading or receipt API.
(scope=>{
  if(location.href!=='https://www.instagram.com/direct/inbox/'||!document.hidden||window.top!==window||
     document.querySelector('[role=log],[contenteditable=true][role=textbox],input[type=password],[aria-modal=true]'))return []
  const now=Date.now(),results=[],seen=new Set()
  const id=v=>typeof v==='string'&&/^[1-9][0-9]{3,39}$/.test(v)
  const allowed=new Map(scope.rows.map(x=>[x.key,x]))
  function read(row){
    if(!row.isConnected||!row.getClientRects().length||row.closest('[aria-hidden=true],[hidden],[inert]'))return
    const slot=Object.keys(row).find(s=>s.startsWith('__reactFiber$'))
    let f=row[slot]
    if(!slot||f?.stateNode!==row)return
    let selection,ref
    for(let n=0;f&&n<24;n++,f=f.return){
      if(f.stateNode?.getAttribute?.('role')==='navigation')return
      const p=f.memoizedProps
      if(p?.threadKeyForSelection!=null){
        if(selection)return
        selection=allowed.get(p.threadKeyForSelection)
        if(!selection||selection.fbid!==p.threadFbidForSelection)return
      }
      if(selection&&p?.viewerThreadRef?.thread_key){
        ref=p.viewerThreadRef
        if(ref.thread_key!==selection.key||ref.thread_fbid!==selection.fbid)return
        break
      }
    }
    if(!ref||!ref.__id)return
    let source,thread
    for(let n=0;f&&n<80&&!thread;n++,f=f.return){
      for(let d=f.dependencies?.firstContext;d;d=d.next){
        const env=d.memoizedValue?.environment
        if(typeof env?.getStore!=='function')continue
        const records=env.getStore()?.getSource?.(),value=records?.get(ref.__id)
        if(value&&value.thread_key===selection.key&&value.thread_fbid===selection.fbid){
          source=records;thread=value;break
        }
      }
    }
    if(!thread||thread.is_group!==false||thread.users?.__refs?.length!==1||thread.viewer_id!==scope.viewer)return
    const get=r=>r?.__ref?source.get(r.__ref):null
    const self=get(thread.viewer),peer=source.get(thread.users.__refs[0])
    if(!self||!peer||self.id!==scope.viewer||peer.id===self.id||!id(peer.id)||
        !id(peer.interop_messaging_user_fbid)||!id(self.interop_messaging_user_fbid)||
        self.interop_messaging_user_fbid===peer.interop_messaging_user_fbid||
        peer.is_business||peer.is_professional_account||peer.is_verified||peer.ai_agent_type||
        get(peer.aigm_account_label_info)?.is_enabled)return
    // IG can attach a longer, preloaded page after the small inbox slice.
    // Read only links already present on this same verified thread record.
    const slices=[thread.__IGDInbox__slide_messages_connection]
    for(const key of Object.keys(thread)){
      if(/^slide_messages\(first:[1-9]\d{0,2}\)$/.test(key))slices.push(thread[key])
    }
    const links=new Set()
    let head
    for(const slice of slices){
      const refs=get(slice)?.edges?.__refs
      if(!Array.isArray(refs)||!refs.length)continue
      const first=get(source.get(refs[0])?.node)
      if(first?.timestamp_ms===thread.last_activity_timestamp_ms)head=first
      for(const edge of refs.slice(0,64))links.add(edge)
    }
    if(!head||!id(head.timestamp_ms))return
    const at=Number(head.timestamp_ms)
    if(!Number.isSafeInteger(at)||at>now+5000||at<selection.since)return
    // What the viewer wrote stays apart. It is never a delivery.
    const entries=[],sent=[],ids=new Set()
    for(const edge of links){
      const m=get(source.get(edge)?.node)
      const mine=m?.sender_fbid===self.interop_messaging_user_fbid
      if(!m||m.__typename!=='SlideMessage'||!mine&&m.sender_fbid!==peer.interop_messaging_user_fbid||
          m.content_type!=='TEXT'||m.expiration_timestamp_ms||m.view_expiration_timestamp_ms||
          m.is_unsent||m.is_deleted||m.is_ephemeral||!id(m.timestamp_ms)||
          typeof m.id!=='string'||!/^[\x21-\x7e]{4,256}$/.test(m.id))continue
      const time=Number(m.timestamp_ms)
      if(!Number.isSafeInteger(time)||time<selection.since||time<now-86400000||time>at)continue
      const c=get(m.content)
      if(c?.__typename!=='SlideMessageText'||typeof m.text_body!=='string'||
          c.text_body!==m.text_body||!m.text_body.trim()||m.text_body.length>4096)continue
      if(ids.has(m.id))continue
      ids.add(m.id)
      if(mine)sent.push({uid:m.id,at:time,text:m.text_body})
      else entries.push({uid:m.id,at:time,text:m.text_body,latest:m.id===head.id})
    }
    for(const list of [entries,sent]){
      list.sort((a,b)=>b.at-a.at)
      if(list.length>64)list.length=64
    }
    if(seen.has(selection.key))return
    seen.add(selection.key)
    results.push({key:selection.key,fbid:selection.fbid,at,muted:thread.is_muted===true,entries,sent})
  }
  for(const row of document.querySelectorAll('[role=navigation] [role=button][tabindex]')){
    try{read(row)}catch{/* A stale row must not disable notifications. */}
  }
  return results
})
