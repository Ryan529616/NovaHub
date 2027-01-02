<script setup>
import {computed,ref,watch} from 'vue'
import {ArrowRight,CalendarDays,ChevronLeft,Copy,Download} from 'lucide-vue-next'
import {calendarFile,localStamp,makeDraft,maxSelection,receiptText} from './socialAssist'
import SocialText from './SocialText.vue'

const props=defineProps({items:{type:Array,required:true},english:Boolean,thread:Boolean,canPrepare:Boolean,demo:Boolean})
const emit=defineEmits(['close','prepare'])
const tr=(zh,en)=>props.english?en:zh
const platforms={discord:'Discord',telegram:'Telegram',instagram:'Instagram',messenger:'Messenger',threads:'Threads',line:'LINE'}
const choices=computed(()=>[
  ['summary',tr('整理重點','Summarize')],['reply',tr('擬回覆','Draft a reply')],['plans',tr('找約定','Find plans')]
])
const mode=ref('summary'),includeNames=ref(false),chosen=ref([]),displayLimit=ref(20)
const editing=ref(false),draft=ref(''),feedback=ref(''),calendar=ref(false)
const title=ref(''),start=ref(''),end=ref(''),location=ref(''),notes=ref('')
const locale=computed(()=>new Intl.DateTimeFormat(props.english?'en-GB':'zh-TW',{
  month:'numeric',day:'numeric',hour:'2-digit',minute:'2-digit',hourCycle:'h23'
}))
function stamp(item){
  const at=item.sourceAt>0||item.imported?item.sourceAt:item.at
  return at>0&&Number.isFinite(new Date(at).getTime())?locale.value.format(at):''
}
const todayOnly=ref(false)
const available=computed(()=>{
  if(!todayOnly.value)return props.items
  const today=new Date().toDateString()
  return props.items.filter(i=>{
    const at=i.sourceAt>0||i.imported?i.sourceAt:i.at
    return at>0&&new Date(at).toDateString()===today
  })
})
const ordered=computed(()=>available.value.filter(i=>chosen.value.includes(i.key)))
const preview=computed(()=>makeDraft(ordered.value,mode.value,props.english,includeNames.value))
const visible=computed(()=>available.value.slice(0,displayLimit.value))
function review(){
  feedback.value=''
  draft.value=preview.value
  editing.value=!!draft.value
}
function revise(){
  draft.value=feedback.value=''
  editing.value=false
}
function clear(){
  revise()
  chosen.value=[]
  todayOnly.value=includeNames.value=calendar.value=false
  mode.value='summary'
  displayLimit.value=20
  title.value=start.value=end.value=location.value=notes.value=''
}
function close(){clear();emit('close')}
defineExpose({clear})
// A fresh packet may replace a preview in place or remove a source. Never
// copy an edited draft after a receipt or its reviewed text has changed.
watch(preview,()=>{if(editing.value)revise()},{flush:'sync'})
watch(()=>props.thread,clear)
// With one message there is nothing to choose between.
watch(()=>props.items.length===1?props.items[0].key:'',key=>{if(key)chosen.value=[key]},{immediate:true})
watch(ordered,items=>{
  if(items.length!==chosen.value.length)chosen.value=items.map(i=>i.key)
})
watch(draft,()=>{feedback.value=''})
async function copyDraft(){
  const text=draft.value
  try{
    await navigator.clipboard.writeText(text)
    if(draft.value===text)feedback.value=tr('已複製，請自行貼到 AI 對話。','Copied. Paste into your AI chat when ready.')
  }catch{feedback.value=tr('無法寫入剪貼簿，請手動選取草稿複製。','Select the draft and copy it manually.')}
}
const timeZone=Intl.DateTimeFormat().resolvedOptions().timeZone
const invalid=computed(()=>start.value&&end.value&&!(localStamp(end.value)>localStamp(start.value)))
function saveEvent(){
  try{
    const file=calendarFile({title:title.value,start:start.value,end:end.value,location:location.value,notes:notes.value})
    const url=URL.createObjectURL(new Blob([file],{type:'text/calendar;charset=utf-8'}))
    const link=document.createElement('a')
    link.href=url;link.download='AgentHub.ics'
    link.click()
    setTimeout(()=>URL.revokeObjectURL(url),10000)
    feedback.value=tr('請在下載資料夾找到 AgentHub.ics，自行開啟匯入。','Open AgentHub.ics from Downloads to import it yourself.')
  }catch{feedback.value=tr('請檢查行程名稱與起訖時間後重試。','Check the event name and times, then try again.')}
}
</script>

<template>
  <div class="assist" :lang="english?'en':'zh-Hant'">
    <div class="assist-head">
      <button type="button" class="plain" :aria-label="tr('返回收件匣','Back to inbox')" @click="close"><ChevronLeft/></button>
      <h2 id="social-title">{{calendar?tr('行程草稿','Calendar draft'):editing?tr('檢查提問草稿','Review draft'):tr('整理來訊','Message assistant')}}</h2>
      <button v-if="!calendar&&!demo" type="button" class="quiet" @click="calendar=true;feedback=''"><CalendarDays/>{{tr('建立行程','New event')}}</button>
      <button v-else-if="calendar" type="button" class="quiet" @click="calendar=false;feedback=''">{{tr('回到草稿','Back to messages')}}</button>
    </div>
    <div class="assist-body" :key="calendar?'calendar':editing?'draft':'pick'">
      <form v-if="calendar" @submit.prevent="saveEvent" autocomplete="off">
        <p class="note">{{tr('依本機時區輸入。下載後自行匯入，不寄送邀請。','Use local time. Import the downloaded file yourself. No invitations are sent.')}} · {{timeZone}}</p>
        <details v-if="ordered.length">
          <summary>{{tr('參考已選來訊','Selected previews')}} ({{ordered.length}})</summary>
          <p v-for="item in ordered" :key="item.key" class="reference"><SocialText :text="receiptText(item)"/></p>
        </details>
        <label>{{tr('行程名稱','Event title')}}<input v-model="title" maxlength="180" required></label>
        <div class="times">
          <label>{{tr('開始','Starts')}}<input v-model="start" type="datetime-local" required></label>
          <label>{{tr('結束','Ends')}}<input v-model="end" type="datetime-local" required></label>
        </div>
        <p v-if="invalid" role="alert">{{tr('請確認日期有效，結束時間須晚於開始時間。','Use valid dates and an end time after the start.') }}</p>
        <label>{{tr('地點（選填）','Location (optional)')}}<input v-model="location" maxlength="240"></label>
        <label>{{tr('備註（選填）','Notes (optional)')}}<textarea v-model="notes" rows="3" maxlength="3000" spellcheck="false"></textarea></label>
        <button type="submit" class="primary" :disabled="!title.trim()||!start||!end||!!invalid"><Download/>{{tr('下載 .ics','Download .ics')}}</button>
      </form>
      <template v-else-if="!editing">
        <div class="modes" role="group" :aria-label="tr('提問類型','Draft type')">
          <button v-for="[id,name] in choices" :key="id" type="button" :aria-pressed="id===mode" @click="mode=id">{{name}}</button>
        </div>
        <div class="selection">
          <strong>{{thread?tr('這段對話','This conversation'):tr('目前清單','Current list')}}</strong>
          <span>{{chosen.length}} / {{maxSelection}}</span>
          <label v-if="!thread"><input v-model="todayOnly" type="checkbox" @change="displayLimit=20">{{tr('只看今天','Today only')}}</label>
          <button v-if="chosen.length" class="quiet" type="button" @click="chosen=[]">{{tr('清除選取','Clear selection')}}</button>
        </div>
        <p v-if="!available.length" class="note">{{tr('沒有可供選取的來訊。','No messages to select.')}}</p>
        <label v-for="item in visible" :key="item.key" class="receipt" :class="{picked:chosen.includes(item.key)}">
          <input v-model="chosen" type="checkbox" :value="item.key" :disabled="!receiptText(item)||chosen.length>=maxSelection&&!chosen.includes(item.key)">
          <span class="receipt-copy">
            <span class="origin"><strong class="crop"><SocialText :text="item.title||platforms[item.source]"/></strong>
              <small>{{platforms[item.source]}} · {{stamp(item)}}</small></span>
            <span class="preview"><template v-if="item.archivedWeb&&item.mine">{{tr('我','Me')}} · </template><SocialText :text="receiptText(item)||tr('只有數量，沒有內文','No message text')"/></span>
          </span>
        </label>
        <button v-if="available.length>visible.length" type="button" class="quiet" @click="displayLimit+=20">{{tr('顯示更多','Show more')}}</button>
      </template>
      <template v-else>
        <div class="selection">
          <strong>{{tr('已選 '+chosen.length+' 則',chosen.length+' selected')}}</strong>
          <button type="button" class="quiet" @click="revise">{{tr('重新選取並重建草稿','Reselect and reset draft')}}</button>
        </div>
        <textarea v-model="draft" class="editor" :aria-label="tr('提問草稿','Prompt draft')" spellcheck="false" autocomplete="off"></textarea>
        <p v-if="demo" class="note">{{tr('這是用範例訊息組成的提問。你可以修改文字，示範模式不會送到 AI 或剪貼簿。','This editable prompt uses sample messages. Demo mode never sends it to an AI or the clipboard.')}}</p>
        <p v-else class="note">{{tr('請先刪除內文中的個資。複製會放入系統剪貼簿。把草稿貼到 AI 對話並送出後，該服務會收到內容。','Remove personal details. Copy uses the system clipboard. Sending this draft in an AI chat shares it with that provider.')}}</p>
        <p v-if="canPrepare" class="note">{{tr('帶入時還要另選目標並確認，只填入輸入框。','Choose a destination and confirm to fill its input. You send it yourself.')}}</p>
        <p v-else-if="!demo" class="note">{{tr('若要直接帶入草稿，請先連接私人 AI，或建立沒有邀請、訪客與工具權限的單一 AI 聊天室。','To fill a chat directly, connect a private AI or create a single-agent room without invites, guests or tools.')}}</p>
      </template>
      <p v-if="feedback" role="status">{{feedback}}</p>
    </div>
    <div v-if="!calendar" class="assist-actions">
      <template v-if="!editing">
        <label><input v-model="includeNames" type="checkbox">{{tr('附上顯示名稱','Include sender names')}}</label>
        <button type="button" class="primary" :disabled="!preview" @click="review">{{tr('預覽草稿','Preview draft')}}<ArrowRight/></button>
      </template>
      <template v-else>
        <button v-if="demo" type="button" class="primary" @click="close">{{tr('完成體驗','Done')}}</button>
        <button v-else type="button" :class="canPrepare?'quiet':'primary'" :disabled="!draft.trim()" @click="copyDraft"><Copy/>{{tr('複製提問草稿','Copy draft')}}</button>
        <button v-if="canPrepare" type="button" class="primary" :disabled="!draft.trim()" @click="emit('prepare',draft)">{{tr('帶到 AI 輸入框','Prepare for AI')}}<ArrowRight/></button>
      </template>
    </div>
    <p class="privacy">{{tr('只在本機預覽，不會自動傳送。關閉後清除草稿。','Local preview only. Nothing is sent automatically. Closing clears the draft.')}}</p>
  </div>
</template>

<style scoped>
.assist{display:flex;flex:1;flex-direction:column;min-width:0;min-height:0;color:var(--ink);background:var(--paper);font-size:14px;container-type:inline-size}
.assist-head,.assist-actions,.selection,.origin,.modes,.receipt{display:flex;align-items:center;gap:10px}
.assist-head{border-bottom:1px solid var(--line);padding:13px 16px}
.assist-head h2{font-size:17px;font-weight:640;line-height:1.4;flex:1}
.assist button{padding:8px 11px;font-size:13px;gap:6px;font-weight:550}
.assist button svg{width:16px;height:16px}
.assist button.plain{padding:6px;color:var(--muted)}
.assist button.plain svg{width:20px;height:20px}
.quiet{color:var(--blue)}
.quiet:hover,.plain:hover,.receipt:hover{background:var(--input)}
.primary{background:var(--action);color:white}
.primary:enabled:hover{filter:brightness(1.08)}
.assist-body{flex:1;min-height:0;overflow:auto;overscroll-behavior:contain;padding:14px 18px;scrollbar-width:thin}
.modes{gap:4px;border-radius:11px;padding:4px;background:var(--input)}
.modes button{flex:1;color:var(--muted);padding:7px 4px;line-height:1.4}
.modes button[aria-pressed=true]{background:var(--paper);color:var(--blue);box-shadow:0 1px 4px #10153818}
.selection{font-size:13px;min-height:40px;margin:6px 0;justify-content:space-between;flex-wrap:wrap}
.selection label{display:flex;align-items:center;gap:5px}
.selection span{margin-right:auto;font-variant-numeric:tabular-nums;color:var(--muted)}
.selection button{padding-inline:5px}
.receipt{padding:11px;gap:12px;cursor:pointer;border-radius:9px}
.receipt.picked{background:var(--light)}
.receipt:has(:disabled){color:var(--muted);cursor:default}
.assist input[type=checkbox]{flex:none;width:16px;height:16px;margin:0;accent-color:var(--action)}
.receipt-copy{flex:1;min-width:0;display:grid;gap:2px}
.origin{justify-content:space-between}
.origin small{flex:none;font-size:12px;color:var(--muted)}
.preview{color:var(--muted);font-size:13px;white-space:pre-wrap;overflow-wrap:anywhere;display:-webkit-box;-webkit-line-clamp:2;-webkit-box-orient:vertical;overflow:hidden}
.picked .preview{color:var(--ink);display:block}
.assist-actions{flex-wrap:wrap;padding:12px 19px 6px;justify-content:space-between;border-top:1px solid var(--line)}
.assist-actions label{display:flex;align-items:center;gap:7px;font-size:13px;cursor:pointer}
.privacy,.note{font-size:12px;color:var(--muted);line-height:1.6}
.privacy{padding:4px 19px 13px}
.editor,form input,form textarea{border:1px solid var(--border);color:var(--ink);background:var(--input);border-radius:9px;min-width:0;width:100%;font:inherit;padding:9px 11px}
.editor{height:clamp(156px,34dvh,360px);line-height:1.6;resize:vertical;display:block;margin-bottom:10px}
.note+.note{margin-top:5px}
form{display:grid;gap:12px;max-width:580px;margin:auto;grid-template-columns:minmax(0,1fr)}
form label{display:grid;gap:4px;min-width:0;font-size:13px}
form button{justify-self:end}
.times{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,194px),1fr));gap:12px}
details summary{cursor:pointer;color:var(--blue);font-size:13px}
.reference{font-size:13px;margin-top:5px;overflow-wrap:anywhere;white-space:pre-wrap}
.assist [role=status],.assist [role=alert]{text-align:left;margin:9px 0;font-size:13px;color:var(--blue);padding:0}
.assist [role=alert]{color:var(--alert)}
@container(max-width:405px){
  .assist-head,.selection,.origin,.assist-actions{gap:5px}
  .assist-head{padding:10px 8px}
  .assist-head h2{font-size:15px}
  .assist-body{padding:9px}
  .assist button,.assist-actions label{font-size:12px}
  .assist button{padding:8px 6px}
  .receipt{padding:9px 6px;gap:9px}
  .origin small{font-size:11px}
  .assist-actions{padding:8px 12px 3px}
  .privacy{padding:5px 12px 10px}
}
</style>
