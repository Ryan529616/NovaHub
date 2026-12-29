<script setup>
import {computed,ref,watch,nextTick,onBeforeUnmount} from 'vue'
import {ArrowLeft,ChevronRight,Download,Trash2,FileJson,HardDrive} from 'lucide-vue-next'
import {tr,english} from './language'
import {receiptText} from './socialAssist'
import {selectedPreviews,exportLimit} from './inboxExport'

const props=defineProps({packet:Object,meta:Object,apps:Object})
const emit=defineEmits(['back','command'])
const source=ref(''),mode=ref(''),keys=ref([]),names=ref(false),review=ref(null)
const status=ref(''),busy=ref(0),heading=ref(null),scroll=ref(null)
const usage=computed(()=>props.packet.agreed&&props.packet.usage||{})
const stats=computed(()=>usage.value[source.value])
const app=computed(()=>props.apps[source.value]?.name)
const disabled=computed(()=>!stats.value||props.packet.off.includes(source.value)||!!props.packet.signing||!!busy.value)
const choices=computed(()=>props.packet.items.filter(i=>i.source===source.value&&!i.ignored&&!i.igPending&&receiptText(i)))
const output=computed(()=>selectedPreviews(props.packet.items,source.value,keys.value,names.value))
const when=value=>new Date(value).toLocaleString(english.value?'en-US':'zh-TW')
function bytes(n){
  if(!Number.isFinite(n)||n<0)return '—'
  if(n<1024)return n+' B'
  return n<1048576?(n/1024).toFixed(1)+' KB':(n/1048576).toFixed(1)+' MB'
}
function focus(){
  nextTick(()=>{if(scroll.value)scroll.value.scrollTop=0;heading.value?.focus({preventScroll:true})})
}
function reset(){
  keys.value=[];names.value=false;mode.value='';review.value=null
}
function back(){
  if(busy.value)return
  status.value=''
  if(mode.value==='review'){mode.value='export';review.value=null}
  else if(mode.value)reset()
  else if(source.value)source.value=''
  else return emit('back')
  focus()
}
function choose(id){reset();status.value='';source.value=id;focus()}
function begin(action){
  if(disabled.value)return
  status.value=''
  if(action==='review'){
    if(!output.value)return
    review.value=JSON.stringify(output.value,null,2)
  }else if(action!=='export')review.value=props.packet.revision
  mode.value=action;focus()
}
function changed(){
  reset();status.value=tr('資料已變動，請重新確認。','Data changed. Please review it again.')
}
watch(()=>props.packet,()=>{
  if(!source.value||busy.value)return
  if(!stats.value||props.packet.off.includes(source.value)){choose('');return}
  if(mode.value==='review'&&review.value!==JSON.stringify(output.value,null,2))changed()
  else if(mode.value==='export')keys.value=keys.value.filter(k=>choices.value.some(i=>i.key===k))
  else if(['photos','read'].includes(mode.value)&&review.value!==props.packet.revision)changed()
})
function download(){
  if(disabled.value||!output.value||mode.value!=='review'||review.value!==JSON.stringify(output.value,null,2))return changed()
  const a=document.createElement('a')
  const url=URL.createObjectURL(new Blob([review.value],{type:'application/json'}))
  a.href=url;a.download='Agent-Hub-'+source.value+'-'+Date.now()+'.json'
  document.body.append(a);a.click();a.remove()
  setTimeout(()=>URL.revokeObjectURL(url),30000)
  reset();status.value=tr('已要求下載，請查看下載位置。','Download requested. Check your downloads.')
}
let timeout
function clean(){
  if(disabled.value||!['read','photos'].includes(mode.value)||review.value!==props.packet.revision)return changed()
  busy.value=review.value
  timeout=setTimeout(()=>done({revision:busy.value,source:source.value,result:'unknown'}),10000)
  emit('command','clean:'+mode.value+':'+source.value+':'+busy.value)
}
function done(data){
  if(!busy.value||data.revision!==busy.value||data.source!==source.value)return
  clearTimeout(timeout);busy.value=0;reset()
  if(data.result==='changed')return changed()
  status.value=data.result==='ok'?tr('已清理本機資料。','Local cleanup complete.'):
    data.result==='partial'?tr('部分快取無法清理，請核對剩餘用量。','Some cache files remain. Check storage usage.'):
    data.result==='storage'?tr('寫入失敗，已保留原有預覽。','Write failed. Previews were kept.'):
    tr('無法確認結果，請重新查看用量。','Could not confirm the result. Check usage again.')
}
onBeforeUnmount(()=>clearTimeout(timeout))
defineExpose({back,done})
</script>

<template>
  <section class="data-view">
    <header><button class="icon" :disabled="!!busy" @click="back" :aria-label="tr('返回','Back')"><ArrowLeft/></button>
      <h2 ref="heading" tabindex="-1">{{app||tr('資料管理','Manage data')}}</h2>
    </header>
    <div class="data-scroll" ref="scroll">
      <p role="status" v-if="status" class="notice">{{status}}</p>
      <template v-if="!source">
        <h3><HardDrive/>{{tr('這台電腦','On this computer')}}</h3>
        <div class="summary">
          <span>{{tr('聊天資料庫','Chat database')}}<strong>{{bytes(meta?.dbBytes)}}</strong><small>{{meta?.chatCount||0}} {{tr('則訊息','messages')}}</small></span>
          <span>{{tr('聊天附件','Chat attachments')}}<strong>{{bytes(meta?.storage)}}</strong><small>{{tr('檔案總大小','Total file size')}}</small></span>
        </div>
        <h3>{{tr('社群來訊','Social previews')}}</h3>
        <p v-if="!packet.agreed">{{tr('尚未同意使用社群收件匣。','Social inbox consent is off.')}}</p>
        <button v-for="(u,id) in usage" :key="id" class="source-entry" :data-app="id" @click="choose(id)">
          <component :is="apps[id].icon"/><span>{{apps[id].name}}<small>{{u.count}} {{tr('筆預覽','previews')}} · {{u.unread}} {{tr('未讀','unread')}}</small></span>
          <small>{{u.bytes<0||u.photos<0?'—':bytes(u.bytes+u.photos)}}</small><ChevronRight/>
        </button>
        <p>{{tr('用量包含本機預覽紀錄和頭像快取，不含平台登入資料或瀏覽器快取。','Counts local preview records and cached photos. Excludes browser caches and sign-ins.')}}</p>
      </template>
      <template v-else-if="stats&&!mode">
        <div class="summary"><span>{{tr('預覽紀錄','Preview history')}}<strong>{{bytes(stats.bytes)}}</strong><small>{{stats.count}} {{tr('筆預覽','previews')}}</small></span>
          <span>{{tr('頭像快取','Cached photos')}}<strong>{{bytes(stats.photos)}}</strong></span></div>
        <button class="action" :disabled="disabled||!choices.length" @click="begin('export')"><Download/>{{tr('選取來訊匯出','Select previews to export')}}</button>
        <button class="action" :disabled="disabled||!stats.removable||packet.historyError" @click="begin('read')"><Trash2/>{{tr('清理已讀預覽','Clear read previews')}} ({{stats.removable}})</button>
        <button class="action" :disabled="disabled||stats.photos<=0" @click="begin('photos')"><Trash2/>{{tr('清理頭像快取','Clear photo cache')}}</button>
        <p>{{tr('只影響本機，不會登出、通知對方或變更平台訊息。同步時可能再次出現平台仍顯示的預覽和頭像。','Changes stay on this PC. Sign-ins and original messages stay intact. Sync may restore previews and photos still on the platform.')}}</p>
        <p v-if="packet.historyError" role="alert">{{tr('無法安全讀寫本機紀錄，已停用預覽清理。','History unavailable. Preview cleanup is disabled.')}}</p>
      </template>
      <template v-else-if="mode==='export'">
        <h3>{{tr('選取來訊','Choose previews')}} · {{keys.length}} / {{exportLimit}}</h3>
        <p>{{tr('僅匯出勾選的文字預覽和時間。預覽可能截斷，時間可能為估計值。','Only selected text and times are exported. Previews may be truncated and times approximate.')}}</p>
        <label class="option"><input type="checkbox" v-model="names">{{tr('附上顯示名稱','Include display names')}}</label>
        <label v-for="i in choices" :key="i.key" class="choice">
          <input type="checkbox" v-model="keys" :value="i.key" :disabled="keys.length>=exportLimit&&!keys.includes(i.key)">
          <span><small>{{i.title}} · {{when(i.at)}}</small>{{receiptText(i)}}</span>
        </label>
        <footer><button class="action" :disabled="disabled||!output" @click="begin('review')">{{tr('檢查匯出內容','Review export')}} ({{keys.length}})</button></footer>
      </template>
      <template v-else-if="mode==='review'">
        <h3><FileJson/>{{tr('確認匯出','Review export')}}</h3>
        <p>{{tr('檔案是未加密的 JSON，訊息內可能含有姓名或私人資訊。請確認以下完整內容。','This JSON file is unencrypted. Text may include names or private information. Review the full contents below.')}}</p>
        <pre>{{review}}</pre>
        <footer><button class="action" :disabled="disabled" @click="download">{{tr('下載 JSON','Download JSON')}}</button></footer>
      </template>
      <template v-else-if="stats">
        <h3>{{mode==='read'?tr('清理 '+stats.removable+' 筆已讀預覽？','Clear '+stats.removable+' read previews?'):tr('清理頭像快取？','Clear cached photos?')}}</h3>
        <p>{{mode==='read'?tr('本機清理無法復原。保留有草稿、已存對話或傳送紀錄、未讀、釘選、靜音、提醒、忽略及手動保留的預覽。','This cannot be undone. Previews with drafts, saved chats or send records, and unread, pinned, muted, scheduled, ignored or explicitly kept previews stay here.'):tr('僅清理這個來源的本機頭像。下次同步時會重新載入。','Only cached photos for this source will be removed. They may reload on the next sync.')}}</p>
        <footer><button class="action" :disabled="!!busy" @click="back">{{tr('取消','Cancel')}}</button><button class="action danger" :disabled="disabled" @click="clean">{{tr('確認清理','Confirm cleanup')}}</button></footer>
      </template>
    </div>
  </section>
</template>

<style scoped>
.data-view{display:flex;flex-direction:column;height:100%;max-width:700px;margin:auto;min-width:0}
header,h3,.source-entry,.action,.choice,.option,footer{display:flex;align-items:center;gap:12px}
header{padding:14px 16px;border-bottom:1px solid var(--line)}
h2,h3,p,pre{margin:0}h2{font-size:18px;outline:0}h3{font-size:15px;margin-bottom:14px}
.data-scroll{min-height:0;overflow:auto;padding:24px clamp(14px,4vw,34px);overflow-wrap:anywhere}
.summary{display:grid;grid-template-columns:1fr 1fr;gap:12px;margin-bottom:28px}
.summary span,pre{background:var(--input);border-radius:13px;padding:16px;font-size:13px}
strong,small{display:block}strong{font-size:21px;margin-top:8px;font-weight:600}
small,p{font-size:13px;line-height:1.65;color:var(--muted)}p{margin:12px 0 20px}.notice{color:var(--blue)}
.source-entry,.action,.choice,.option{width:100%;text-align:left;min-height:48px;padding:11px 6px;border-bottom:1px solid var(--line)}
.source-entry span,.choice span{flex:1}.choice{align-items:flex-start;line-height:1.65;white-space:pre-wrap;cursor:pointer}
input{flex:none;width:17px;height:17px;margin:4px 0;accent-color:var(--blue)}
.source-entry:hover,.choice:hover,.action:hover{background:var(--input)}
svg{flex:none;width:19px;height:19px}.action{color:var(--blue);font-size:14px}
button:disabled{opacity:.5;cursor:default}
footer{position:sticky;bottom:0;padding:12px 0;background:var(--paper)}
footer .action{justify-content:center;border:1px solid var(--line);border-radius:10px;background:var(--input)}
.danger{color:var(--red,#eb7373)}pre{white-space:pre-wrap;line-height:1.7}
</style>
