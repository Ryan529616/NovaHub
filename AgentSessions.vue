<script setup>
defineProps({room:Object,agents:Array,sessions:Object,allowed:Function,busy:Boolean})
const emit=defineEmits(['edit','reset'])
const titles={codex:'Codex',claude:'Claude Code',neon:'Neon'}
const setup=(r,a)=>a==='codex'?[r.model,r.effort]:a==='claude'?[r.claudeModel==='default'?'預設模型':r.claudeModel,r.claudeEffort==='default'?'預設強度':r.claudeEffort]:['Gemini 4 Neon',r.neonEffort]
</script>
<template>
<div class="sessions">
  <section v-for="a in agents" :key="a">
    <h3>{{titles[a]}}</h3>
    <dl>
      <dt>模型</dt><dd>{{setup(room,a).join('，')}} <button class="link" @click="emit('edit')">變更</button></dd>
      <dt>可用資料</dt><dd>{{allowed(a)}}</dd>
      <dt>這個聊天室</dt><dd>{{sessions[a]?'已完成 '+sessions[a].turns+' 輪':'還沒開始'}}</dd>
    </dl>
    <button v-if="sessions[a]" class="flat" :disabled="busy" title="聊天紀錄會保留" @click="emit('reset',a)">重新開始對話</button>
  </section>
  <p>重新開始會清掉 Agent 的記憶，聊天紀錄會保留。</p>
</div>
</template>
<style scoped>
section+section{border-top:1px solid var(--line);margin-top:16px}
h3{margin:14px 0 8px;font-size:16px}
dl{display:grid;grid-template-columns:auto 1fr;gap:6px 16px;margin:0 0 10px;font-size:14px}
dt{color:var(--muted)}dd{margin:0;min-width:0;overflow-wrap:anywhere}
.link{color:var(--blue);font-weight:550;margin-left:6px}
.flat{color:var(--blue);background:var(--light);font-weight:550;padding:7px 12px;margin-right:6px}
</style>
