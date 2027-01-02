<script setup>
import {ref,computed,onMounted,onBeforeUnmount} from 'vue'
import {X,FileUp,Trash2,ChevronRight,ShieldCheck} from 'lucide-vue-next'
import {tr} from './language'
import PersonalMark from './PersonalMark.vue'

const props=defineProps({api:Function,sites:Array,rows:Array,initial:String})
const emit=defineEmits(['close','refresh','locate'])
const dialog=ref(),site=ref(props.initial||props.sites[0]),batch=ref(null),busy=ref(false),label=ref('')
const picks=ref([]),query=ref(''),error=ref(''),receipt=ref(''),fileField=ref(null)
const discord=computed(()=>site.value==='discord')
const saved=computed(()=>{
 const groups=new Map()
 for(const row of props.rows)if(row.source===site.value){
  const key=row.conversation
  if(!groups.has(key))groups.set(key,{key,title:row.title,count:0,latest:row})
  const g=groups.get(key);g.count++;if(g.latest.at<row.at)g.latest=row
 }
 return [...groups.values()].sort((a,b)=>b.latest.at-a.latest.at)
})
const filtered=computed(()=>(batch.value?.chats||[]).filter(c=>c.title.toLowerCase().includes(query.value.trim().toLowerCase())))
const amount=computed(()=>batch.value?.chats.reduce((n,c)=>n+(picks.value.includes(c.id)?c.count:0),0)||0)
async function inspect(e){
 const file=e.target.files?.[0]
 e.target.value=''
 if(!file||busy.value)return
 error.value=receipt.value=''
 if(file.size>32*1024*1024){error.value=tr('請選擇 32 MiB 以內的檔案。','Choose a file up to 32 MiB.');return}
 busy.value=true
 try{
  const response=await fetch('/hub/personal-import',{method:'POST',headers:{'Content-Type':'application/octet-stream','X-Agent-Hub':'1','X-Site':site.value,'X-Account-Label':encodeURIComponent(label.value.trim())},body:file,signal:AbortSignal.timeout(45000)})
  const data=await response.json()
  if(!response.ok||!Array.isArray(data.chats))throw Error(data.error||tr('無法預覽這個檔案。','Cannot preview this export.'))
  batch.value=data;picks.value=[];query.value=''
 }catch(e){error.value=e.message}
 finally{busy.value=false}
}
function cancel(){
 if(batch.value)props.api('extensions',{op:'cancelHistory',ticket:batch.value.ticket}).catch(()=>{})
 batch.value=null;picks.value=[];error.value=receipt.value=''
}
function choose(s){if(!busy.value&&!batch.value){site.value=s;error.value=receipt.value='';label.value=''}}
async function commit(){
 if(!batch.value||busy.value||!picks.value.length)return
 busy.value=true
 try{
  const r=await props.api('extensions',{op:'importHistory',site:site.value,ticket:batch.value.ticket,selected:picks.value,confirmed:true})
  receipt.value=tr('新增 '+r.added+' 則，略過 '+r.duplicate+' 則重複紀錄。',r.added+' added, '+r.duplicate+' duplicates skipped.')
  emit('refresh')
 }catch(e){error.value=e.message+tr('，請重新預覽。',' Please preview again.')}
 finally{busy.value=false;batch.value=null;picks.value=[]}
}
async function remove(row){
 if(busy.value||!window.confirm(tr('刪除此對話在 NovaHub 的匯入紀錄與聯絡人連結？原平台不受影響。','Delete the local archive and contact link? The original chat stays untouched.')))return
 busy.value=true
 try{await props.api('extensions',{op:'dropHistory',site:site.value,thread:row.key,confirmed:true});emit('refresh');receipt.value=''}
 catch(e){error.value=e.message}finally{busy.value=false}
}
onMounted(()=>dialog.value.showModal())
onBeforeUnmount(cancel)
</script>
<template>
 <dialog class="archive" ref="dialog" @cancel.prevent="!busy&&emit('close')" :aria-label="tr('匯入對話','Import chats')">
  <header><h2>{{tr('匯入對話','Import chats')}}</h2><button :disabled="busy" @click="emit('close')" :aria-label="tr('關閉','Close')"><X/></button></header>
  <nav><button v-for="s in sites" :key="s" :data-site="s" :disabled="busy||!!batch" :aria-pressed="site===s" @click="choose(s)"><PersonalMark :site="s"/>{{s==='discord'?'Discord':'Telegram'}}</button></nav>
  <p v-if="!sites.length">{{tr('請先在擴充中心加入 Discord 或 Telegram。','Add Discord or Telegram in Extensions first.')}}</p>
  <p v-else-if="discord">{{tr('選擇 Discord 官方資料包 ZIP。僅匯入你自己送出的一對一私訊文字。','Choose your Discord data ZIP. Only your own one-to-one DM text is included.')}}</p>
  <p v-else>{{tr('選擇 Telegram Desktop 的 result.json，可用單一私人聊天室或完整匯出。','Select Telegram Desktop result.json from one personal chat or a full export.')}}</p>
  <p class="safety"><ShieldCheck/>{{tr('只在本機解析，確認後加密保存。略過群組、媒體與附件。','Local preview and encrypted storage after confirmation. Groups and attachments are skipped.')}}</p>
  <p v-if="error" role="alert">{{error}}</p><p v-if="receipt" role="status">{{receipt}}</p>
  <template v-if="batch">
   <input v-model="query" type="search" :placeholder="tr('篩選對話','Filter chats')">
   <p>{{tr('每次最多勾選 100 段對話。本機最多保存 200 段、共 10,000 則訊息。','Select up to 100 chats. Local limit of 200 chats and 10,000 messages.')}}</p>
   <p>{{tr('略過的訊息或重複項目','Skipped messages or duplicates')}} {{batch.skipped}} · {{tr('排除的對話','Excluded chats')}} {{batch.excluded}}</p>
   <div class="list"><label v-for="c in filtered" :key="c.id"><input type="checkbox" v-model="picks" :value="c.id" :disabled="busy||picks.length>=100&&!picks.includes(c.id)"><span>{{c.title}} · {{c.id.slice(-5)}}<small>{{c.sample}}</small></span><b>{{c.count}}</b></label></div>
   <footer><button :disabled="busy" @click="cancel">{{tr('取消','Cancel')}}</button><button class="primary confirm-import" :disabled="busy||!picks.length" @click="commit">{{tr('匯入 '+amount+' 則訊息','Import '+amount+' messages')}}</button></footer>
  </template>
  <template v-else-if="sites.length">
   <input v-if="!discord" class="account-label" v-model="label" maxlength="48" :placeholder="tr('缺少帳號識別時填寫本機代稱，例如「私人」','Local account label if the export has no owner ID')">
   <input hidden ref="fileField" type="file" :accept="discord?'.zip':'.json'" @change="inspect">
   <button class="primary inspect-file" :disabled="busy" @click="fileField.click()"><FileUp/>{{busy?tr('處理中…','Working…'):tr('選擇檔案並預覽','Choose and preview')}} · 32 MiB</button>
   <h3>{{tr('已保存的對話','Saved chats')}} · {{saved.length}}</h3>
   <div class="list"><div v-for="chat in saved" :key="chat.key"><button class="go-saved" @click="emit('locate',site+'/'+chat.key,chat.latest.key)"><span>{{chat.title}} · {{chat.key.slice(-5)}}<small>{{chat.latest.preview}}</small></span>{{chat.count}}<ChevronRight/></button>
    <button :disabled="busy" :aria-label="tr('刪除本機紀錄','Delete local history')" @click="remove(chat)"><Trash2/></button></div></div>
  </template>
 </dialog>
</template>
<style scoped>
.archive{position:fixed;inset:0;width:min(510px,94vw);max-height:92dvh;margin:auto;border:1px solid var(--line);border-radius:20px;background:var(--paper);color:var(--ink);padding:24px;font-size:14px;line-height:1.55;box-shadow:0 24px 100px #0005}
.archive::backdrop{background:#080c1e86;backdrop-filter:blur(4px)}
header,nav,button,footer,label,.list>div,.safety{display:flex;align-items:center;gap:10px}
header,.list>div{justify-content:space-between}header h2{margin:0;font-size:20px}
button{padding:9px;color:inherit;border-radius:10px;justify-content:center}button:hover,button[aria-pressed=true]{background:var(--light);color:var(--blue)}button:disabled{opacity:.5}
svg{width:17px;height:17px;flex:none}nav{margin:16px 0}nav svg{width:23px;height:23px}
p,small{color:var(--muted);line-height:1.55}p[role=alert]{color:var(--alert,#d66)}p[role=status]{color:var(--blue)}.safety,small{font-size:12px}
.primary{background:var(--action);color:white;font-weight:600;padding:11px 16px}.inspect-file{width:100%;margin-top:14px}
.list{max-height:34dvh;overflow:auto}.list>div,label{border-top:1px solid var(--line)}label{padding:12px 3px;cursor:pointer}
.go-saved,span{flex:1;min-width:0;text-align:left}span,small{display:block;white-space:nowrap;overflow:hidden;text-overflow:ellipsis}
input:not([type=checkbox]){border-radius:10px;border:1px solid var(--line);background:var(--input);color:inherit;width:100%;padding:10px}footer{justify-content:flex-end;margin-top:16px}
</style>
