<script setup>
import {computed,ref} from 'vue'
import {ArrowUpRight} from 'lucide-vue-next'
import {qrPath} from './qr'
import {doorText} from './outside'
const props=defineProps({door:Object,address:String,scan:String})
const copied=ref(''),code=computed(()=>props.scan&&props.door.state==='open'?qrPath(props.address):null)
async function copy(){
  try{await navigator.clipboard.writeText(props.address);copied.value='已複製'}catch{copied.value='請手動複製'}
  setTimeout(()=>{copied.value=''},2500)
}
</script>
<template>
<div class="door">
  <div class="state" :class="door.state" role="status"><i></i><span><b>{{doorText[door.state]}}</b><small v-if="door.note">{{door.note}}</small>
    <small v-else-if="door.state==='ask'">你的 Tailscale 還沒開啟這項功能。到它的網頁按同意，這裡會自己繼續。</small></span>
    <a v-if="door.link" class="flat" :href="door.link" target="_blank" rel="noreferrer">到 Tailscale 開啟<ArrowUpRight/></a></div>
  <div class="way" :class="{coded:code}">
    <svg v-if="code" :viewBox="`0 0 ${code.size} ${code.size}`" role="img" aria-label="網址的 QR 碼" shape-rendering="crispEdges"><rect :width="code.size" :height="code.size" fill="#fff"/><path :d="code.path" fill="#000"/></svg>
    <div><p v-if="code">{{scan}}</p><code>{{address}}</code><button type="button" class="flat" @click="copy">{{copied||'複製網址'}}</button></div>
  </div>
</div>
</template>
<style scoped>
.state{display:flex;align-items:center;gap:10px;padding:11px 13px;border-radius:12px;background:var(--input)}
.state span{flex:1;min-width:0;overflow-wrap:anywhere}.state b{font-size:14px;font-weight:600}.state small{display:block;font-size:12.5px;line-height:1.6;color:var(--muted)}
.state i{flex:none;width:9px;height:9px;border-radius:50%;background:#e08a26}
.state.open i{background:#26ad85}.state.opening i{background:var(--faint)}
.way{margin:12px 0}.way.coded{display:flex;align-items:center;gap:16px}
.way>div{flex:1;min-width:0}.way p{margin:0 0 8px;font-size:13px}
.way svg{flex:none;width:148px;height:148px;border-radius:10px}
code{display:block;margin:0 0 8px;padding:8px 10px;border-radius:9px;background:var(--input);color:var(--ink);font-size:12.5px;line-height:1.5;overflow-wrap:anywhere;user-select:all}
.flat{display:inline-flex;align-items:center;gap:5px;flex:none;padding:7px 12px;border-radius:9px;font-size:13px;font-weight:550;color:var(--blue);background:var(--light);text-decoration:none}
.flat svg{width:15px;height:15px;border-radius:0}
@media(max-width:480px){.way.coded{display:block}.way svg{display:block;margin:0 auto 12px}}
</style>
