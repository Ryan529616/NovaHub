import {reactive} from 'vue'
import {staleAfter} from './inboxHealth.js'
import {conversationId} from './socialDisplay.js'

export const maxReply=2000
// Why the official chat cannot be opened for this draft now: '', 'open' (it already is), 'chat' or 'app'.
export function reviewBar(item,packet,now,online){
  if(reviewable(item,packet,now,online))return ''
  if(packet?.signing==='review')return 'open'
  return online&&packet?.agreed&&!packet.signing&&packet.sources?.[item?.source]==='ready'?'chat':'app'
}
export function reviewable(item,packet,now,online){
  const id=item?.source,at=packet?.checks?.successes?.[id]
  const verified=id==='instagram'?item.igConfirmed&&packet?.instagramSync?.enabled:id==='messenger'&&item.fbConfirmed
  return !!(online&&packet?.agreed&&!packet.signing&&!packet.historyError&&!packet.off?.includes(id)&&
    verified&&item.replySlot&&item.direct&&!item.ignored&&!item.igGroup&&
    packet.sources?.[id]==='ready'&&
    Number.isSafeInteger(at)&&now>=at&&now-at<staleAfter)
}

// One in-flight request per receipt. Capture the typed snapshot, never the
// currently displayed conversation. Only the native host persists the text.
export function createReplyDrafts(post,demo=false){
  const states=reactive(new Map())
  // Typed text whose receipt lost its slot before it was saved. Memory only, until the same chat has a slot again.
  const waiting=new Map()
  const slotOf=item=>demo?item?.key:item?.replySlot
  function has(item){
    const state=states.get(slotOf(item))
    return state?.loaded?state.marked:!!item?.hasReply
  }
  function clearTimers(d){
    clearTimeout(d.timer);clearTimeout(d.timeout)
    d.timer=d.timeout=null
  }
  function request(d,op,decision=''){
    if(demo||!d||d.pending||states.get(d.slot)!==d)return
    clearTimers(d)
    const id=crypto.randomUUID().replaceAll('-','')
    const body=op==='load'?'':op==='resolve'?decision:d.text
    d.pending={id,op,body,version:d.version}
    d.error=''
    d.timeout=setTimeout(()=>{
      // The host may still have done it. Its answer counts whenever it comes.
      if(d.pending?.id===id){d.late=d.pending;d.pending=null;d.error='timeout'}
    },7000)
    try{post(['hub-reply',op,id,d.slot,d.version,body].join(':'))}
    catch{clearTimers(d);d.pending=null;d.error='timeout'}
  }
  function select(item){
    const slot=slotOf(item)
    if(!slot)return
    if(!states.has(slot)){
      states.set(slot,{slot,source:item.source,key:item.key,chat:conversationId(item),text:'',saved:'',version:0,
        loaded:demo,marked:false,pending:null,late:null,other:null,carry:'',error:'',timer:null,timeout:null})
      if(!demo)request(states.get(slot),'load')
    }
    return states.get(slot)
  }
  function flush(d){
    if(!d||!d.loaded||d.pending||demo||d.error)return
    clearTimers(d)
    if(d.text!==d.saved)request(d,'save')
  }
  function edit(d,text){
    if(!d?.loaded||['review','resolve'].includes(d.pending?.op)||states.get(d.slot)!==d||text.length>maxReply)return
    d.text=text
    d.marked=!!(text||d.saved||d.pending?.body)
    if(demo){d.saved=text;d.marked=!!text;return}
    if(d.error!=='changed')d.error=''
    clearTimeout(d.timer)
    if(!d.pending&&d.text!==d.saved)d.timer=setTimeout(()=>flush(d),320)
  }
  function retry(d){
    if(!d||d.pending)return
    if(!d.loaded)request(d,'load')
    else if(d.error!=='changed'){d.error='';flush(d)}
    else if(d.other){ // the owner keeps the text on screen
      d.saved=d.other.text;d.version=d.other.version;d.other=null;d.error='';flush(d)
    }else request(d,'load')
  }
  // The other way out: take the draft that Hub has stored.
  function adopt(d){
    if(!d?.other||d.pending)return
    d.text=d.saved=d.other.text;d.version=d.other.version;d.other=null;d.error=''
    d.marked=!!d.text
  }
  function review(d){
    if(d?.loaded&&!d.pending&&!d.error&&d.text===d.saved)request(d,'review')
  }
  function receive(data){
    if(demo||data?.type!=='hub-reply-v1')return
    const d=states.get(data.slot)
    const late=d?.late?.id===data.request
    if(!late&&d?.pending?.id!==data.request)return
    const {op,body,version}=late?d.late:d.pending
    if(late)d.late=null
    else{clearTimers(d);d.pending=null}
    if(late&&d.error==='timeout')d.error=''
    if(op==='resolve'||op==='review'){
      if(data.result!==(op==='review'?'review':'ok')&&!d.pending)d.error='review'
      return
    }
    if(data.result!=='ok'||!Number.isSafeInteger(data.version)||data.version<0){
      if(d.pending)return
      const changed=(data.result||'changed')==='changed'
      if(op==='save'&&changed){
        // Either a late answer has told us the version since, or the stored draft is read again before anything else.
        if(version<d.version)flush(d)
        else{d.tried=body;request(d,'load')}
        return
      }
      d.error=changed?'changed':data.result
      return
    }
    if(late&&data.version<d.version)return
    if(op==='load'){
      if(typeof data.text!=='string'||data.text.length>maxReply){d.error='changed';return}
      if(!d.loaded){
        d.text=d.saved=data.text
        d.loaded=true
        const extra=d.carry
        d.carry=''
        if(extra&&!d.text.includes(extra)){
          if(fits(d.text,extra))d.text=joined(d.text,extra)
          else{ // no room for both: the owner chooses
            d.other={text:d.saved,version:data.version};d.text=extra;d.error='changed'
          }
        }
      }else if(['',d.saved,d.tried,d.text].includes(data.text))d.saved=data.text
      else{d.other={text:data.text,version:data.version};d.error='changed';return}
    }else d.saved=body
    d.marked=!!(d.text||d.saved)
    d.version=Math.max(d.version,data.version)
    flush(d)
  }
  const joined=(a,b)=>a?a+'\n'+b:b
  const fits=(a,b)=>joined(a,b).length<=maxReply
  const unsaved=d=>d.loaded&&d.text!==d.saved&&d.text.trim()?d.text:!d.loaded?d.carry:''
  function carryOn(items){
    for(const [id,{source,key,chat,text}] of waiting){
      const same=items.filter(i=>i.source===source&&slotOf(i)&&!i.ignored)
      const next=same.find(i=>i.key===key)||chat&&same.filter(i=>conversationId(i)===chat).sort((a,b)=>b.at-a.at)[0]
      if(!next)continue
      const d=select(next)
      // Not while that draft is on its way to the official page or waits for a decision of its own.
      if(['review','resolve'].includes(d.pending?.op)||d.other)continue
      if(!d.loaded)d.carry=text
      else if(!d.text.includes(text)){
        if(fits(d.text,text))edit(d,joined(d.text,text))
        else if(d.pending||d.text!==d.saved)continue
        else{d.other={text:d.saved,version:d.version};d.text=text;d.error='changed'}
      }
      waiting.delete(id)
    }
  }
  function reconcile(packet){
    if(demo)return
    const current=new Map(packet.items.map(i=>[slotOf(i),i]))
    const gone=source=>!packet.agreed||packet.off.includes(source)||packet.sources?.[source]==='account'
    for(const [slot,d] of states){
      const row=current.get(slot)
      const off=gone(d.source)
      if(!off&&row&&row.source===d.source&&row.key===d.key&&!row.ignored)continue
      clearTimers(d);states.delete(slot)
      // A sent or renewed receipt gets a new slot. What was typed meanwhile goes along, never to another chat.
      const text=!off&&unsaved(d)
      if(text&&!packet.items.some(i=>i.source===d.source&&i.key===d.key&&i.ignored))
        waiting.set(d.source+'/'+(d.chat||d.key),{source:d.source,key:d.key,chat:d.chat,text,at:Date.now()})
    }
    for(const [id,{source}] of waiting)if(gone(source))waiting.delete(id)
    carryOn(packet.items)
  }
  // Text that is only in memory holds a restart back, for an hour if its chat does not come back.
  function idle(now=Date.now()){
    return ![...states.values()].some(d=>d.pending||d.carry||d.text!==d.saved)&&![...waiting.values()].some(w=>now-w.at<3600000)
  }
  function dispose(){
    for(const d of states.values()){flush(d);clearTimers(d)}
    states.clear();waiting.clear()
  }
  function resolve(d,choice,id){
    if(d?.loaded&&!d.pending&&!d.error&&d.text===d.saved&&['sent','unsent'].includes(choice)&&
       typeof id==='string'&&/^[a-zA-Z0-9+/=]{1,256}$/.test(id))request(d,'resolve',choice+':'+id)
  }
  function place(item,text){
    const d=states.get(slotOf(item))
    if(!d?.loaded||!text?.trim()||text.length>maxReply||d.pending||d.error||d.text||d.saved||
       d.source!==item.source||d.key!==item.key||item.hasReply)return false
    edit(d,text);flush(d)
    return true
  }
  return {select,has,edit,flush,review,retry,adopt,receive,reconcile,idle,dispose,resolve,place}
}
