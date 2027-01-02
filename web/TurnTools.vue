<script setup>
import {computed,ref,watch} from 'vue'
import {tr} from './language'
import {groupTitles,toolGroups} from './toolGroups'
import {ChevronDown,Globe,BookOpen,Link2,SlidersHorizontal,Wrench} from 'lucide-vue-next'
const props=defineProps({members:Array,targets:Array,tools:Object,capabilities:Object,guest:Boolean,busy:Boolean,compact:Boolean,expanded:Boolean})
const emit=defineEmits(['mention'])
const requests=defineModel({type:Object,required:true})
const online={search:[Globe,'搜尋詞，例如 Fourier transform examples'],page:[Link2,'https://… 公開文字網頁'],papers:[BookOpen,'論文標題、作者或研究主題'],openai_docs:[BookOpen,'OpenAI 開發文件關鍵字']}
const open=ref(false),chosen=ref('')
watch(()=>props.expanded,expanded=>{if(!expanded)open.value=false})
const available=computed(()=>props.members.filter(a=>props.targets.includes(a.id)))
const agent=computed(()=>available.value.find(a=>a.id===chosen.value)||available.value[0])
const active=computed(()=>requests.value[agent.value?.id]||{})
const choices=computed(()=>Object.fromEntries(Object.entries(online).filter(([k])=>agent.value?.allowed.includes(k))))
const extra=computed(()=>toolGroups(agent.value?.allowed?.filter(k=>!online[k]&&!agent.value.granted.includes(k)),props.capabilities,props.tools))
const named=computed(()=>groupTitles(selected.value,props.capabilities,props.tools))
const selected=computed(()=>Object.keys(active.value))
const needs=computed(()=>selected.value.some(k=>!agent.value.granted.includes(k)))
watch(()=>agent.value?.id,(id,old)=>{if(old&&id!==old)requests.value={}},{flush:'sync'})
watch(()=>Object.keys(requests.value).length,n=>{if(!n)open.value=false})
function change(k,v){
  const next={...active.value}
  for(const x of [k].flat()){next[x]=v;if(v===false)delete next[x]}
  requests.value=Object.keys(next).length?{[agent.value.id]:next}:{}
}
</script>
<template>
  <div v-if="members.length" class="turn-tools" :class="{compact}">
    <button v-if="compact" type="button" class="opener" :class="{picked:selected.length}" :aria-expanded="open" :disabled="busy" :title="selected.length?agent?.name+'：'+named:tr('指定這題要用的工具','Choose tools for this message')" @click="open=!open"><Wrench/>{{tr('工具','Tools')}}{{selected.length?' · '+selected.length:''}}</button>
    <button v-else type="button" class="switch" :class="{picked:selected.length}" :aria-expanded="open" :disabled="busy" @click="open=!open">
      <SlidersHorizontal/>指定工具 <span v-if="selected.length">{{agent?.name}}：{{named}}</span><ChevronDown/>
    </button>
    <span v-if="guest&&needs" class="status">需要聊天室主人同意</span>
    <section v-if="open" class="tool-panel">
      <template v-if="!agent">
        <small>先選要問誰。不指定工具時，Agent 會自己挑。</small>
        <div class="choices"><button v-for="a in members" :key="a.id" @click="emit('mention',a)">@{{a.name}}</button></div>
      </template>
      <template v-else>
        <div class="line"><b>{{agent.name}} 這題要用</b>
          <select v-if="available.length>1" :value="agent.id" @change="chosen=$event.target.value" aria-label="要指定工具的 Agent">
            <option v-for="a in available" :key="a.id" :value="a.id">{{a.name}}</option>
          </select>
          <button class="reset" :disabled="busy" @click="requests={};open=false">清除</button>
        </div>
        <div class="choices">
          <button v-for="(entry,k) in choices" :key="k" :disabled="busy" :aria-pressed="k in active" @click="change(k,k in active?false:'')">
            <component :is="entry[0]"/>{{tools[k]}}<em v-if="guest&&!agent.granted.includes(k)">申請</em>
          </button>
        </div>
        <template v-for="(entry,k) in choices" :key="k">
          <label v-if="k in active">{{tools[k]}}
            <input :value="active[k]" :disabled="busy" :placeholder="entry[1]" :maxlength="k==='page'?1600:180" :aria-label="tools[k]" @input="change(k,$event.target.value)"/>
          </label>
        </template>
        <div v-if="extra.length" class="more"><small>{{guest?'申請單次使用':'只開放這一題'}}</small>
          <div class="choices"><button v-for="g in extra" :key="g.id" :disabled="busy" :aria-pressed="g.keys.every(k=>k in active)" @click="change(g.keys,!g.keys.every(k=>k in active))">{{g.title}}</button></div>
        </div>
        <small v-if="Object.keys(choices).some(k=>k in active)">查詢詞和網址會送到公開網站，別填私密內容。</small>
      </template>
    </section>
  </div>
</template>
<style scoped>
.turn-tools{max-width:var(--max);margin:0 auto 6px;color:var(--muted);font-size:12px;line-height:1.55}
.switch,.choices button,.line{display:inline-flex;align-items:center;gap:6px;flex-wrap:wrap}
.switch,.choices button{padding:5px 10px;border:1px solid var(--border);border-radius:14px;color:var(--ink);background:var(--paper);font-size:12px}
.switch:hover,.switch.picked,.choices button[aria-pressed=true]{color:var(--action);background:var(--halo);border-color:var(--focus)}
.switch span{color:var(--safe)}.switch[aria-expanded=true] svg:last-child{transform:rotate(180deg)}
.status{margin-left:8px}.turn-tools svg{width:14px;height:14px}
.compact{margin:0;flex:none}.opener{width:39px;height:39px;margin-bottom:3px;border-radius:50%;color:var(--muted)}.opener:hover,.opener.picked,.opener[aria-expanded=true]{color:var(--blue);background:var(--light)}.turn-tools .opener svg{width:20px;height:20px}
.compact .tool-panel{position:absolute;z-index:4;left:0;bottom:calc(100% + 10px);width:min(420px,100%);margin:0;max-height:44dvh;box-shadow:0 6px 28px #14163420}
.tool-panel{margin-top:6px;border:1px solid var(--border);border-radius:15px;background:var(--paper);padding:12px;max-height:32dvh;overflow:auto}
.line{display:flex;color:var(--ink)}.reset{margin-left:auto;color:var(--action);font-size:12px}.choices{display:flex;flex-wrap:wrap;justify-content:flex-start;gap:6px;margin:7px 0}
em{font-size:10px;font-style:normal;color:var(--muted)}
label{display:block;margin-bottom:6px}input,select{border-radius:8px;background:var(--input);border:1px solid var(--border);padding:7px;color:var(--ink)}
input{width:100%;font-size:14px}small{font-size:12px}.more{border-top:1px solid var(--border);margin-top:10px;padding-top:8px}
@media(max-width:550px){.opener{width:34px}}
@media(max-width:620px){input{font-size:16px}.tool-panel{padding:9px}.choices button{min-height:34px}}
</style>
