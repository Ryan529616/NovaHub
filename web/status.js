// Agent 現在收不收得到訊息。短字放在側欄與聊天室標題，只有需要房主處理時才附原因。
const NATIVE={
  standby:['待命','ok'],ready:['已連線','ok'],waiting:['回覆中','ok'],busy:['忙碌中','ok'],checking:['確認中','idle'],starting:['連線中','idle'],
  draft:['有未送出的草稿','warn','原生對話裡有未送出的草稿，請先處理。'],
  blocked:['需要處理','warn','原生對話有等待操作的提示，請先處理。'],
  wrong:['對話不符','warn','開啟的不是已配對的私人對話，已停止傳送。'],
  missing_anchor:['需核對對話','warn','目前的對話裡找不到上次的訊息，沒有送出。請重新選擇對話。'],
  occupied:['登入視窗未關','warn','登入視窗還開著，關閉後再重新連線。'],
  verification:['需要驗證','warn','請先完成官方驗證，再重新連線。'],
  unpaired:['尚未配對','warn','請先選擇要使用的私人對話。'],
  login:['需要重新登入','warn','登入已失效，重新登入後再連線。'],
  unsupported:['無法辨識頁面','warn','無法辨識原生頁面，會自動重試。'],
  fault:['連線中斷','warn','暫時連不上，會自動重試。']
}
const DOT={
  standby:['待命','ok'],ready:['已連線','ok'],busy:['回覆中','ok'],
  draft:['有未送出的草稿','warn','Dot 的對話裡有未送出的草稿，請先處理。'],
  blocked:['需要處理','warn','Dot 的對話有附件、引用或對話框，請先處理。'],
  wrong:['對話不符','warn','開啟的不是已配對的 Dot，已停止傳送。']
}
const WORKER={
  login:NATIVE.login,verification:NATIVE.verification,occupied:NATIVE.occupied,starting:NATIVE.starting,
  unsupported:NATIVE.unsupported,fault:['連線中斷','warn','背景服務異常，稍後會自動重試。']
}
const say=([text,tone,detail=''])=>({text,tone,detail})
export function agentStatus(id,{ready,agent={}}){
  if(!['dot','duet','muse'].includes(id))return null
  if(!ready)return say(['Hub 未連線','off'])
  const {native,direct}=agent
  if(id==='dot'&&direct?.enabled)return say(direct.state==='offline'?WORKER[direct.worker]||
    ['連線中斷','warn','背景服務沒有回應，請重新連線。']:DOT[direct.state]||['連線中斷','warn','背景服務沒有回應，請重新連線。'])
  if(native?.enabled)return say(NATIVE[native.state]||['連線中斷','warn','背景服務沒有回應，請重新連線。'])
  return say(['還沒連接','idle'])
}
