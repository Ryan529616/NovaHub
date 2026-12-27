<script setup>
import {ref,computed,watch} from 'vue'
import {ChevronRight} from 'lucide-vue-next'
import Face from './Face.vue'
import OwnTools from './OwnTools.vue'
import {isLocal} from './desktopLayout'
import {toolGroups} from './toolGroups'
const props=defineProps({rooms:Array,current:String,catalog:Object,capabilities:Object,busy:Boolean,queue:Array,api:Function})
const tab=ref('rooms')
const emit=defineEmits(['change','goto'])
const roomsList=computed(()=>props.rooms.filter(r=>r.kind==='group'&&!r.archived))
const picked=ref(props.current),member=ref('')
const room=computed(()=>roomsList.value.find(r=>r.id===picked.value)||roomsList.value.find(r=>r.members.includes('codex'))||roomsList.value[0])
const selected=computed(()=>room.value?.members.includes(member.value)?member.value:room.value?.members[0])
const unit=computed(()=>props.catalog[selected.value])
const local=computed(()=>['codex','claude','neon'].includes(selected.value))
const sites={search:'Bing',papers:'Crossref'}
const options=[['auto','自動'],['ask','先詢問'],['deny','禁止']]
const asks=k=>!!props.capabilities[k]?.asks
const choices=g=>g.keys.every(asks)?[['ask','每次先問'],['deny','禁止']]:options
const one=k=>room.value.blocked?.[selected.value]?.includes(k)?'deny':room.value.policy[selected.value]?.includes(k)?'auto':'ask'
// Tools that ask every time do not keep a server from showing as automatic. A mixed server shows nothing as chosen.
function mode(g){
  const free=g.keys.filter(k=>!asks(k)),seen=new Set((free.length?free:g.keys).map(one))
  return seen.size===1?[...seen][0]:''
}
const groups=computed(()=>toolGroups(unit.value?.allowed,props.capabilities))
const about=g=>g.own?g.keys.map(k=>props.capabilities[k].title.slice(g.title.length+3)+(asks(k)&&!g.keys.every(asks)?'（每次先問）':'')).join('、')
  :props.capabilities[g.id].description+(sites[g.id]?'（'+sites[g.id]+'）':'')
function update(g,setting){
  if(!props.busy&&setting!==mode(g))emit('change',{room:room.value.id,rev:room.value.rev,agent:selected.value,caps:g.keys,setting})
}
watch(picked,()=>member.value='')
</script>
<template>
  <section class="caps">
    <div v-if="queue.length" class="waiting">
      <strong>等你確認</strong>
      <button v-for="q in queue" :key="q.ticket" @click="emit('goto',q)">{{catalog[q.agent]?.name}} 想在「{{roomsList.find(r=>r.id===q.room)?.name}}」使用{{capabilities[q.cap]?.title}}<ChevronRight/></button>
    </div>
    <div class="line tabs">
      <button v-for="[id,name] in [['rooms','聊天室權限'],...(isLocal?[['own','自己接的工具']]:[])]" :key="id" :class="{chosen:tab===id}" :aria-pressed="tab===id" @click="tab=id">{{name}}</button>
    </div>
    <OwnTools v-if="tab==='own'" :api="api"/>
    <template v-else>
    <div v-if="room" class="field">
      <label>聊天室<select :value="room.id" :disabled="busy" @change="picked=$event.target.value">
        <option v-for="r in roomsList" :key="r.id" :value="r.id">{{r.name}}</option>
      </select></label>
      <div class="members" aria-label="選擇 Agent">
        <button v-for="a in room.members" :key="a" :aria-pressed="a===selected" @click="member=a" :disabled="busy"><Face :who="a"/>{{catalog[a].name}}</button>
      </div>
    </div>
    <template v-if="unit">
      <p v-if="!local">這裡只管 Hub 附上的資料，管不到 {{unit.name}} 自己的工具。直接傳送時不會附上資料。</p>
      <div v-for="g in groups" class="cap" :key="g.id">
        <div class="desc">
          <strong>{{g.title}}</strong>
          <div>{{about(g)}}</div>
        </div>
        <div role="group" :aria-label="unit.name+' '+g.title" class="policy">
          <button v-for="[setting,name] in choices(g)" :key="setting" :class="setting" :aria-pressed="mode(g)===setting" :disabled="busy" @click="update(g,setting)">{{!local&&setting==='auto'?'已開放':name}}</button>
        </div>
      </div>
      <p>變更立即生效，{{unit.name}} 在這個聊天室的對話會重新開始，還沒送出的提問會略過。改成禁止時，進行中的回答也會停止。</p>
    </template>
    <p v-else>請先在聊天室加入 Agent。</p>
    </template>
  </section>
</template>
<style scoped>
.caps{font-size:13px;line-height:1.55;color:var(--ink)}
.field label{display:flex;align-items:center;gap:12px;font-weight:600}
.field select{flex:1;min-width:0;padding:8px 12px;border-radius:10px;background:var(--input);color:var(--ink);border:1px solid var(--border)}
.members,.members button,.policy,.waiting button{display:flex;align-items:center;gap:7px}
.members{flex-wrap:wrap;margin-top:10px}.members button{background:var(--input);border-radius:18px;padding:5px 10px 5px 6px;color:var(--muted)}
.members .face{width:21px;height:21px}.members button[aria-pressed=true]{color:var(--blue);box-shadow:inset 0 0 0 1px var(--focus)}
.caps p{color:var(--muted);margin:10px 0;font-size:13px}
.waiting{background:var(--halo);padding:10px 12px;border-radius:10px}
.cap{display:flex;flex-wrap:wrap;align-items:center;gap:6px 12px;justify-content:space-between;padding:10px 0;border-bottom:1px solid var(--border)}
.caps .tabs{margin-bottom:14px}
.desc{flex:1 1 220px;min-width:0}.desc div{color:var(--muted);font-size:12.5px;display:-webkit-box;-webkit-line-clamp:2;-webkit-box-orient:vertical;overflow:hidden;overflow-wrap:anywhere}
.policy{padding:3px;gap:1px;border-radius:10px;background:var(--input)}.policy button{padding:6px 10px;font-size:12px;color:var(--muted);border-radius:8px}
.policy button[aria-pressed=true]{box-shadow:0 1px 4px #1010251a;background:var(--paper);font-weight:600;color:var(--blue)}
.policy .auto[aria-pressed=true]{color:var(--safe)}.policy .deny[aria-pressed=true]{color:#cf5462}
.waiting button{cursor:pointer;color:var(--blue)}
.waiting{margin-bottom:14px}.waiting button{padding:6px 0;text-align:left}
</style>
