// First run, sign-ins and the two switches that need the owner's own decision.
import {ref} from 'vue'

export const notices={
  direct:{title:'直接和 Dot、Duet、Muse 對話',
    does:'Agent Hub 會在背景開啟 ChatGPT、Claude 和 Muse 的官方網頁，用你登入的帳號送出訊息，再把回答讀回來。連接後每五分鐘也會讀取這台電腦上官方 App 裡的同一段對話，包含 Muse App 存下的紀錄，把你在那邊聊的補進來。',
    risk:'這不是官方提供的連接方式。OpenAI 和 Anthropic 的條款都限制用程式操作網頁，你的帳號可能因此被限制或停用。',
    keeps:'登入狀態只留在這台電腦。關閉後，已經收到的對話會保留。'},
  social:{title:'把 LINE、Instagram、Messenger、Threads 的來訊收進來',
    does:'Agent Hub 會讀取 Windows 通知，並在背景開啟 Instagram、Messenger 和 Threads 的官方網頁查看收件匣。LINE 逐則同步是另外選用的，會以非官方的方式登入，占用一台裝置。',
    risk:'這些都不是官方提供的連接方式。LINE 的條款禁止用程式操作，其他平台也可能限制，你的帳號可能因此被限制或停用。',
    keeps:'只讀取，不會替你回覆。來訊加密存在這台電腦，關閉時會連同登入狀態一起刪除。'}
}
export const coders={
  claude:{name:'Claude Code',plan:'用你的 Claude 訂閱',site:'https://code.claude.com/docs/en/setup'},
  codex:{name:'Codex',plan:'用你的 ChatGPT 方案',site:'https://developers.openai.com/codex/cli'},
  neon:{name:'Neon',plan:'用你的 Google 帳號，透過 Antigravity CLI',site:'https://antigravity.google/docs/getting-started?tab=cli'}
}
const words={ok:'已登入',login:'還沒登入',api:'目前用 API key，會另外計費',missing:'還沒安裝'}
export function coderState(id,programs){
  const state=programs?.[id]
  if(!state)return {text:'檢查中…',tone:'idle'}
  return {text:id==='neon'&&state==='ok'?'已安裝':words[state]||'狀態不明',tone:state==='ok'?'ok':state==='missing'?'idle':'warn',
    action:state==='missing'?'install':state==='ok'?'':'login'}
}
// Which agents can answer right away in the first room.
export const readyCoders=programs=>['claude','codex','neon'].filter(a=>programs?.[a]==='ok')

export function useSetup(api){
  const view=ref(null),busy=ref(false),error=ref('')
  let turn=0
  async function load(again=false){
    const call=++turn
    try{
      const data=await api('setup',{op:'view',...(again?{again:true}:{})})
      if(call===turn)view.value=data
    }catch(e){if(call===turn)error.value=e.message}
  }
  async function act(data,again=false){
    if(busy.value)return false
    busy.value=true;error.value=''
    try{await api('setup',data);await load(again);return true}
    catch(e){error.value=e.message;return false}
    finally{busy.value=false}
  }
  return {view,busy,error,load,act}
}
