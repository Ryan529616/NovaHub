<script setup>
import {computed} from 'vue'
import {Pause,Play,X,RotateCw,FileCheck2,LoaderCircle} from 'lucide-vue-next'
import {sizeLabel} from './files'
const props=defineProps({state:Object,controls:Object})
const emit=defineEmits(['retry','dismiss'])
const labels={reading:'讀取檔案',checking:'確認續傳位置',sending:'上傳中',retry:'重新連線',paused:'已暫停',failed:'尚未送出',processing:'上傳完成，處理中'}
const pct=computed(()=>Math.floor(100*props.state.confirmed/props.state.total))
const eta=computed(()=>{
  const s=props.state
  const sec=Math.ceil((s.total-s.confirmed)/s.speed)
  return sec<60?'約 '+sec+' 秒':'約 '+Math.ceil(sec/60)+' 分鐘'
})
</script>
<template>
<div v-if="state" class="transfer">
  <div class="line">
    <FileCheck2 v-if="state.phase==='processing'"/>
    <LoaderCircle v-else-if="['retry','reading','checking'].includes(state.phase)" class="spin"/>
    <strong role="status">{{labels[state.phase]}}{{state.phase==='retry'?' '+state.retries+'/4':''}}</strong>
    <span class="filename">{{state.name}}</span>
    <b>{{pct}}%</b>
    <template v-if="state.phase==='failed'">
      <button title="重試上傳" @click="emit('retry')"><RotateCw/>重試</button>
      <button title="關閉提示" @click="emit('dismiss')"><X/></button>
    </template>
    <template v-else-if="state.phase!=='processing'">
      <button v-if="state.phase==='paused'" title="繼續上傳" @click="controls.resume?.()"><Play/>續傳</button>
      <button v-else title="暫停上傳" @click="controls.pause?.()"><Pause/></button>
      <button title="取消上傳" @click="controls.cancel?.()"><X/></button>
    </template>
  </div>
  <div class="bar" role="progressbar" aria-label="伺服器已收到" :aria-valuenow="pct" aria-valuemin="0" aria-valuemax="100">
    <i class="pending" :style="{width:Math.min(100,(state.confirmed+state.sent)*100/state.total)+'%'}"></i>
    <i :style="{width:state.confirmed*100/state.total+'%'}"></i>
  </div>
  <div class="stats">
    <span>{{state.confirmed?sizeLabel(state.confirmed):'0 KB'}} / {{sizeLabel(state.total)}}</span>
    <span v-if="state.phase==='sending'&&state.speed&&pct<100">{{eta}}</span>
    <span v-else-if="state.phase==='failed'">重試會從中斷處接續</span>
  </div>
</div>
</template>
<style scoped>
.transfer{max-width:var(--max);margin:0 auto 10px;background:var(--side);padding:9px 13px;border:1px solid var(--line);border-radius:14px;font-size:13px}
.line,.stats{display:flex;align-items:center;gap:7px;min-width:0}
.line strong,.line button,.line b{flex:none}
.line b{font-variant-numeric:tabular-nums;color:var(--blue)}
.filename{flex:1;overflow:hidden;text-overflow:ellipsis;white-space:nowrap;color:var(--muted)}
.line button{display:flex;align-items:center;justify-content:center;gap:3px;min-width:30px;height:30px;background:var(--paper);border-radius:9px}
.line button:hover{color:var(--blue)}
.line svg{width:16px;height:16px;flex:none}
.bar{height:6px;background:var(--line);position:relative;overflow:hidden;border-radius:8px;margin:6px 0}
.bar i{position:absolute;left:0;top:0;height:100%;background:var(--blue);border-radius:8px;transition:width .12s}
.bar .pending{opacity:.3}
.stats{font-size:12px;justify-content:space-between;flex-wrap:wrap;color:var(--muted);font-variant-numeric:tabular-nums}
.spin{animation:uploadspin 1.1s linear infinite}
@keyframes uploadspin{to{transform:rotate(360deg)}}
@media(prefers-reduced-motion:reduce){.bar i{transition:none}.spin{animation:none}}
</style>
