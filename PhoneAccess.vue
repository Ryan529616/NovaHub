<script setup>
import {computed,ref,watch} from 'vue'
import {ArrowUpRight,RotateCw,Smartphone} from 'lucide-vue-next'
import DoorState from './DoorState.vue'
import {useDoor} from './outside'
const props=defineProps({api:Function,beat:Number})
const {view,busy,error,call}=useDoor(props,'phone')
const chosen=ref([]),touched=ref(false)
watch(view,v=>{if(v&&(v.on||!touched.value))chosen.value=[...v.picked]})
const ready=computed(()=>view.value?.tailscale.state==='ok')
async function pick(id){
  const next=chosen.value.includes(id)?chosen.value.filter(x=>x!==id):[...chosen.value,id]
  if(!view.value.on){touched.value=true;chosen.value=next}
  else if(next.length)await call('on',{devices:next})
}
async function off(){if(await call('off'))touched.value=false}
</script>
<template>
<section v-if="view" class="access">
  <p>用手機打開這一個 Agent Hub，在外面也能用。連線走 Tailscale 的私人網路，只有你選的手機進得來。</p>
  <DoorState v-if="view.on" :door="view.door" :address="view.address" scan="用手機相機掃描，打開後可以加到主畫面。"/>
  <template v-if="view.tailscale.state==='missing'">
    <p>電腦和手機都要裝 Tailscale，並登入同一個帳號。</p>
    <a class="flat" href="https://tailscale.com/download" target="_blank" rel="noreferrer">下載 Tailscale<ArrowUpRight/></a>
  </template>
  <p v-else-if="!ready&&!view.on" class="bad">{{view.tailscale.note}}</p>
  <template v-if="ready">
    <h3>{{view.on?'可以進來的手機':'選擇你的手機'}}</h3>
    <label v-for="d in view.devices" :key="d.id" class="device" :title="view.on&&chosen.length===1&&chosen[0]===d.id?'至少要留一支，不用了就按「關閉手機入口」':''">
      <input type="checkbox" :checked="chosen.includes(d.id)" :disabled="!!busy||view.on&&chosen.length===1&&chosen[0]===d.id" @change="pick(d.id)">
      <Smartphone/><span><b>{{d.name}}</b><small>{{d.os}}，{{d.online?'已連上 Tailscale':'沒有連上 Tailscale'}}</small></span></label>
    <p v-if="!view.devices.length">沒有看到手機。在手機上裝 Tailscale，登入和這台電腦相同的帳號。</p>
    <p v-if="view.gone.length" class="bad">{{view.gone.join('、')}} 已經不在你的 Tailscale 裡，要重新加入再選一次。</p>
  </template>
  <p v-if="!view.on&&ready&&view.devices.length">開啟後，這台電腦在 Tailscale 上的名稱會列入公開的憑證紀錄。別人看得到名稱，但連不進來。</p>
  <p v-if="view.on">電腦要開著，Agent Hub 要在執行。登入、接工具和這一頁的設定只能在電腦上改。</p>
  <div class="acts">
    <button v-if="!view.on&&ready&&view.devices.length" type="button" class="primary" :disabled="!!busy||!chosen.length" @click="call('on',{devices:chosen})">{{busy==='on'?'開啟中…':'開啟'}}</button>
    <button v-if="view.on" type="button" class="flat danger" :disabled="!!busy" @click="off">{{busy==='off'?'關閉中…':'關閉手機入口'}}</button>
    <button type="button" class="flat" :disabled="!!busy" @click="call('view')"><RotateCw/>再檢查一次</button>
  </div>
  <div v-if="error" class="warn" role="alert">{{error}}</div>
</section>
<div v-else-if="error" class="warn" role="alert">{{error}}</div>
</template>
<style scoped src="./access.css"></style>
