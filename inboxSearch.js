import {inboxId,inboxText,instagramCount} from './socialDisplay.js'

const fold=s=>String(s||'').normalize('NFKC').toLowerCase()
const tokens=q=>[...new Set(fold(q).trim().split(/\s+/u).filter(Boolean))]
const graphemes=new Intl.Segmenter(undefined,{granularity:'grapheme'})

// Work in folded text for matching but highlight ranges of the original string.
// A surrogate pair or a combined emoji is never split between two DOM nodes.
export function highlightParts(text,query,snippet=false){
  const terms=tokens(query)
  if(!terms.length||!terms.some(t=>fold(text).includes(t)))return [{text,match:false}]
  let normalized=''
  const offsets=[]
  for(const {segment,index} of graphemes.segment(text)){
    const unit=fold(segment)
    normalized+=unit
    for(let i=0;i<unit.length;i++)offsets.push([index,index+segment.length])
  }
  const ranges=[]
  for(const t of terms){
    let at=normalized.indexOf(t)
    while(at>=0){
      ranges.push([offsets[at][0],offsets[at+t.length-1][1]])
      at=normalized.indexOf(t,at+t.length)
    }
  }
  if(!ranges.length)return [{text,match:false}]
  ranges.sort((a,b)=>a[0]-b[0]||b[1]-a[1])
  const start=snippet&&ranges[0][0]>12?graphemes.segment(text).containing(ranges[0][0]-10).index:0
  const parts=[]
  if(start)parts.push({text:'…',match:false})
  let pos=start
  for(const [low,high] of ranges){
    if(high<=pos)continue
    if(low>pos)parts.push({text:text.slice(pos,low),match:false})
    parts.push({text:text.slice(Math.max(pos,low),high),match:true})
    pos=high
    if(snippet&&pos-start>90)break
  }
  if(pos<text.length)parts.push({text:text.slice(pos),match:false})
  return parts
}

export function searchMessages(ordered,{query,source='',tab='all',days=0,direction='',now=new Date(),captions=new Map()}){
  const terms=tokens(query)
  if(!terms.length)return []
  const floor=new Date(now.getFullYear(),now.getMonth(),now.getDate()-days+1).getTime()
  const ceiling=new Date(now.getFullYear(),now.getMonth(),now.getDate()+1).getTime()
  const inRange=day=>!days||day>=floor&&day<ceiling
  const hits=[]
  for(const row of ordered){
    const item=row.item
    if(source&&item.source!==source||!!item.ignored!==(tab==='ignored')||
       tab==='unread'&&!item.unread||tab==='later'&&!(item.remindAt>0))continue
    if(direction==='sent'&&(!item.mine||['unknown','submitted','unsent','checked'].includes(item.delivery))||
       direction==='received'&&item.mine)continue
    const name=fold(item.title)
    const matches=text=>{
      const body=fold(text)
      return terms.every(t=>name.includes(t)||body.includes(t))
    }
    // A transient LINE list caption may be outgoing. It is never saved or used as an incoming hit.
    const caption=tab==='unread'||direction?null:captions.get(item.key)
    const base=inboxId(item)
    const body=instagramCount(item)?'':inboxText(item)
    const quoteHit=!!item.localEvent&&!!item.quote&&!matches(body)&&matches(body+' '+item.quote)
    if(inRange(row.day)&&(quoteHit||matches(body))){
      hits.push({id:base,item,quoteHit,hit:item.key,at:row.time||row.day,dayOnly:!row.time,unread:Number(!!item.unread)})
    }else if(caption&&inRange(caption.at)&&matches(caption.text)){
      hits.push({id:base,item:{...item,listCaption:caption},hit:item.key,at:caption.at,dayOnly:caption.dayOnly,caption:true,unread:0})
    }
  }
  return hits.sort((a,b)=>b.at-a.at)
}

export function readingOrder(visible){
  const headings=new Map()
  for(const r of visible)if(r.heading)headings.set(r.day,r.heading)
  let day
  return [...visible].reverse().map(r=>{
    const heading=r.day!==day?headings.get(r.day):null
    day=r.day
    return {...r,heading}
  })
}

export function unpackPhoto(item,photos){
  if(!Array.isArray(photos)||typeof item.avatar!=='string'||!/^@\d+$/.test(item.avatar))return item
  const url=photos[Number(item.avatar.slice(1))]
  return {...item,avatar:typeof url==='string'&&/^data:image\/(jpeg|png);base64,/.test(url)?url:null}
}
