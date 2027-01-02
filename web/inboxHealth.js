// Only the native list reader acknowledges a successful check. Navigation,
// incoming notifications and reopening the UI must never refresh this time.
export const staleAfter=45000
const stamp=(value,now)=>Number.isSafeInteger(value)&&value>0&&value<=now+5000?value:0
const copy={
  off:['尚未啟用','Off'],
  starting:['正在連接','Connecting'],
  checking:['等待列表確認','Awaiting a list check'],
  ready:['已讀取列表','List checked'],
  stale:['列表可能已過期','List may be out of date'],
  offline:['已離線','Offline'],
  login:['需要登入','Sign in required'],
  signingIn:['登入視窗開啟中','Signing in'],
  review:['正在查看官方對話','Reviewing the official chat'],
  account:['請核對登入帳號','Check the signed-in account'],
  prompt:['需要在平台確認','Action required'],
  closed:['請啟動 LINE','Open LINE'],
  empty:['暫時找不到列表','Inbox not detected'],
  search:['LINE 搜尋中','LINE search active'],
  route:['收件匣頁面已離開','Outside the inbox'],
  timeout:['列表讀取逾時','Inbox check timed out'],
  error:['讀取失敗','Check failed'],
  paused:['已暫停','Paused']
}
export const issueLabel=(reason,en=false)=>Object.hasOwn(copy,reason)?copy[reason][en?1:0]:'—'
export function sourceHealth(packet,id,now,online=true,en=false){
  const off=!!packet.off?.includes(id)
  const raw=packet.sources?.[id]
  const success=off?0:stamp(packet.checks?.successes?.[id],now)
  const attempt=off?0:stamp(packet.checks?.attempts?.[id],now)
  const received=off?0:stamp(packet.lastReceived?.[id],now)
  let code=off?'off':!online?'offline':Object.hasOwn(copy,raw)?raw:'checking'
  if(code==='ready'&&!success)code='checking'
  if(code==='ready'&&now-success>staleAfter)code='stale'
  const tone=code==='off'?'off':code==='ready'?'ok':['checking','starting','signingIn','review'].includes(code)?'wait':'warn'
  const retry=['stale','error','timeout','empty','route','search','closed','prompt','offline'].includes(code)&&online
  const when=packet.checks?.retries?.[id]
  const seconds=Number.isSafeInteger(when)&&when>now&&when<=now+65000?Math.ceil((when-now)/1000):0
  const help=seconds&&(['error','timeout','empty','offline'].includes(code)||id==='line'&&['route','closed','search'].includes(code))&&online?
    [`保留上次預覽，約 ${seconds} 秒後自動重試`,`Saved previews kept. Retrying in about ${seconds}s.`]:{
    off:['開啟後再依指示連接','Enable to start setup'],
    offline:['網路恢復前，預覽可能不完整','Reconnect to refresh previews'],
    login:['在官方視窗完成登入','Finish sign-in in the official window'],
    signingIn:['完成登入或關閉視窗後再試','Finish sign-in or close the sign-in window'],
    review:['關閉官方對話後會繼續同步','Sync resumes when you close the official chat'],
    paused:['官方對話有未送出的內容，處理或關閉後會繼續同步','The official chat holds unsent content. Finish or close it to resume.'],
    closed:['開啟桌面程式並顯示聊天列表','Open the desktop app and show the chat list'],
    search:['退出 LINE 搜尋，回到聊天列表','Leave search and return to the LINE chat list'],
    account:['請確認登入的是原本的帳號','Check that you signed in to the same account'],
    prompt:['在登入視窗完成平台要求的操作','Complete the prompt in the sign-in window'],
    ready:!received?['尚無新來訊，請等候通知','Waiting for the first notification']:null
  }[code]
  return {code,tone,attempt,success,received,retry,label:copy[code][en?1:0],
    help:help?.[en?1:0]||(tone==='warn'?(en?'Showing saved previews. Check again.':'保留上次預覽，可重新檢查。'):'')}
}
export function acceptPulse(packet,data){
  if(!packet?.agreed||data?.type!=='hub-inbox-checks-v1'||!Number.isSafeInteger(packet.revision)||
     packet.revision!==data.revision||!data.checks?.successes||!data.checks?.attempts)return false
  packet.checks=data.checks
  if(data.lastReceived)packet.lastReceived=data.lastReceived
  return true
}
