import {sourceHealth,issueLabel} from './inboxHealth.js'
import {instagramCount} from './socialDisplay.js'

const number=n=>Number.isSafeInteger(n)&&n>0?n:0
const time=(n,now)=>number(n)<=now+5000?number(n):0
export function sourceReport(packet,id,now,online=true){
  const {code,attempt,success,received}=sourceHealth(packet,id,now,online)
  if(code==='off')return {code}
  const log=packet.checks?.diagnostics?.[id]||{}
  const usage=packet.usage?.[id]||{}
  const saved=packet.items.filter(x=>x.source===id)
  const countOnly=saved.filter(i=>instagramCount(i)).length
  const individual=saved.filter(i=>i.individual||i.igBody||i.lineSync==='synced').length
  const partial=saved.filter(i=>i.lineSync==='partial'||i.lineSync==='preview').length
  const known=saved.map(i=>time(i.sourceAt||(!i.imported&&i.at),now)).filter(Boolean)
  const retryAt=packet.checks?.retries?.[id]
  const report={code,attempt,success,received,
    retryAt:online&&number(retryAt)>now&&retryAt<=now+65000?retryAt:0,
    interruptions:number(log.interruptions),consecutive:number(log.consecutive),
    reason:issueLabel(log.reason)==='—'?'':log.reason,lastProblem:time(log.lastProblem,now),recovered:time(log.recovered,now),
    retained:saved.length,limit:number(usage.limit),removed:number(usage.removed),
    oldest:known.length?Math.min(...known):0,newest:known.length?Math.max(...known):0,
    individual,countOnly,partial,preview:Math.max(0,saved.length-individual-countOnly)}
  if(id==='instagram'||id==='messenger'){
    const local=saved.flatMap(i=>i.exchanges||[])
    report.localMessages=local.length
    report.waiting=local.filter(m=>m.mine&&['unknown','submitted'].includes(m.delivery)).length
    report.receipts=local.filter(m=>m.mine&&['accepted','delivered','read'].includes(m.delivery)).length
    report.incoming=local.filter(m=>!m.mine).length
  }
  if(id==='messenger'){
    report.discarded=number(packet.messengerSync?.discarded)
    report.watching=!!packet.messengerSync?.watching
  }
  if(id==='instagram'){
    report.backfilled=number(packet.instagramSync?.backfilled)
    report.atCapacity=!!packet.instagramSync?.atCapacity
    report.watching=number(packet.instagramSync?.watching)
  }
  if(id==='line')report.pending=number(packet.lineSync?.pending)
  return report
}

// Explicit allowlist. No raw error strings, thread identifiers, labels, bodies,
// photos, export contents, or profile locations enter the support summary.
export function diagnosticSummary(packet,now,online=true){
  return JSON.stringify({format:'agent-hub-sync-v1',online:!!online,storageError:!!packet.historyError,
    sources:Object.fromEntries(['line','instagram','messenger','threads'].map(id=>[id,sourceReport(packet,id,now,online)]))},null,2)
}
