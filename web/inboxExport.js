import {receiptText} from './socialAssist.js'

export const exportLimit=50

// Keep the schema intentionally small. Route and account identifiers stay in Hub.
export function selectedPreviews(items,source,keys,withNames=false){
  if(!['instagram','threads','messenger','line'].includes(source)||!Array.isArray(keys)||
     !keys.length||keys.length>exportLimit||new Set(keys).size!==keys.length)return null
  const wanted=new Set(keys),previews=[]
  for(const item of items){
    if(!wanted.has(item.key)||item.source!==source||item.ignored||item.igPending)continue
    const text=receiptText(item)
    if(!text||!Number.isSafeInteger(item.at)||item.at<=0||item.at>8640000000000000)return null
    const entry={time:new Date(item.at).toISOString(),text}
    if(withNames)entry.sender=item.title
    previews.push(entry)
    wanted.delete(item.key)
  }
  return wanted.size?null:{format:'agent-hub-previews-v1',source,previews}
}
