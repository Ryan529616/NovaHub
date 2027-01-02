<script setup>
import {computed} from 'vue'
import {rect} from './grid.js'
const p=defineProps({grid:Array,community:Boolean,en:Boolean})
const emit=defineEmits(['select'])
const layouts=computed(()=>[
  ['專心聊天','Chat',[rect('stream',0,0,12,12)]],
  ['成員與釘選','Members',[rect('stream',0,0,8,12),rect('people',8,0,4,7),rect('pins',8,7,4,5)]],
  ['協作討論','Team',[rect('stream',0,0,8,12),rect('agents',8,0,4,4),rect('pins',8,4,4,4),rect(p.community?'tasks':'poll',8,8,4,4)]],
  p.community?['任務看板','Tasks',[rect('tasks',0,0,4,7),rect('poll',0,7,4,5),rect('stream',4,0,8,12)]]:
    ['頻道與待處理','Channels',[rect('friends',0,0,4,7),rect('poll',0,7,4,5),rect('stream',4,0,8,12)]]
])
function same(rows){
  return rows.length===p.grid.length && rows.every(r=>p.grid.some(v=>v.key===r.key && r.x===v.x && r.y===v.y && r.w===v.w && r.h===v.h))
}
</script>
<template>
<div class="layout-options">
  <button type="button" v-for="[name,english,rows] in layouts" :key="english" :aria-pressed="same(rows)" @click="emit('select',rows.map(r=>({...r})))">
    <svg viewBox="0 0 96 58" width="84" height="48" aria-hidden="true">
      <g v-for="r in rows" :key="r.key" :transform="'translate('+(r.x*8+1.5)+' '+(r.y*4.8+1.5)+')'">
        <rect :width="r.w*8-3" :height="r.h*4.8-3" rx="4" fill="currentColor" :opacity="r.key==='stream'?.23:.11"/>
        <g v-if="r.key==='stream'">
          <circle cx="9" cy="11" r="3.4" fill="currentColor"/>
          <path d="M16 11h15M16 17h24" stroke="currentColor" stroke-linecap="round" stroke-width="2.6" opacity=".76"/>
          <rect :x="r.w*8-35" y="26" width="26" height="8" rx="4" fill="currentColor" opacity=".78"/>
          <rect x="6" y="42" :width="r.w*8-15" height="6" rx="3" fill="currentColor" opacity=".36"/>
        </g>
        <g v-else><path d="M5 6h10M5 11h17" stroke="currentColor" stroke-linecap="round" stroke-width="2.1" opacity=".65"/></g>
      </g>
    </svg>
    <span>{{en?english:name}}</span>
  </button>
</div>
</template>
