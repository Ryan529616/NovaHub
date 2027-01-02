<script setup>
import {computed,nextTick,onUnmounted,ref} from 'vue'
import {ArrowUp,ArrowDown,ChevronRight,Ellipsis,RotateCcw,X} from 'lucide-vue-next'
import Face from './Face.vue'
import {defaults,slots,replaceSlot,moveSlot} from './agentSlots'

const props=defineProps({entries:{type:Array,required:true},current:String})
const emit=defineEmits(['choose','feedback'])
const key='agent-hub.quick-agents.v1'
function read(){try{return JSON.parse(localStorage.getItem(key))}catch{return null}}
const preference=ref(read()),editor=ref(null),draft=ref([])
const active=computed(()=>slots(preference.value,props.entries))
const entries=computed(()=>new Map(props.entries.map(e=>[e.id,e])))
const count=a=>a?.room?.notifyUnread??a?.room?.unread??0
const more=computed(()=>props.entries.filter(e=>!active.value.includes(e.id)).reduce((n,a)=>n+count(a),0))
function manage(index){
  draft.value=active.value.slice()
  editor.value.showModal()
  if(Number.isInteger(index))nextTick(()=>editor.value.querySelectorAll('select')[index]?.focus())
}
function choose(entry){
  if(!entry)return
  editor.value?.close()
  emit('choose',entry)
}
function swap(index,value){
  if(entries.value.has(value))draft.value=replaceSlot(draft.value,index,value)
}
function save(){
  keep(draft.value)
  editor.value.close()
}
function keep(order){
  preference.value=slots(order,props.entries)
  try{localStorage.setItem(key,JSON.stringify(preference.value))}
  catch{emit('feedback','無法寫入本機偏好，這次調整只在目前視窗生效。')}
}
// The icon stays under the pointer while the others make room for it.
const rail=ref(null),sort=ref(null)
let press=null,settle=0,skipClick=false
function hold(e,from){
  if(e.button!==0||e.pointerType==='touch'||press||settle||active.value.length<2)return
  const items=[...rail.value.querySelectorAll('[data-quick-agent]')]
  press={id:e.pointerId,el:e.currentTarget,from,y:e.clientY,pitch:items[1].offsetTop-items[0].offsetTop,last:items.length-1}
  skipClick=false
  window.addEventListener('pointermove',follow)
  window.addEventListener('pointerup',release)
  window.addEventListener('pointercancel',release)
  window.addEventListener('keydown',abort,true)
}
function follow(e){
  if(!press||e.pointerId!==press.id)return
  const {from,pitch,last}=press,dy=e.clientY-press.y
  if(!sort.value){
    if(Math.abs(dy)<4)return
    try{press.el.setPointerCapture(press.id)}catch{}
    document.documentElement.classList.add('row-dragging')
  }
  const offset=Math.max(-from*pitch-10,Math.min((last-from)*pitch+10,dy))
  sort.value={from,to:Math.max(0,Math.min(last,Math.round(from+offset/pitch))),offset,pitch}
}
function letGo(){
  window.removeEventListener('pointermove',follow)
  window.removeEventListener('pointerup',release)
  window.removeEventListener('pointercancel',release)
  window.removeEventListener('keydown',abort,true)
  document.documentElement.classList.remove('row-dragging')
  press=null
}
function land(to){
  const {from,pitch}=sort.value,order=active.value
  sort.value={from,to,pitch,offset:(to-from)*pitch,landing:true}
  settle=setTimeout(()=>{
    settle=0;sort.value=null
    if(from!==to)keep(moveSlot(order,from,to))
  },130)
}
function release(e){
  if(!press||e.pointerId!==press.id)return
  const from=press.from
  letGo()
  if(!sort.value)return
  skipClick=true;setTimeout(()=>{skipClick=false})
  land(e.type==='pointercancel'?from:sort.value.to)
}
function abort(e){
  if(e.key!=='Escape'||!press)return
  const from=press.from
  letGo()
  if(!sort.value)return
  e.preventDefault();e.stopPropagation()
  skipClick=true;window.addEventListener('pointerup',()=>setTimeout(()=>{skipClick=false}),{once:true})
  land(from)
}
function pick(id){if(!skipClick&&!settle)choose(entries.value.get(id))}
function nudge(i,by){
  const order=moveSlot(active.value,i,i+by),id=active.value[i]
  if(order===active.value)return
  keep(order)
  nextTick(()=>rail.value.querySelector('[data-quick-agent="'+CSS.escape(id)+'"]')?.focus())
}
function place(i){
  const s=sort.value
  if(!s)return null
  const y=i===s.from?s.offset:s.from<i&&i<=s.to?-s.pitch:s.to<=i&&i<s.from?s.pitch:0
  return {transform:'translateY('+y+'px)'}
}
onUnmounted(()=>{clearTimeout(settle);letGo()})
defineExpose({manage})
</script>
<template>
  <div ref="rail" class="agent-shortcuts" :class="{sorting:sort}" role="group" aria-label="常用 Agent">
    <button v-for="(id,i) in active" :key="id" type="button" :data-quick-agent="id"
      :aria-label="'私訊 '+entries.get(id).name" :title="entries.get(id).name+' · 拖曳排序，右鍵替換'" :style="place(i)"
      :class="{here:current&&current===entries.get(id).room?.id,lifted:sort?.from===i,landing:sort?.landing}" @click="pick(id)" @contextmenu.prevent="press||manage(i)"
      @pointerdown="hold($event,i)" @dragstart.prevent @keydown.alt.up.prevent="nudge(i,-1)" @keydown.alt.down.prevent="nudge(i,1)">
      <Face :who="id"/><b v-if="count(entries.get(id))">{{Math.min(99,count(entries.get(id)))}}</b>
    </button>
    <button type="button" class="edit-shortcuts" title="所有 Agent 與快捷設定" aria-label="編輯 Agent 快捷" @click="manage()">
      <Ellipsis/><b v-if="more">{{Math.min(more,99)}}</b>
    </button>
  </div>
  <Teleport to="body">
    <dialog ref="editor" class="agent-picker" aria-labelledby="agent-picker-title" @keydown.stop @click.self="editor.close()">
      <section>
        <header>
          <h2 id="agent-picker-title">常用 Agent</h2>
          <button title="恢復預設" aria-label="恢復預設快捷" @click="draft=slots(defaults,props.entries)"><RotateCcw/></button>
          <button aria-label="關閉 Agent 快捷設定" @click="editor.close()"><X/></button>
        </header>
        <div class="agent-picks">
          <p>左欄快捷</p>
          <div v-for="(id,i) in draft" :key="i" class="agent-pick">
            <Face :who="id"/>
            <select :aria-label="'第 '+(i+1)+' 個 Agent'" :value="id" @change="swap(i,$event.target.value)">
              <option v-for="a in props.entries" :value="a.id" :key="a.id">{{a.name}}</option>
            </select>
            <button :disabled="i===0" :aria-label="'上移 '+entries.get(id)?.name" @click="swap(i,draft[i-1])"><ArrowUp/></button>
            <button :disabled="i===draft.length-1" :aria-label="'下移 '+entries.get(id)?.name" @click="swap(i,draft[i+1])"><ArrowDown/></button>
          </div>
          <button class="apply-shortcuts" @click="save">儲存快捷</button>
          <p>所有 Agent</p>
          <div class="agent-library">
            <button v-for="a in props.entries" :key="a.id" :title="a.room?'開啟對話':'設定單人聊天室'" @click="choose(a)">
              <Face :who="a.id"/><span>{{a.name}}<small v-if="!a.room">建立對話</small></span>
              <b v-if="count(a)">{{count(a)}}</b><ChevronRight v-else/>
            </button>
          </div>
        </div>
      </section>
    </dialog>
  </Teleport>
</template>
<style scoped>
.agent-shortcuts{display:flex;flex-direction:column;align-items:center;gap:6px;flex:none;min-height:0}
.agent-shortcuts [data-quick-agent]{-webkit-user-select:none;user-select:none}
.sorting [data-quick-agent]{transition:transform .16s cubic-bezier(.2,.7,.3,1)}
.sorting .lifted{z-index:2;transition:none}
.sorting .lifted :deep(.face){box-shadow:0 5px 14px #0008;border-radius:50%}
.sorting .lifted.landing{transition:transform .13s ease-out}
@media(prefers-reduced-motion:reduce){.sorting [data-quick-agent]{transition:none!important}}
.agent-shortcuts .edit-shortcuts{width:40px;height:30px;border-radius:9px}
.agent-picker{padding:0;border:1px solid var(--line);color:var(--ink);background:var(--paper);border-radius:19px;width:min(390px,92vw);max-height:88dvh;overflow:auto;box-shadow:0 18px 80px #11172c35}
.agent-picker::backdrop{background:#10152466;backdrop-filter:blur(4px)}
.agent-picker header{padding:12px 18px;min-height:56px;background:var(--hub-bar);border-bottom:1px solid var(--line);gap:5px}
.agent-picker h2{font-size:17px;margin:0 auto 0 0}
.agent-picker button{display:flex;align-items:center;justify-content:center;min-height:31px;min-width:30px;border-radius:8px}
.agent-picker button:hover{background:var(--hover)}
.agent-picker button:disabled{opacity:.3}
.agent-picker button svg:not(.face){width:16px;height:16px}
.agent-picks{padding:12px 20px 20px}
.agent-picks p{font-size:12px;font-weight:650;color:var(--muted);margin:8px 0}
.agent-pick{display:flex;gap:7px;align-items:center;margin-bottom:8px}
.agent-picker .face{width:32px;height:32px;flex:none}
.agent-pick select{background:var(--paper);color:inherit;flex:1;min-width:0;padding:7px 10px;font:inherit;border:1px solid var(--line);border-radius:8px}
.agent-picker .apply-shortcuts{background:#594ed2;color:white;width:100%;margin:15px 0 20px;font-size:14px;font-weight:600;height:36px}
.agent-picker .apply-shortcuts:hover{filter:brightness(1.1)}
.agent-library{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:3px}
.agent-library button{justify-content:flex-start;padding:8px;gap:9px;text-align:left;font-size:14px;font-weight:600}
.agent-library span{margin-right:auto}
.agent-library small{display:block;color:var(--muted);font-size:11px;font-weight:400}
.agent-library b{font-size:12px;color:var(--blue)}
</style>
