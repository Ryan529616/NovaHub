<script setup>
import {computed,ref,nextTick} from 'vue'
import {ArrowUp,ArrowDown,Trash2,Plus,Pin} from 'lucide-vue-next'
import {assign} from './organize'
import RoomIcon from './RoomIcon.vue'
const props=defineProps({layout:Object,rooms:Array})
const emit=defineEmits(['save','cancel'])
const edit=ref(JSON.parse(JSON.stringify(props.layout)))
const labels=ref([])
const invalid=computed(()=>{
  const names=edit.value.sections.map(s=>s.name.trim().toLowerCase())
  return names.some(n=>!n)||new Set(names).size!==names.length
})
function change(i,delta){
  const list=edit.value.sections
  list.splice(i+delta,0,...list.splice(i,1))
}
async function add(){
  const id=crypto.randomUUID()
  edit.value.sections.push({id,name:''})
  await nextTick();labels.value.find(el=>el.dataset.id===id)?.focus()
}
function drop(id){
  const d=edit.value
  if(d.sections.length<2)return
  const affected=props.rooms.filter(r=>assign(d,r)===id)
  d.sections=d.sections.filter(s=>s.id!==id)
  for(const r of affected)d.map[r.id]=d.sections[0].id
  for(const k of Object.keys(d.map))if(d.map[k]===id)delete d.map[k]
  d.collapsed=d.collapsed.filter(x=>x!==id)
}
function pin(id){
  const pins=edit.value.pins
  edit.value.pins=pins.includes(id)?pins.filter(x=>x!==id):[...pins,id]
}
function save(){
  if(invalid.value)return
  for(const s of edit.value.sections)s.name=s.name.trim()
  emit('save',edit.value)
}
</script>
<template>
<form @submit.prevent="save">
  <div class="title-line"><b>分類</b><button class="flat" type="button" @click="add"><Plus/>新增分類</button></div>
  <div v-for="(s,i) in edit.sections" :key="s.id" class="org-row">
    <input ref="labels" :data-id="s.id" v-model="s.name" placeholder="輸入分類名稱" :aria-label="'分類名稱 '+(i+1)" maxlength="24">
    <button type="button" class="icon" :title="'上移 '+s.name" :disabled="i===0" @click="change(i,-1)"><ArrowUp/></button>
    <button type="button" class="icon" :title="'下移 '+s.name" :disabled="i===edit.sections.length-1" @click="change(i,1)"><ArrowDown/></button>
    <button type="button" class="icon" :title="'移除分類 '+s.name" :disabled="edit.sections.length===1" @click="drop(s.id)"><Trash2/></button>
  </div>
  <small v-if="invalid" role="alert">分類要有名稱，而且不能重複。</small>
  <small v-else>移除分類時，裡面的聊天室會移到第一個分類。</small>
  <div class="title-line"><b>聊天室</b></div>
  <div class="org-row" v-for="r in rooms" :key="r.id">
    <RoomIcon :room="r"/>
    <span class="crop" :title="r.name">{{r.name}}</span>
    <select :value="assign(edit,r)" :aria-label="r.name+' 所屬分類'" @change="edit.map[r.id]=$event.target.value">
      <option v-for="s in edit.sections" :key="s.id" :value="s.id">{{s.name||'未命名'}}</option>
    </select>
    <button class="icon" type="button" :title="'置頂 '+r.name" :aria-pressed="edit.pins.includes(r.id)" @click="pin(r.id)"><Pin/></button>
  </div>
  <div class="actions"><button class="flat" type="button" @click="emit('cancel')">取消</button><span class="push"></span><button class="primary" :disabled="invalid">儲存</button></div>
</form>
</template>
<style scoped>
.title-line,.org-row{display:flex;align-items:center;gap:6px;font-size:14px}.title-line{justify-content:space-between;margin:16px 0 8px}
.org-row{min-height:46px}.org-row .crop{flex:1}.org-row .room-icon{--size:28px;margin-right:4px}
.org-row input:not([type=checkbox]){min-width:0;margin:3px 0;padding:7px 10px}
.org-row .icon{width:29px;height:32px}.org-row svg{width:16px}
.org-row .icon[aria-pressed=true]{background:var(--light);color:var(--blue)}
.org-row select{width:36%}
form>small{margin-top:8px}form>p{font-size:12px}
</style>
