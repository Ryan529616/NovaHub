<script setup>
import {computed,ref,watch} from 'vue'
import Face from './Face.vue'
const props=defineProps({people:Array,agents:Array,selected:String,rev:Number,saved:String,busy:Boolean})
const emit=defineEmits(['save','invite','room','change'])
const names={codex:'Codex',claude:'Claude Code',neon:'Neon',muse:'Muse',dot:'Dot',duet:'Duet'}
const modes={ask:'先問我',auto:'直接回答',deny:'禁止'}
const user=ref(''),nick=ref(''),rights=ref({}),at=ref(0)
const active=computed(()=>props.people.find(v=>v.id===user.value))
function choose(id){
  emit('change')
  user.value=id
  nick.value=active.value?.nickname||''
  rights.value=Object.fromEntries(Object.entries(active.value?.grants||{}).filter(([a])=>props.agents.includes(a)))
  at.value=props.rev
}
choose(props.people.find(v=>v.id===props.selected)?.id||props.people[0]?.id||'')
watch(()=>props.saved,s=>{if(s===user.value)at.value=props.rev})
watch(()=>props.people.map(p=>p.id).join(','),()=>{if(!active.value)choose(props.people[0]?.id||'')})
function save(){
  if(!active.value||at.value!==props.rev)return
  emit('save',{id:user.value,nickname:nick.value.trim(),grants:{...rights.value},rev:at.value})
}
</script>
<template>
  <div v-if="!active"><p>有朋友加入後，才能設定他們可以 @ 誰。</p>
    <button class="primary" @click="emit('invite')">邀請朋友</button></div>
  <form v-else @submit.prevent="save" class="access-form">
    <label>朋友
      <select :value="user" @change="choose($event.target.value)" :disabled="busy">
        <option v-for="p in people" :key="p.id" :value="p.id">{{p.nickname?p.nickname+'（'+p.name+'）':p.name}}</option>
      </select>
    </label>
    <button v-if="!agents.length" type="button" class="flat" @click="emit('room')">先加入 Agent</button>
    <div v-for="a in agents" :key="a" class="access-row">
      <div><Face :who="a"/><strong>@{{a==='claude'?'Claude':names[a]}}</strong></div>
      <div role="group" :aria-label="names[a]+' 提問權限'" class="access-options">
        <button v-for="m in (['codex','claude','neon'].includes(a)?['ask','auto','deny']:['ask','deny'])"
          :key="m" type="button" :aria-pressed="(rights[a]||(['codex','claude','neon'].includes(a)?'auto':'ask'))===m" :disabled="busy"
          :class="m" @click="rights[a]=m;emit('change')">{{modes[m]}}</button>
      </div>
    </div>
    <p v-if="agents.length">直接回答會用你的額度，要用沒開放的工具時還是會先問你。改成禁止會略過還在等你確認的提問。</p>
    <label>暱稱<input v-model="nick" @input="emit('change')" :disabled="busy" maxlength="36" placeholder="只有你看得到"></label>
    <div v-if="rev!==at" role="alert">聊天室設定剛剛變更過。<button type="button" class="flat" @click="choose(user)">重新載入</button></div>
    <div class="actions">
      <span v-if="saved===user" role="status" class="saved">已儲存</span><span class="push"></span>
      <button class="primary" :disabled="busy||rev!==at">儲存</button>
    </div>
  </form>
</template>
<style scoped>
.access-row{padding:12px 0;border-top:1px solid var(--line);display:flex;align-items:center;justify-content:space-between;gap:10px;flex-wrap:wrap}
.access-row>div{display:flex;gap:7px;align-items:center}.access-row .face{width:26px;height:26px}.access-row strong{font-size:14px}
.access-row .access-options{padding:4px;gap:3px;border-radius:11px;background:var(--side);border:1px solid var(--line)}
.access-options button{padding:7px 10px;color:var(--muted);font-size:13px;white-space:nowrap;border-radius:7px}
.access-options button[aria-pressed=true]{background:var(--light);color:var(--blue);font-weight:650}
.access-options .auto[aria-pressed=true],.saved{color:var(--safe);background:var(--safe-bg)}
.access-options .deny[aria-pressed=true]{background:#fce4df;color:#922b17}
.saved{padding:4px 9px;font-size:13px;border-radius:7px}
@media(max-width:510px){.access-options{width:100%}.access-options button{flex:1;padding:8px 3px}}
</style>
