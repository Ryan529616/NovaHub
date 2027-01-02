<script setup>
import {computed,nextTick,onBeforeUnmount,ref,watch} from 'vue'
import {ArrowUp,ArrowUpRight,Check,Copy,CornerUpLeft,ShieldCheck,Sparkles,Trash2,X} from 'lucide-vue-next'
import {tr} from './language'
import {maxReply} from './replyDrafts'
import SocialText from './SocialText.vue'

const props=defineProps({book:Object,item:Object,held:Object,app:String,quote:String,excerpt:String,older:Boolean,contact:Boolean,canReview:Boolean,bar:String,demo:Boolean})
const emit=defineEmits(['assist','locate','latest','held','clear-excerpt'])
const draft=props.book.select(props.item)
const field=ref(null),copied=ref(''),confirming=ref(false)
const dirty=computed(()=>draft.text!==draft.saved||draft.pending?.op==='save')
const reviewing=computed(()=>['review','resolve'].includes(draft.pending?.op))
const reviewingId=ref('')
watch(()=>props.held?.id,()=>{reviewingId.value=''})
const error=computed(()=>({
  limit:tr('此平台已存 64 份草稿，請先清除一份。','64 drafts saved for this app. Clear one to save more.'),
  invalid:tr('含無法儲存的字元，請修改。','Remove unsupported characters.'),
  storage:tr('無法存檔，請先複製備份。','Could not save. Copy a backup first.'),
  timeout:tr('尚未確認儲存狀態。','Could not confirm draft status.'),
  changed:draft.other?tr('Hub 已存有另一份草稿。','Hub has another saved draft.'):tr('草稿狀態已變動，請重新核對。','Draft changed. Check it again.'),
  review:tr('無法核對這段對話，草稿仍在。','Could not verify this chat. Draft kept.')
})[draft.error])
const status=computed(()=>error.value||copied.value||(!draft.loaded?tr('讀取中…','Loading…'):
  props.demo?tr('示範草稿 · 離開即清除','Demo draft · Cleared on exit'):
  dirty.value?tr('儲存中…','Saving…'):draft.text?tr('已加密儲存於本機','Saved encrypted on this PC'):
  tr('只在 Hub 預覽，不會傳送已讀','Local preview · No read receipt')))
// One button for the next step, in one place. Enter does the same.
const site=computed(()=>props.item.source==='instagram'?'IG':props.app)
const next=computed(()=>props.demo||props.item.sendHeld||!draft.loaded||!draft.text.trim()?'':props.canReview?'review':'copy')
const official=computed(()=>['instagram','messenger'].includes(props.item.source))
const barred=computed(()=>({
  open:tr('官方對話開著，送完或關閉後再繼續','The official chat is open. Finish or close it first'),
  chat:tr('尚未核對這段對話','This chat is not verified yet')
})[props.bar]||tr(site.value+' 尚未連上',site.value+' is not connected yet'))
const blocked=computed(()=>reviewing.value||draft.error==='changed')
const wanted=ref(false)
function go(){
  if(!next.value||blocked.value)return
  if(next.value==='copy'){copy();return}
  // The official page takes over the stored draft, so the text on screen is saved first.
  wanted.value=true
  if(draft.error)props.book.retry(draft)
  else props.book.flush(draft)
  proceed()
}
function proceed(){
  if(!wanted.value||draft.pending)return
  if(draft.error||next.value!=='review'){wanted.value=false;return}
  if(draft.text!==draft.saved)return
  wanted.value=false
  props.book.review(draft)
}
watch(()=>[draft.pending,draft.saved,draft.error],proceed)
function write(text){wanted.value=false;props.book.edit(draft,text)}
function enter(e){
  if(e.shiftKey||e.isComposing||e.keyCode===229||props.demo||props.item.sendHeld)return
  e.preventDefault()
  go()
}
let timeout
function fit(){
  const el=field.value
  if(!el)return
  el.style.height='auto'
  el.style.height=Math.min(el.scrollHeight,128)+'px'
}
function focus(){nextTick(()=>{fit();field.value?.focus()})}
defineExpose({focus})
watch(()=>[draft.text,draft.loaded],()=>{
  copied.value=''
  confirming.value=false
  nextTick(fit)
},{immediate:true})
function resolve(choice){
  if(reviewingId.value&&reviewingId.value===props.held?.id)props.book.resolve(draft,choice,reviewingId.value)
  reviewingId.value=''
}
const quotedText=computed(()=>{
  const source=(props.excerpt||props.quote||'').trim()
  const excerpt=Array.from(source)
  return (excerpt.length>220?excerpt.slice(0,220).join('')+'…':source).replace(/^/gm,'> ')+'\n'
})
function insertQuote(){
  const prefix=quotedText.value
  if(!draft.loaded||draft.pending||draft.text.startsWith(prefix)||draft.text.length+prefix.length>maxReply)return
  props.book.edit(draft,prefix+draft.text)
  if(props.excerpt)emit('clear-excerpt')
  nextTick(()=>{focus();field.value?.setSelectionRange(draft.text.length,draft.text.length)})
}
function discard(){
  props.book.edit(draft,'')
  props.book.flush(draft)
  confirming.value=false
  focus()
}
async function copy(){
  const text=draft.text
  if(!text.trim()||props.demo)return
  copied.value=''
  try{
    await navigator.clipboard.writeText(text)
    if(!field.value||draft.text!==text)return
    copied.value=tr('已複製，到 '+site.value+' 貼上送出。','Copied. Paste and send in '+site.value+'.')
    clearTimeout(timeout);timeout=setTimeout(()=>copied.value='',4200)
  }catch{
    field.value?.select()
    copied.value=tr('請按 Ctrl+C 複製。','Press Ctrl+C to copy.')
  }
}
onBeforeUnmount(()=>{clearTimeout(timeout);props.book.flush(draft)})
</script>

<template>
  <div class="reply-panel" @keydown.esc="confirming&&($event.stopPropagation(),confirming=false)">
    <div v-if="item.sendHeld" class="hold-note" @keydown.esc.stop="reviewingId=''">
      <div class="decision" v-if="!reviewingId">
        <span>{{tr('上次傳送待核對，已暫停重送。','Check your last send. Retrying is on hold.')}}</span>
        <button v-if="held" :disabled="dirty||!!draft.pending||!draft.loaded||!!draft.error" @click="reviewingId=held.id">{{tr('核對結果','Check result')}}</button>
        <button v-else @click="emit('held')">{{tr('查看待核對訊息','Find pending message')}}</button>
      </div>
      <template v-else-if="held&&held.id===reviewingId">
        <time>{{new Date(held.at).toLocaleString()}}</time>
        <p dir="auto"><SocialText :text="held.text"/></p>
        <span>{{tr('請先看過官方對話和輸入框。選擇結果只更新本機紀錄，不會重送。','Check the original chat and composer first. This only updates your record and never resends.')}}</span>
        <div class="decision">
          <button @click="reviewingId=''">{{tr('取消','Cancel')}}</button>
          <button :disabled="dirty||!!draft.pending" @click="resolve('unsent')">{{tr('確認未送出','Not sent')}}</button>
          <button :disabled="dirty||!!draft.pending" @click="resolve('sent')">{{tr('確認已送出','Sent')}}</button>
        </div>
      </template>
    </div>
    <div v-if="older||excerpt" class="reply-context">
      <button class="reply-reference" @click="emit('locate')"><CornerUpLeft/><span class="crop"><SocialText :text="excerpt||quote"/></span></button>
      <button v-if="(excerpt||quote)&&!item.sendHeld" class="add-text-quote" :disabled="!draft.loaded||!!draft.pending||draft.text.startsWith(quotedText)||draft.text.length+quotedText.length>maxReply" @click="insertQuote">{{tr('插入引文','Insert text quote')}}</button>
      <button class="mini" :title="excerpt?tr('取消引用','Dismiss quote'):tr('改寫給最新來訊，保留這份草稿','Write a separate reply to the latest message')" :aria-label="excerpt?tr('取消引用','Dismiss quote'):tr('回到最新來訊','Reply to latest')" @click="excerpt?emit('clear-excerpt'):emit('latest')"><X/></button>
    </div>
    <div class="reply-field">
      <textarea ref="field" rows="1" autocomplete="off" spellcheck="false" :maxlength="maxReply"
        :aria-label="tr('回覆草稿','Reply draft')" :placeholder="tr('寫給 ','Draft a reply to ')+(item.title||app)+tr('…','…')"
        :disabled="!draft.loaded||reviewing" :value="draft.text"
        @input="write($event.target.value)" @blur="book.flush(draft)" @keydown.enter="enter"></textarea>
      <button v-if="next==='review'" class="mini copy-reply" :aria-label="tr('複製回覆','Copy reply')" :title="tr('複製回覆','Copy reply')" @click="copy"><Check v-if="copied"/><Copy v-else/></button>
      <button v-if="draft.text" class="mini discard" :aria-label="tr('清除草稿','Clear draft')" :title="tr('清除草稿','Clear draft')" @click="confirming=!confirming"><Trash2/></button>
      <button v-if="!contact" class="mini ai" :title="tr('整理或擬回覆','Summarize or draft')" :aria-label="tr('整理或擬回覆','Summarize or draft')" @click="emit('assist')"><Sparkles/></button>
    </div>
    <div v-if="confirming" class="decision">
      <span>{{tr('清除這一份草稿？','Clear this draft?')}}</span>
      <button @click="confirming=false">{{tr('取消','Cancel')}}</button>
      <button class="remove" :disabled="reviewing" @click="discard">{{tr('清除','Clear')}}</button>
    </div>
    <div v-else class="reply-meta">
      <span role="status" :class="{problem:!!error}"><ShieldCheck v-if="!error"/>{{status}}</span>
      <small v-if="draft.text.length>maxReply-160">{{draft.text.length}}/{{maxReply}}</small>
      <button v-if="draft.error" class="retry" @click="book.retry(draft)">{{draft.other?tr('保留這份','Keep this text'):tr('重試','Retry')}}</button>
      <button v-if="draft.other" class="adopt" @click="book.adopt(draft)">{{tr('改用已存的','Use the saved one')}}</button>
      <small v-if="canReview">{{tr('可能已讀','May mark as read')}}</small>
      <small v-else-if="next&&official&&!error">{{barred}}</small>
      <button v-if="next" class="next-step" :disabled="blocked||wanted" :title="tr('Enter 執行，Shift+Enter 換行','Enter to continue, Shift+Enter for a new line')" @click="go">
        <template v-if="next==='review'">{{tr('到 '+site+' 確認並送出','Check and send in '+site)}}<ArrowUp/></template>
        <template v-else>{{tr('複製，到 '+site+' 貼上','Copy for '+site)}}<Check v-if="copied"/><Copy v-else/></template>
      </button>
      <button v-else-if="canReview&&!item.sendHeld" class="review-ig" :disabled="!draft.loaded||dirty||!!draft.pending||!!draft.error" @click="book.review(draft)">
        {{tr('在 Hub 開啟 '+site,'Open '+site+' in Hub')}}<ArrowUpRight/>
      </button>
    </div>
  </div>
</template>

<style scoped>
.reply-panel{flex:none;min-width:0;padding:10px var(--space) 9px;background:var(--paper);border-top:1px solid var(--line);color:var(--ink)}
.reply-panel button,.reply-field,.reply-meta,.decision,.reply-context,.reply-meta span{display:flex;align-items:center;gap:6px}
.reply-panel button{color:var(--blue);font-weight:600;font-size:13px;white-space:nowrap}
.reply-panel button:disabled{opacity:.55}
.reply-panel svg{flex:none;width:16px;height:16px}
.reply-field{align-items:flex-end;gap:1px;padding:5px 6px 5px 14px;background:var(--input);border-radius:19px;border:1px solid transparent}
.reply-field:focus-within{border-color:color-mix(in srgb,var(--blue) 65%,var(--line))}
.reply-field textarea{margin:0;min-width:0;height:34px;min-height:34px;max-height:128px;flex:1;line-height:22px;color:var(--ink);background:none;resize:none;outline:0;border:0;box-shadow:none;padding:6px 4px 6px 0;font-size:15px;overflow-wrap:anywhere}
.reply-panel .mini{width:34px;height:34px;flex:none;justify-content:center;border-radius:50%}
.reply-panel .mini:hover{background:var(--hover)}
.reply-panel .discard,.reply-context .mini{color:var(--muted)}
.reply-context{border-left:3px solid var(--blue);padding-left:10px;margin:0 4px 8px}
.reply-context .reply-reference{justify-content:flex-start;flex:1;min-width:0;text-align:left;color:var(--muted);font-weight:400}
.reply-meta,.decision{flex-wrap:wrap;min-height:31px;margin:5px 4px 0;color:var(--muted);font-size:12px}
.reply-meta span,.decision span{margin-right:auto}
.reply-meta small{font-size:11px}
.reply-meta svg{width:14px;height:14px}
.reply-panel .review-ig,.decision button{background:var(--light);padding:5px 10px;border-radius:9px}
.reply-panel .next-step{background:var(--action);color:#fff;padding:6px 13px;border-radius:9px}
.reply-panel .next-step:not(:disabled):hover{filter:brightness(1.1)}
.reply-panel .remove,.reply-panel .problem{color:var(--red,#cb5454)}
.hold-note{font-size:13px;line-height:1.5;padding:8px 10px;border-radius:12px;background:var(--input);margin-bottom:8px;color:var(--muted)}
.hold-note .decision{margin:0}
.hold-note time{font-size:12px}
.hold-note p{margin:3px 0 5px;color:var(--ink);overflow-wrap:anywhere;white-space:pre-wrap;max-height:76px;overflow:auto;font-size:15px}
.hold-note span+.decision{justify-content:flex-end;margin-top:6px}
.hold-note span+.decision button:first-child{color:var(--muted);margin-right:auto;background:none}
@media(max-width:520px){.reply-panel{padding:8px 10px}.reply-field{padding-left:11px}.reply-panel .mini{width:31px}.reply-meta{gap:4px}.reply-meta span{font-size:11px}}
</style>
