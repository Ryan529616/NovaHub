<script setup>
import {ref,onMounted,nextTick} from 'vue'
import {RotateCcw,X,ArrowDownToLine,FlaskConical,Compass,Inbox,MessagesSquare,Settings2,Sun,Moon} from 'lucide-vue-next'
import {tr} from './language'
import DailyDesk from './DailyDesk.vue'
import SocialInbox from './SocialInbox.vue'
import MessageBox from './MessageBox.vue'
import {inboxId} from './socialDisplay'
// getUrl: on the website there is nothing to go back to. Offer the download there.
const props=defineProps({getUrl:String})
const emit=defineEmits(['close'])
const dialog=ref(null),inbox=ref(null),run=ref(0),desk=ref(null)
const page=ref('inbox'),draft=ref(''),log=ref(null),sent=ref([])
const initialTheme=document.documentElement.dataset.theme==='dark'?'dark':'light'
const theme=ref(initialTheme)
function reset(){
  run.value++;draft.value='';sent.value=[];page.value='inbox';theme.value=initialTheme
}
function postSample(){
  if(!draft.value.trim())return
  sent.value.push(draft.value);draft.value=''
  nextTick(()=>{if(log.value)log.value.scrollTop=log.value.scrollHeight})
}
onMounted(()=>{
  // A modal takes the focus, which would scroll the page around the frame.
  if(props.getUrl)dialog.value.open=true
  else dialog.value.showModal()
})
function locate(key){
  const row=inbox.value?.sampleRows.find(r=>r.key===key)
  if(!row)return
  page.value='inbox'
  nextTick(()=>inbox.value?.open('',inboxId(row),true,key))
}
defineExpose({locate})
function quit(){
  dialog.value?.close()
  emit('close')
}
function hotkey(e){
  if(desk.value?.open)return
  if((e.ctrlKey||e.metaKey)&&e.key.toLowerCase()==='k'){
    e.preventDefault();if(page.value==='inbox')inbox.value?.search()
  }
}
</script>
<template>
<dialog ref="dialog" class="demo-screen" :data-look="theme" aria-labelledby="demo-title" @cancel.prevent="page==='inbox'?inbox?.escape():page='inbox'" @keydown="hotkey">
  <header class="demo-bar">
    <strong id="demo-title"><FlaskConical/>{{tr('示範模式','Demo mode')}}</strong>
    <span v-if="getUrl">{{tr('訊息都是虛構的，只在這個頁面裡','Made-up messages. They stay on this page.')}}</span>
    <span v-else>{{tr('虛構來訊 · 不連接帳號，離開即清除','Sample messages · No accounts connected here. Changes clear on exit.')}}</span>
    <button type="button" @click="reset"><RotateCcw/>{{tr('重設','Reset')}}</button>
    <a v-if="getUrl" class="end-demo" :href="getUrl" target="_top"><ArrowDownToLine/>{{tr('下載 Windows 版','Download for Windows')}}</a>
    <button v-else type="button" class="end-demo" @click="quit"><X/>{{tr('離開示範','Exit demo')}}</button>
  </header>
  <DailyDesk :key="'desk-'+run" ref="desk" demo can-open :rows="inbox?.sampleRows||[]" :sites="[]" :rooms="[]" :destinations="[]"
    @locate="(id,key)=>{page='inbox';nextTick(()=>inbox?.open('',id,true,key))}"/>
  <div class="demo-body">
    <nav :aria-label="tr('示範工作區','Demo workspace')">
      <button data-demo-tab="desk" @click="desk?.show()"><Compass/>Nova Deck</button>
      <button v-for="[tab,icon,label] in [['inbox',Inbox,tr('收件匣','Inbox')],['chat',MessagesSquare,tr('聊天室','Chat')],['settings',Settings2,tr('設定','Settings')]]"
        :key="tab" :data-demo-tab="tab" :aria-pressed="page===tab" @click="page=tab"><component :is="icon"/>{{label}}</button>
    </nav>
    <div v-show="page==='inbox'" class="sample-inbox"><SocialInbox :key="run" ref="inbox" demo active @close="quit" @save-card="m=>desk?.show('saved',m)" :starred="desk?.starred"/></div>
    <section v-show="page==='chat'" class="sample-chat">
      <div class="sample-title"><b>{{tr('週末單車計畫','Saturday ride')}}</b><span>{{tr('虛構對話，沒有連接 AI。你輸入的文字只在這裡顯示。','Sample chat. No AI is connected. Your text stays here.')}}</span></div>
      <div class="sample-log" ref="log">
        <p class="own">{{tr('週末想騎車去海邊，有沒有輕鬆的路線？','Any ideas for an easy weekend ride by the beach?')}}</p>
        <small>{{tr('範例回答','Sample answer')}}</small>
        <p>{{tr('從藍色大門出發，沿自行車道騎到木橋再折返。','Start at the blue gate and follow the bike path to the footbridge and back.')}}</p>
        <p>{{tr('來回大約 8 公里，回程可以在海邊的咖啡店休息。','It’s about 8 km. Stop at the beach café on the way back.')}}</p>
        <p v-for="(body,i) in sent" :key="i" class="own">{{body}}</p>
      </div>
      <div class="sample-compose"><MessageBox v-model="draft" text-only context="demo" :label="tr('示範訊息','Demo message')" :placeholder="tr('試著輸入，再切回收件匣','Type here, then switch to Inbox')" :disabled="!draft.trim()" @send="postSample"/></div>
    </section>
    <section v-if="page==='settings'" class="sample-settings">
      <h2>{{tr('外觀','Appearance')}}</h2>
      <p>{{tr('顏色只套用到示範畫面，不會更動你的設定。','This theme applies to the demo only. Your settings stay the same.')}}</p>
      <button v-for="[key,icon,label] in [['light',Sun,tr('淺色','Light')],['dark',Moon,tr('深色','Dark')]]" :key="key" :aria-pressed="key===theme" @click="theme=key"><component :is="icon"/>{{label}}</button>
    </section>
  </div>
</dialog>
</template>
<style scoped>
.demo-screen{width:100%;height:100%;max-width:none;max-height:none;inset:0;margin:0;padding:0;background:var(--paper);color:var(--ink);border:none;overflow:hidden}
.demo-screen[open]{display:grid;grid-template-rows:auto minmax(0,1fr)}
.demo-screen[data-look=light]{--paper:#fff;--ink:#20243a;--muted:#636e88;--input:#f3f5fa;--side:#f7f8fc;--line:#e1e6ef;--desk-ink:#5547be;--desk-tint:#eeecff;--hover:#e9ecf6;color-scheme:light}
.demo-screen[data-look=dark]{--paper:#1d1f2a;--ink:#eceefa;--muted:#adb6cd;--input:#282b3a;--side:#181a24;--line:#323549;--desk-ink:#bdb6ff;--desk-tint:#353052;--hover:#30334b;color-scheme:dark}
.demo-screen{--blue:var(--desk-ink);--light:var(--desk-tint);--border:var(--line);--action:#6052d8}
.demo-body{display:grid;grid-template-columns:78px minmax(0,1fr);grid-template-rows:minmax(0,1fr);min-height:0}
.demo-body nav{background:var(--side);display:flex;flex-direction:column;gap:10px;padding:12px 6px;border-right:1px solid var(--line)}
.demo-body nav button{flex-direction:column;gap:6px;padding:12px 2px;font-size:12px;color:var(--muted)}
.demo-body button[aria-pressed=true]{background:var(--desk-tint);color:var(--desk-ink)}
.demo-body nav svg,.sample-settings svg{width:20px;height:20px}
.sample-inbox,.sample-chat{min-width:0;min-height:0}
.sample-chat{display:flex;flex-direction:column}
.sample-title{padding:16px 22px;border-bottom:1px solid var(--line);display:grid;gap:4px}
.sample-title span,.sample-log small{color:var(--muted);font-size:13px;line-height:1.5}
.sample-log,.sample-compose,.sample-settings{width:min(100%,800px);margin:0 auto;padding:18px;overflow:auto}
.sample-log{flex:1;min-height:0}
.sample-log p{max-width:85%;width:fit-content;line-height:1.55;padding:10px 15px;margin:4px 0;border-radius:18px;background:var(--input);white-space:pre-wrap;overflow-wrap:anywhere}
.sample-log .own{background:var(--action);color:white;margin:14px 0 14px auto}
.sample-compose{overflow:visible}
.sample-compose :deep(.field){background:var(--input);border-color:var(--line)}
.sample-compose :deep(textarea){color:var(--ink)}
.sample-settings{padding-top:40px}
.sample-settings p{color:var(--muted);line-height:1.6}
.sample-settings button{margin-right:9px;padding:12px 18px;border:1px solid var(--line)}
@media(max-width:750px){.demo-body{grid-template-columns:minmax(0,1fr);grid-template-rows:minmax(0,1fr) auto}.demo-body nav{grid-row:2;flex-direction:row;padding:5px;border-top:1px solid var(--line)}.demo-body nav button{flex:1;padding:7px;flex-direction:row}.sample-compose{padding:8px}}
.demo-screen::backdrop{background:var(--paper)}
@media(max-width:460px){.demo-body nav button{flex-direction:column;padding:4px;gap:2px;font-size:11px;min-width:0}.demo-body nav svg{flex:none;width:16px;height:16px}}
.demo-bar{display:flex;align-items:center;gap:15px;background:var(--desk-tint);padding:10px 18px;color:var(--ink);border-bottom:1px solid var(--line);flex-wrap:wrap}
.demo-bar strong,.demo-bar button,.demo-bar a{display:flex;align-items:center;gap:6px;font-size:14px}
.demo-bar strong{color:var(--desk-ink)}
.demo-bar span{font-size:13px;line-height:1.45;color:var(--muted)}
.demo-bar svg{width:17px;height:17px}
.demo-bar button,.demo-bar a{padding:7px 10px;font-size:13px;font-weight:600}
.demo-bar a{border-radius:9px;text-decoration:none}
.demo-bar button:first-of-type{margin-left:auto}
.demo-bar button:hover{background:var(--hover)}
.demo-bar .end-demo{background:var(--paper);color:var(--desk-ink)}
@media(max-width:750px){.demo-bar{padding:8px 12px;gap:5px}.demo-bar span{order:4;width:100%;font-size:12px}.demo-bar button,.demo-bar a{padding:6px}}
</style>
