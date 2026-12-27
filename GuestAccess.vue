<script setup>
import {computed,ref,watch} from 'vue'
import {RotateCw,ArrowUpRight} from 'lucide-vue-next'
import DoorState from './DoorState.vue'
import {useDoor} from './outside'
const props=defineProps({api:Function,beat:Number})
const {view,busy,error,call}=useDoor(props,'guests')
const by=ref('tailscale'),address=ref(''),sure=ref(false),started=ref(false)
watch(view,v=>{if(v&&!started.value){started.value=true;by.value=v.by;if(v.by==='own')address.value=v.address}})
const state=computed(()=>view.value?.tailscale.state),full=computed(()=>view.value?.ports&&!view.value.ports.some(p=>p.free))
const people=computed(()=>{const v=view.value;return [v.joined&&v.joined+' 位朋友在聊天室裡',v.invited&&v.invited+' 個邀請還可以用'].filter(Boolean).join('，')})
async function off(){
  if(view.value.joined+view.value.invited&&!sure.value){sure.value=true;return}
  sure.value=false;await call('off')
}
</script>
<template>
<section v-if="view" class="access">
  <p>讓朋友用瀏覽器進到你邀請的聊天室，不用安裝任何東西。他們看不到你的其他聊天室。</p>
  <template v-if="view.on">
    <DoorState :door="view.door" :address="view.address"/>
    <p v-if="view.by==='own'">把這個網址轉到 <code class="inline">{{view.local}}</code>，朋友才連得到。</p>
    <p v-else-if="view.door.state==='open'">第一次開啟，網址最多要等 10 分鐘才會通。</p>
    <p>{{people?people+'。':''}}要邀請人，到聊天室右上角按「成員與邀請」。電腦要開著，Agent Hub 要在執行。</p>
  </template>
  <template v-else>
    <h3>朋友從哪個網址進來</h3>
    <label class="device"><input v-model="by" type="radio" value="tailscale" :disabled="!!busy"><span><b>用 Tailscale 給的網址</b><small>用它的 Funnel 功能，朋友不用裝 Tailscale。</small></span></label>
    <div v-if="by==='tailscale'" class="under">
      <template v-if="state==='missing'"><p>這台電腦要先裝 Tailscale 並登入。</p><a class="flat" href="https://tailscale.com/download" target="_blank" rel="noreferrer">下載 Tailscale<ArrowUpRight/></a></template>
      <p v-else-if="state==='off'" class="bad">{{view.tailscale.note}}</p>
      <template v-else-if="full"><p class="bad">Tailscale 能對外的三個連接埠都有人用了。先空出一個，或改用自己的網址。</p>
        <ul><li v-for="p in view.ports" :key="p.port">{{p.port}}<template v-if="p.target">：{{p.target}}</template></li></ul></template>
    </div>
    <label class="device"><input v-model="by" type="radio" value="own" :disabled="!!busy"><span><b>用我自己的網址</b><small>你已經有能把網址轉到這台電腦的服務。</small></span></label>
    <div v-if="by==='own'" class="under"><input v-model="address" type="url" spellcheck="false" aria-label="自己的網址" placeholder="https://hub.example.com"><p>把它轉到 <code class="inline">{{view.local}}</code>。</p></div>
    <p>開啟後，網路上的人都連得到這個網址，沒有邀請連結就進不了聊天室。<template v-if="by==='tailscale'">這台電腦在 Tailscale 上的名稱會列入公開的憑證紀錄。</template></p>
  </template>
  <div class="acts">
    <button v-if="!view.on" type="button" class="primary" :disabled="!!busy||(by==='own'?!address.trim():state!=='ok'||full)" @click="call('on',by==='own'?{by,address}:{by})">{{busy==='on'?'開啟中…':'開啟'}}</button>
    <button v-if="view.on" type="button" class="flat danger" :disabled="!!busy" @click="off">{{busy==='off'?'關閉中…':sure?'朋友會離開，邀請全部作廢。確定關閉？':'關閉邀請'}}</button>
    <button type="button" class="flat" :disabled="!!busy" @click="call('view')"><RotateCw/>再檢查一次</button>
  </div>
  <div v-if="error" class="warn" role="alert">{{error}}</div>
</section>
<div v-else-if="error" class="warn" role="alert">{{error}}</div>
</template>
<style scoped src="./access.css"></style>
