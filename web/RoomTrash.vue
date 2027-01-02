<script setup>
import {computed,nextTick,onMounted,ref,watch} from 'vue'
import {RotateCcw,Search,Trash2,X} from 'lucide-vue-next'

const props=defineProps({rooms:Array,trash:Array,entry:Object,busy:Boolean})
const emit=defineEmits(['run','close','clear'])
const bin=ref(props.entry.bin),filter=ref(''),chosen=ref([]),confirm=ref(props.entry.room?[props.entry.room]:[])
const focusTarget=ref(null)
const groups=computed(()=>props.rooms.filter(r=>r.kind==='group'))
const list=computed(()=>bin.value?props.trash:groups.value)
const visible=computed(()=>list.value.filter(r=>r.name.toLocaleLowerCase().includes(filter.value.trim().toLocaleLowerCase())))
const picked=computed(()=>list.value.filter(r=>chosen.value.includes(r.id)))
const checked=computed(()=>visible.value.length>0&&visible.value.every(r=>chosen.value.includes(r.id)))
const sum=k=>confirm.value.reduce((n,r)=>n+(r[k]||0),0)
const members=computed(()=>confirm.value.reduce((n,r)=>n+(r.visitors||[]).filter(x=>x.phase==='joined').length,0))
const stale=computed(()=>confirm.value.some(r=>!list.value.some(v=>v.id===r.id&&v.rev===r.rev&&v.messageCount===r.messageCount&&v.fileCount===r.fileCount&&v.lastSeq===r.lastSeq)))
const heading=computed(()=>confirm.value.length?(bin.value?'永久刪除聊天室？':'移到垃圾桶？'):(bin.value?'垃圾桶':'批次刪除聊天室'))
const date=ts=>new Date(ts).toLocaleString('zh-TW',{month:'numeric',day:'numeric',hour:'2-digit',minute:'2-digit',hour12:false})
const brief=r=>r.messageCount+' 則訊息'+(r.fileCount?'、'+r.fileCount+' 個附件':'')
function label(r){
  const duplicate=list.value.some(x=>x.id!==r.id&&x.name===r.name)
  return duplicate?r.name+'（'+(r.latest?date(r.latest)+'，':'')+'#'+r.id.slice(-6)+'）':r.name
}
function back(){
  if(props.busy)return
  if(!confirm.value.length||props.entry.room)emit('close')
  else{confirm.value=[];emit('clear')}
}
function selectAll(){
  const ids=visible.value.map(r=>r.id)
  chosen.value=checked.value?chosen.value.filter(k=>!ids.includes(k)):[...new Set([...chosen.value,...ids])]
}
function switchView(){
  bin.value=!bin.value;filter.value='';chosen.value=[];emit('clear')
}
function submit(){
  if(props.busy||stale.value||!confirm.value.length)return
  emit('run',bin.value?'purgeRoom':'trashRooms',confirm.value)
}
function focusSafe(){
  nextTick(()=>{
    const el=focusTarget.value
    if(el?.tagName==='INPUT'&&window.matchMedia('(pointer:coarse), (max-width:735px)').matches){
      el.closest('.dialog')?.querySelector('.dialog-head button')?.focus({preventScroll:true})
    }else el?.focus({preventScroll:true})
  })
}
onMounted(focusSafe)
watch(heading,focusSafe)
defineExpose({back})
</script>
<template>
 <section class="dialog disposal" role="dialog" aria-modal="true" aria-labelledby="trash-title">
  <div class="dialog-head">
   <h2 id="trash-title"><Trash2/>{{heading}}</h2>
   <button class="icon" title="關閉" aria-label="關閉視窗" :disabled="busy" @click="emit('close')"><X/></button>
  </div>
  <template v-if="confirm.length">
   <div class="selection">
    <div v-for="r in confirm" :key="r.id" class="summary">
      <div><strong>{{label(r)}}</strong> <small v-if="r.archived||r.wasArchived">已封存</small></div>
      <span>{{brief(r)}}</span>
    </div>
   </div>
   <p v-if="confirm.length>1" class="total">共 {{confirm.length}} 個聊天室，{{sum('messageCount')}} 則訊息、{{sum('fileCount')}} 個附件</p>
   <p v-if="bin" class="warning"><b>刪除後無法復原。</b>訊息、附件、成員和設定都會清除。</p>
   <template v-else>
     <p>隨時可以從垃圾桶還原。<b v-if="members">{{members}} 位在場的朋友會離開。</b>邀請和還在等你確認的提問會失效，Agent 的對話會結束。</p>
   </template>
   <div v-if="stale" class="warn" role="alert">聊天室剛剛有變更，請返回再確認一次。</div>
   <slot/>
   <div class="actions">
    <button ref="focusTarget" class="flat" :disabled="busy" @click="back">{{entry.room?'取消':'返回'}}</button>
    <span class="push"/>
    <button class="danger" :disabled="busy||stale" @click="submit"><Trash2/>{{busy?'處理中…':bin?'永久刪除':'移到垃圾桶'}}</button>
   </div>
  </template>
  <template v-else>
   <div class="bar"><span>{{bin?'還原後要重新邀請朋友。':''}}</span>
     <button class="text" @click="switchView" :disabled="busy">{{bin?'批次刪除':'垃圾桶（'+trash.length+'）'}}</button>
   </div>
   <div v-if="list.length" class="find"><Search/><input ref="focusTarget" aria-label="篩選聊天室" placeholder="搜尋聊天室名稱" v-model="filter" :disabled="busy"></div>
   <div class="bar" v-if="visible.length">
    <button class="text" :disabled="busy" @click="selectAll">{{checked?'取消全選':'全選'}}</button>
    <span v-if="picked.length">已選 {{picked.length}} 個</span>
   </div>
   <div class="list" v-if="visible.length">
    <div v-for="r in visible" :key="r.id" class="item" :class="{selected:chosen.includes(r.id)}">
      <label>
        <input type="checkbox" v-model="chosen" :disabled="busy" :value="r.id" :aria-label="'選取 '+r.name">
        <span class="detail"><strong>{{label(r)}}</strong>
          <small>{{r.archived||r.wasArchived?'已封存，':''}}{{brief(r)}}</small>
          <small v-if="bin" class="date">{{date(r.deletedAt)}} 刪除</small>
        </span>
      </label>
      <template v-if="bin">
        <button class="bin-action restore" :disabled="busy" :aria-label="'還原 '+r.name" title="還原" @click="emit('run','restoreRooms',[r])"><RotateCcw/>還原</button>
        <button class="bin-action destroy" :disabled="busy" :aria-label="'永久刪除 '+r.name" title="永久刪除" @click="confirm=[r]"><Trash2/>永久刪除</button>
      </template>
    </div>
   </div>
   <p v-else class="blank">{{filter?'沒有符合的聊天室':bin?'垃圾桶是空的':'沒有可以刪除的聊天室'}}</p>
   <slot/>
   <div class="actions">
    <button class="flat" :disabled="busy" @click="back">關閉</button>
    <span class="push"/>
    <button v-if="bin" class="primary" :disabled="busy||!picked.length" @click="emit('run','restoreRooms',picked)"><RotateCcw/>還原</button>
    <button v-else class="danger" :disabled="busy||!picked.length" @click="confirm=picked"><Trash2/>刪除</button>
   </div>
  </template>
 </section>
</template>
<style scoped>
.disposal{--danger:#b42339;max-width:100%;width:min(495px,100%);overscroll-behavior:contain}
:root[data-theme=dark] .disposal{--danger:#ff9caa}
h2,.summary,.bar,.item,.find,.item label{display:flex;align-items:center;gap:10px}
h2 svg{color:var(--muted)}.dialog-head{margin-bottom:14px}
.bar,.summary span,small{font-size:12.5px;color:var(--muted)}
.bar,.summary{justify-content:space-between}.summary{flex-wrap:wrap;gap:3px 10px;padding:9px 12px}
.summary strong,.detail strong{overflow-wrap:anywhere;color:var(--ink);font-size:14px}.detail strong,.date{display:block}
.selection,.list{overflow:auto;overscroll-behavior:contain;max-height:39dvh;scrollbar-width:thin}
.selection,.warning{background:var(--input);border-radius:12px}.selection{max-height:26dvh}
.disposal .warning{padding:12px 14px;font-size:13px;line-height:1.7}
.disposal .warning{color:var(--danger);background:color-mix(in srgb,var(--danger) 9%,var(--paper))}
.disposal .actions{padding-top:14px}.actions button,.item button,.text{min-height:39px}
.danger{padding:9px 14px;background:#b42339;color:white;font-weight:600;font-size:14px}
.danger:hover:not(:disabled){background:#951b2e}
.text,.restore{color:var(--blue);font-size:13px;font-weight:600;flex-shrink:0}.destroy{color:var(--danger)}
.find{position:relative;color:var(--muted);margin:8px 0}
.find svg{position:absolute;left:13px;width:16px}
.disposal .find input:not([type=checkbox]){margin:0;padding:10px 10px 10px 38px;background:var(--input);border-color:var(--border);color:var(--ink);font-size:16px}
.item{border-radius:11px;gap:3px;padding:0 6px}.item:hover{background:var(--hover)}.item.selected{background:var(--light)}
.item label{flex:1;min-width:0;cursor:pointer;padding:10px 4px;gap:12px}.item input{width:17px;height:17px;flex:none}
.detail{min-width:0;line-height:1.55}.bin-action{display:inline-flex;flex-direction:column;align-items:center;justify-content:center;gap:2px;flex:none;font-size:11px;min-width:45px;padding:6px 4px}
.bin-action:hover{background:var(--paper)}.bin-action svg{width:17px;height:17px}.blank{text-align:center;padding:26px 0}
@media(max-width:540px){.disposal{padding:16px}.item{padding:0}.item button{height:48px}.item label{gap:8px}.bar{gap:6px}}
</style>
