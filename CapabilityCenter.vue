<script setup>
import {ref,computed,watch} from 'vue'
import {ChevronRight} from 'lucide-vue-next'
import Face from './Face.vue'
const props=defineProps({rooms:Array,current:String,catalog:Object,capabilities:Object,busy:Boolean,queue:Array})
const emit=defineEmits(['change','goto'])
const roomsList=computed(()=>props.rooms.filter(r=>r.kind==='group'&&!r.archived))
const picked=ref(props.current),member=ref('')
const room=computed(()=>roomsList.value.find(r=>r.id===picked.value)||roomsList.value.find(r=>r.members.includes('codex'))||roomsList.value[0])
const selected=computed(()=>room.value?.members.includes(member.value)?member.value:room.value?.members[0])
const unit=computed(()=>props.catalog[selected.value])
const local=computed(()=>['codex','claude','neon'].includes(selected.value))
const sites={search:'Bing',papers:'Crossref'}
const options=[['auto','自動'],['ask','先詢問'],['deny','禁止']]
const mode=k=>room.value.blocked?.[selected.value]?.includes(k)?'deny':room.value.policy[selected.value]?.includes(k)?'auto':'ask'
function update(cap,setting){
  if(!props.busy&&setting!==mode(cap))emit('change',{room:room.value.id,rev:room.value.rev,agent:selected.value,cap,setting})
}
watch(picked,()=>member.value='')
</script>
<template>
  <section class="caps">
    <div v-if="queue.length" class="waiting">
      <strong>等你確認</strong>
      <button v-for="q in queue" :key="q.ticket" @click="emit('goto',q)">{{catalog[q.agent]?.name}} 想在「{{roomsList.find(r=>r.id===q.room)?.name}}」使用{{capabilities[q.cap]?.title}}<ChevronRight/></button>
    </div>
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
      <div v-for="k in unit.allowed" class="cap" :key="k">
        <div class="desc">
          <strong>{{capabilities[k].title}}</strong>
          <div>{{capabilities[k].description}}{{sites[k]?'（'+sites[k]+'）':''}}</div>
        </div>
        <div role="group" :aria-label="unit.name+' '+capabilities[k].title" class="policy">
          <button v-for="[setting,name] in options" :key="setting" :class="setting" :aria-pressed="mode(k)===setting" :disabled="busy" @click="update(k,setting)">{{!local&&setting==='auto'?'已開放':name}}</button>
        </div>
      </div>
      <p>變更立即生效，{{unit.name}} 在這個聊天室的對話會重新開始，還沒送出的提問會略過。改成禁止時，進行中的回答也會停止。</p>
    </template>
    <p v-else>請先在聊天室加入 Agent。</p>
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
.desc div{color:var(--muted);font-size:12.5px}
.policy{padding:3px;gap:1px;border-radius:10px;background:var(--input)}.policy button{padding:6px 10px;font-size:12px;color:var(--muted);border-radius:8px}
.policy button[aria-pressed=true]{box-shadow:0 1px 4px #1010251a;background:var(--paper);font-weight:600;color:var(--blue)}
.policy .auto[aria-pressed=true]{color:var(--safe)}.policy .deny[aria-pressed=true]{color:#cf5462}
.waiting button{cursor:pointer;color:var(--blue)}
.waiting{margin-bottom:14px}.waiting button{padding:6px 0;text-align:left}
</style>
