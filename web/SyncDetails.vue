<script setup>
import {computed,ref,watch} from 'vue'
import {Activity,ChevronDown,Copy} from 'lucide-vue-next'
import {english,tr} from './language'
import {sourceReport,diagnosticSummary} from './inboxDiagnostics'
import {issueLabel} from './inboxHealth'
const props=defineProps({packet:Object,apps:Object,now:Date,online:Boolean})
const active=ref(''),shown=ref(''),copied=ref('')
const ids=computed(()=>Object.keys(props.apps).filter(id=>!props.packet.off.includes(id)))
const source=computed(()=>ids.value.includes(active.value)?active.value:ids.value[0])
const info=computed(()=>source.value?sourceReport(props.packet,source.value,+props.now,props.online):null)
const stamp=ts=>ts?new Date(ts).toLocaleString(english.value?'en-GB':'zh-TW',{year:'numeric',month:'numeric',day:'numeric',hour:'2-digit',minute:'2-digit',second:'2-digit',hourCycle:'h23'}):'—'
watch(()=>props.packet.off.join(','),()=>{shown.value='';copied.value=''})
function review(){
  shown.value=shown.value?'':diagnosticSummary(props.packet,Date.now(),props.online)
  copied.value=''
}
async function copy(){
  try{await navigator.clipboard.writeText(shown.value);copied.value=tr('已複製','Copied')}
  catch{copied.value=tr('請選取下方摘要手動複製。','Select the summary below to copy it manually.')}
}
</script>
<template>
  <details class="diagnostics" v-if="info" @toggle="!$event.target.open&&(shown='')">
    <summary><Activity/>{{tr('同步診斷','Sync diagnostics')}}<ChevronDown/></summary>
    <div class="source-tabs">
      <button v-for="id in ids" :key="id" type="button" :aria-pressed="source===id" @click="active=id">{{apps[id].name}}</button>
    </div>
    <div class="diag-state">{{issueLabel(info.code,english)}}
      <span v-if="info.retryAt">{{tr('下次重試','Next retry')}} {{stamp(info.retryAt)}}</span>
    </div>
    <dl>
      <dt>{{tr('上次嘗試','Last attempt')}}</dt><dd>{{stamp(info.attempt)}}</dd>
      <dt>{{tr('列表成功','Last successful check')}}</dt><dd>{{stamp(info.success)}}</dd>
      <dt>{{tr('最後收到','Last received')}}</dt><dd>{{stamp(info.received)}}</dd>
      <dt>{{tr('最近中斷原因','Last interruption')}}</dt><dd>{{issueLabel(info.reason,english)}} {{info.lastProblem?stamp(info.lastProblem):''}}</dd>
      <dt>{{tr('最近恢復','Last recovery')}}</dt><dd>{{stamp(info.recovered)}}</dd>
      <dt>{{tr('本次啟動後中斷 / 連續失敗','Interruptions / consecutive failures')}}</dt><dd>{{info.interruptions}} / {{info.consecutive}}</dd>
      <dt>{{tr('本機留存 / 上限','Saved / limit')}}</dt><dd>{{info.retained}} / {{info.limit||'—'}}</dd>
      <dt>{{tr('最早有日期的紀錄','Oldest dated entry')}}</dt><dd>{{stamp(info.oldest)}}</dd>
      <dt>{{tr('逐則 / 預覽 / 僅數量','Individual / preview / count only')}}</dt><dd>{{info.individual}} / {{info.preview}} / {{info.countOnly}}</dd>
      <template v-if="info.localMessages!=null">
        <dt>{{tr('另存的對話紀錄 / 其中來訊','Saved chat rows / incoming')}}</dt><dd>{{info.localMessages}} / {{info.incoming}}</dd>
        <dt>{{tr('有平台回條 / 待核對','Platform receipts / pending')}}</dt><dd>{{info.receipts}} / {{info.waiting}}</dd>
      </template>
      <template v-if="source==='instagram'"><dt>{{tr('本次補回的內容','Text recovered this session')}}</dt><dd>{{info.backfilled}}</dd></template>
      <template v-if="source==='line'"><dt>{{tr('待同步 / 未完整核對','Pending / incomplete')}}</dt><dd>{{info.pending}} / {{info.partial}}</dd></template>
      <template v-if="source==='messenger'"><dt>{{tr('未採用的列表事件','Discarded list events')}}</dt><dd>{{info.discarded}}</dd></template>
    </dl>
    <div class="limit" v-if="info.removed||info.atCapacity">{{tr('已達過容量上限，較早的預覽可能已移除。','Capacity reached. Earlier previews may have been removed.')}}</div>
    <div class="limit">{{tr('時間可能為估計值。這些數字只描述 Hub 觀察到的紀錄，無法據此算出漏訊數量。','Times can be approximate. These counts describe what Hub saw. They cannot measure missing messages.')}}</div>
    <div class="review"><button @click="review">{{shown?tr('關閉摘要','Hide summary'):tr('預覽所有平台的診斷摘要','Review all sources')}}</button>
    <button v-if="shown" @click="copy"><Copy/>{{tr('複製','Copy')}}</button></div>
    <template v-if="shown"><small>{{tr('含各平台狀態、時間和統計，不含姓名或訊息。','Includes status, times and counts. No names or messages.')}} {{copied}}</small><pre>{{shown}}</pre></template>
  </details>
</template>
<style scoped>
.diagnostics{border-block:1px solid var(--line);margin:8px 0 14px;font-size:13px}
summary,.review,.review button,.source-tabs,.diag-state{display:flex;gap:8px;align-items:center;flex-wrap:wrap}
summary{padding:14px 2px;cursor:pointer;font-weight:600}
summary::-webkit-details-marker{display:none}summary svg:last-child{margin-left:auto}
details[open] summary svg:last-child{transform:rotate(180deg)}svg{width:16px;height:16px}
.source-tabs button,.review button{padding:7px 10px;font-size:13px;border-radius:8px}
.source-tabs button[aria-pressed=true],.review button{color:var(--blue);background:var(--light)}
.diag-state{margin:14px 0 6px;font-weight:600}
dl{display:grid;grid-template-columns:minmax(0,1fr) minmax(0,1.2fr);gap:8px;margin:10px 0}
dt,.limit,small{color:var(--muted)}dd{text-align:right;margin:0;font-variant-numeric:tabular-nums}
.limit,dd,dt{line-height:1.5;overflow-wrap:anywhere}
.review{margin:12px 0}.review button{font-size:12px}
pre{white-space:pre-wrap;word-break:break-word;max-height:240px;overflow:auto;background:var(--input);padding:10px;border-radius:10px;user-select:text}
</style>
