<script setup>
import {ref} from 'vue'
import {Link2,UserPlus} from 'lucide-vue-next'
const props=defineProps({people:Array,groups:Array,agents:Array,links:Object,busy:Boolean,online:Boolean})
const emit=defineEmits(['add','remove','revoke','permissions'])
const minutes=ref(10),hours=ref(4),capacity=ref(1),copied=ref(''),failed=ref(false)
const labels={neon:'Neon',codex:'Codex',claude:'Claude Code',dot:'Dot',duet:'Duet',muse:'Muse'}
const stamp=t=>new Date(t).toLocaleString('zh-TW',{month:'numeric',day:'numeric',hour:'2-digit',minute:'2-digit',hour12:false})
function summary(v){
  const mode=a=>v.grants?.[a]||(['codex','claude','neon'].includes(a)?'auto':'ask')
  return [['auto','可以直接問 '],['ask','先問你才能問 '],['deny','不能問 ']].map(([k,text])=>{
    const list=props.agents.filter(a=>mode(a)===k).map(a=>labels[a])
    return list.length?text+list.join('、'):''
  }).filter(Boolean).join('；')
}
async function copy(v){
  try{await navigator.clipboard.writeText(props.links[v.id]);copied.value=v.id;failed.value=false}
  catch{failed.value=true}
}
</script>
<template>
  <div class="invite-options"><label>連結有效<select v-model.number="minutes"><option v-for="n in [10,30,60,1440]" :value="n">{{n<60?n+' 分鐘':n/60+' 小時'}}</option></select></label>
    <label>加入後可以待<select v-model.number="hours"><option v-for="n in [1,4,8,24]" :value="n">{{n}} 小時</option></select></label>
    <label>人數上限<input type="number" min="1" max="24" required v-model.number="capacity"></label></div>
  <button class="primary create" :disabled="busy||!(capacity>=1&&capacity<=24)" @click="emit('add',{capacity,minutes,hours})"><UserPlus/>建立邀請連結</button>
  <p>{{online?'':'朋友現在連不進來，原因在「設定與工具 → 邀請朋友」。'}}拿到連結的人都能加入，名字由對方自己填。</p>
  <article v-for="v in [...(groups||[]),...people.filter(x=>x.phase==='invited')]" :key="v.id">
    <div><Link2/><b>{{v.name||'邀請連結'}}</b><small>{{v.used||0}}/{{v.capacity||1}} 人，{{stamp(v.until)}} 到期</small>
      <button class="flat" :disabled="busy" @click="v.phase?emit('remove',v.id):emit('revoke',v.id)">撤銷</button>
    </div>
    <div v-if="links[v.id]&&(!v.capacity||v.used<v.capacity)">
      <input :aria-label="'邀請連結'" readonly :value="links[v.id]" @focus="$event.target.select()">
      <button class="copy" @click="copy(v)">{{copied===v.id?'已複製':'複製連結'}}</button>
    </div>
    <small v-else>{{v.used===v.capacity&&v.capacity?'人數已滿':'連結只會在建立時顯示一次。'}}</small>
  </article>
  <small v-if="failed" role="alert">無法使用剪貼簿，請點連結手動複製。</small>
  <article v-for="v in people.filter(x=>x.phase==='joined')" :key="v.id">
    <div><b class="crop">{{v.nickname||v.name}}</b><small v-if="v.nickname">（{{v.name}}）</small>
      <button class="flat" :disabled="busy" @click="emit('permissions',v.id)">@ 權限</button>
      <button class="flat" :disabled="busy" @click="emit('remove',v.id)">移除</button>
    </div>
    <small v-if="agents.length">{{summary(v)}}</small>
  </article>
  <p>撤銷連結不會移除已加入的人。朋友只看得到加入之後的訊息。</p>
</template>
<style scoped>
article{border-top:1px solid var(--line);padding:13px 0}
article>div{display:flex;gap:10px;align-items:center}
article svg{width:17px;flex:none}article .flat{margin-left:auto}article .flat+.flat{margin-left:0}
article button{flex:none;font-size:14px}
article small{display:block;overflow-wrap:anywhere;margin:5px 0}
article input{min-width:0}
.copy{color:var(--blue);padding:8px;background:var(--light)}
.invite-options{display:grid;grid-template-columns:repeat(3,1fr);gap:10px;margin:4px 0 12px}.invite-options label{min-width:0;font-size:13px}
.invite-options label select,.invite-options label input:not([type=checkbox]){width:100%;height:40px;margin:5px 0 0;padding:0 10px;border-radius:10px}
.create{margin-bottom:2px}
</style>
