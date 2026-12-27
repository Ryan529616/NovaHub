<script setup>
import {computed,ref} from 'vue'
import {Archive,Trash2,Check,ChevronDown} from 'lucide-vue-next'
import Face from './Face.vue'
import {toolGroups} from './toolGroups'
const props=defineProps({model:Object,catalog:Object,tools:Object,capabilities:Object,blocked:Object,sections:Array,busy:Boolean,models:Object,
  claudeModels:Object,claudeLoading:Boolean,claudeError:String,online:Boolean,templates:Array})
const emit=defineEmits(['use','submit','close','retry','trash'])
const f=props.model
const expanded=ref('')
const capacity=ref(0)
const archiving=ref(false)
const levels=computed(()=>props.models?.[f.model]||[f.effort])
const claudeLevels=computed(()=>props.claudeModels?.[f.claudeModel]?.levels||[...new Set(['default',f.claudeEffort])])
function chooseClaude(e){
  f.claudeModel=e.target.value
  if(!claudeLevels.value.includes(f.claudeEffort))f.claudeEffort='default'
}
function claudeLabel(m){
  if(m==='default')return '預設'
  return m.replace(/^claude-([a-z]+)-(\d+)-(\d+)$/,(_,family,x,y)=>family[0].toUpperCase()+family.slice(1)+' '+x+'.'+y)
}
function choose(){if(!levels.value.includes(f.effort))f.effort=levels.value.includes('medium')?'medium':levels.value[0]}
function toggle(id){
  if(f.policy[id]){delete f.policy[id];if(expanded.value===id)expanded.value=''}
  else{f.policy[id]=[];expanded.value=id}
}
function submit(archive=false){emit('submit',{archive,capacity:archive?0:capacity.value||0})}
const answering=computed(()=>['codex','claude','neon'].filter(a=>f.policy[a])),relayed=computed(()=>['dot','duet','muse'].filter(a=>f.policy[a]))
const list=ids=>ids.map(a=>props.catalog[a].name).join('、')
const order=['codex','claude','neon','dot','duet','muse']
const neonLabels={low:'Low',medium:'Medium',high:'High',xhigh:'XHigh'}
const about={neon:'Gemini 4 Neon',dot:'ChatGPT',duet:'Claude',muse:'Meta'}
const groups=a=>toolGroups(props.catalog[a].allowed.filter(k=>!props.capabilities?.[k]?.asks),props.capabilities,props.tools)
const chosen=a=>toolGroups(f.policy[a],props.capabilities,props.tools).length
const has=(a,g)=>g.keys.every(k=>f.policy[a].includes(k)),barred=(a,g)=>g.keys.some(k=>props.blocked?.[a]?.includes(k))
function pick(a,g){const rest=f.policy[a].filter(k=>!g.keys.includes(k));f.policy[a]=has(a,g)?rest:[...rest,...g.keys]}
function toolName(g,a){return g.id==='images'?(a==='codex'?'圖片辨識':'圖片 OCR'):g.title}
</script>
<template>
<form class="room-editor" @submit.prevent="submit()">
  <p v-if="f.fork" class="callout">會帶入 {{f.fork.ids.length}} 則訊息的文字。</p>
  <div v-if="templates?.length&&!f.room&&!f.fork&&!f.template" class="starts" role="group" aria-label="從範本開始">
    <button type="button" :aria-pressed="!f.from" @click="emit('use',null)">空白</button>
    <button v-for="t in templates" :key="t.id" type="button" :aria-pressed="f.from===t.id" @click="emit('use',t)">{{t.name}}</button>
  </div>
  <div class="fields">
    <label>名稱<input maxlength="36" v-model="f.name" placeholder="週末讀書會" required></label>
    <label v-if="!f.template">分類<select v-model="f.section"><option v-for="s in sections" :key="s.id" :value="s.id">{{s.name}}</option></select></label>
  </div>
  <div class="agents-heading"><b>Agent</b></div>
  <div class="agent-card" v-for="a in order" :key="a" :class="{enabled:!!f.policy[a]}">
    <div class="agent-head">
      <button type="button" class="membership" :aria-pressed="!!f.policy[a]" :aria-label="catalog[a].name+' 成員'" @click="toggle(a)">
        <Face :who="a"/><span>{{catalog[a].name}}<small v-if="about[a]">{{about[a]}}</small></span>
        <i><Check v-if="f.policy[a]"/></i>
      </button>
      <button v-if="f.policy[a]" type="button" class="perm" :title="catalog[a].name+' 權限'" :aria-expanded="expanded===a" @click="expanded=expanded===a?'':a">
        {{f.policy[a].length?chosen(a)+' 項工具':'工具'}}<ChevronDown/>
      </button>
    </div>
    <div v-if="a==='neon'&&f.policy.neon" class="grants fields">
      <label>Neon 推理強度<select v-model="f.neonEffort" :disabled="busy">
        <option v-for="e in catalog.neon.efforts" :key="e" :value="e">{{neonLabels[e]||e}}</option>
      </select></label>
    </div>
    <div v-if="f.policy[a]&&expanded===a" class="grants">
      <div class="grant-list">
        <label v-for="g in groups(a)" :key="g.id" :class="{selected:has(a,g)}">
          <input type="checkbox" :disabled="barred(a,g)" :checked="has(a,g)" :aria-label="catalog[a].name+' '+toolName(g,a)" @change="pick(a,g)">{{toolName(g,a)}}{{barred(a,g)?'（禁止）':''}}
        </label>
      </div>
      <small v-if="['codex','claude','neon'].includes(a)">勾選的可以直接用，其他的會先問你。</small>
      <small v-else>只管 Hub 附上的資料，管不到 {{catalog[a].name}} 自己的工具和記憶。</small>
    </div>
  </div>
  <div v-if="f.policy.codex" class="fields">
    <label>Codex 模型<select v-model="f.model" @change="choose"><option v-for="m in new Set([f.model,...Object.keys(models||{})])" :key="m" :value="m">{{m}}</option></select></label>
    <label>推理強度<select v-model="f.effort"><option v-for="e in levels" :key="e" :value="e">{{e}}</option></select></label>
  </div>
  <section v-if="f.policy.claude" class="claude-choice">
    <div class="fields">
      <label>Claude Code 模型<select :value="f.claudeModel" :disabled="claudeLoading" @change="chooseClaude">
        <option v-for="m in new Set(['default',...Object.keys(claudeModels||{}),f.claudeModel])" :key="m" :value="m">{{claudeLabel(m)}}</option>
      </select></label>
      <label>Claude 推理強度<select v-model="f.claudeEffort" :disabled="claudeLoading">
        <option v-for="e in claudeLevels" :value="e" :key="e">{{e==='default'?'預設':e}}</option>
      </select></label>
    </div>
    <small v-if="claudeLoading" role="status">讀取模型中…</small>
    <small v-else-if="claudeError" role="alert">{{claudeError}} <button type="button" class="flat" @click="emit('retry')">重試</button></small>
    <small v-else-if="f.claudeModel==='default'&&claudeModels?.default">目前是 {{claudeLabel(claudeModels.default.resolved)}}</small>
  </section>
  <label v-if="answering.length" class="role">回答方式
    <textarea v-model="f.role" rows="2" maxlength="600" placeholder="選填，例如：你是英文老師，先指出錯誤，再給改寫。"></textarea>
    <small v-if="relayed.length">只有 {{list(answering)}} 會照做，{{list(relayed)}} 用原本的對話回答。</small>
  </label>
  <label v-if="online&&!f.archived&&!f.template" class="friends">邀請朋友
    <select v-model.number="capacity"><option :value="0">先不邀請</option><option v-for="n in 24" :key="n" :value="n">{{n}} 人</option></select>
  </label>
  <p v-if="f.room">換模型、Agent、工具或回答方式會讓 Agent 重新開始對話，還沒送出的提問可能會略過。聊天紀錄會保留。</p>
  <div class="actions">
    <button type="button" v-if="f.room&&!f.archived" class="flat" :disabled="busy" @click="archiving?submit(true):archiving=true"><Archive/>{{archiving?'確定封存？邀請會失效':'封存'}}</button>
    <button v-if="f.room" type="button" class="icon trash-room" title="刪除聊天室" aria-label="刪除聊天室" :disabled="busy" @click="emit('trash')"><Trash2/></button>
    <span class="push"></span>
    <button type="button" class="flat" @click="emit('close')">取消</button>
    <button class="primary" :disabled="busy||!f.name.trim()">{{f.archived?'還原':f.room||f.template?'儲存':'建立'}}</button>
  </div>
</form>
</template>
<style scoped>
.trash-room{color:#c1364c}
:root[data-theme=dark] .trash-room{color:#ff9caa}
.fields,.agents-heading,.agent-head,.membership,.grant-list,.perm{display:flex;align-items:center;gap:9px}
.agent-card+.fields{margin-top:16px}
.claude-choice{margin-top:14px}.claude-choice small{display:block;margin:5px 0;line-height:1.55}
.fields{align-items:flex-start;gap:12px}
.fields label{min-width:0;flex:1}.fields label:first-child{flex:1.6}.fields select,.fields input{height:42px}
.starts{display:flex;flex-wrap:wrap;gap:7px;margin:0 0 16px}
.starts button{max-width:100%;padding:7px 13px;border-radius:18px;font-size:13px;background:var(--input);color:var(--ink);overflow:hidden;text-overflow:ellipsis;white-space:nowrap}
.starts button[aria-pressed=true]{background:var(--light);color:var(--blue);font-weight:600;box-shadow:inset 0 0 0 1px var(--focus)}
.role{display:block;margin-top:16px}.role textarea{display:block;scroll-margin-bottom:96px;width:100%;margin-top:6px;padding:9px 11px;resize:vertical;font:inherit;font-weight:400;line-height:1.55}.role small{display:block;margin-top:5px;font-weight:400}
.friends{display:block;margin-top:16px}.friends select{height:42px}
.agents-heading{justify-content:space-between;margin:19px 0 10px;font-size:14px}
.agent-card{border-radius:13px;border:1px solid var(--line);margin:6px 0}
.agent-card.enabled{border-color:var(--focus)}
.agent-head{padding:7px 10px}.membership{flex:1;justify-content:flex-start;text-align:left;font-size:14px;font-weight:600}
.membership i{margin-left:auto;display:grid;place-items:center;width:18px;height:18px;border:1px solid var(--border);border-radius:6px}
.membership i svg{width:14px;height:14px}
.enabled i{background:var(--action);color:#fff;border-color:transparent}
.membership :deep(.face){width:31px;height:31px}
.perm{color:var(--blue);font-size:12px;background:var(--light);padding:5px 7px;gap:4px}
.perm svg{width:13px;height:13px}
.grants{padding:1px 12px 12px}.grant-list{flex-wrap:wrap;gap:6px;margin:5px 0 8px}
.grant-list label{display:flex;align-items:center;gap:5px;font-size:12px;cursor:pointer}
.grant-list label{background:var(--input);border-radius:8px;padding:6px 9px}
.grant-list .selected{background:var(--light);color:var(--blue)}
.grant-list input{margin:0}
.room-editor .actions{position:sticky;bottom:-24px;background:var(--paper);padding:12px 0 17px;border-top:1px solid var(--line);z-index:1}
@media(max-width:735px){.room-editor .actions{bottom:-19px}.fields label:first-child{flex:1.3}.fields{gap:7px}.membership small{font-size:11px}}
</style>
