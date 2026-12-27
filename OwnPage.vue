<script setup>
import {onMounted,onUnmounted,ref,watch} from 'vue'
import {DISPLAY,MARK,bridge,variables,webLink} from './pageBridge'
const props=defineProps({page:Object,api:Function,shown:Boolean,hue:String})
const frame=ref(null),src=ref(''),problem=ref(''),live=ref(false)
let link=null,run=0,timer
const root=document.documentElement
const context=()=>({theme:root.dataset.theme==='dark'?'dark':'light',styles:{variables:variables(getComputedStyle(frame.value))},displayMode:DISPLAY[0],
  availableDisplayModes:DISPLAY,locale:'zh-TW',timeZone:Intl.DateTimeFormat().resolvedOptions().timeZone,platform:'desktop',[MARK]:{shown:props.shown}})
function open(url){
  const to=webLink(url)
  // Only a click inside the page opens something. A page must not send the owner anywhere by itself.
  if(!to||!props.shown||document.activeElement!==frame.value||!navigator.userActivation?.isActive)return false
  window.open(to,'_blank','noopener,noreferrer')
  return true
}
async function start(){
  const turn=++run
  clearTimeout(timer);problem.value='';src.value='';live.value=false;link=null
  try{
    const {result}=await props.api('pages',{op:'open',page:props.page.id})
    if(turn!==run)return
    link=bridge({result,context,open,post:m=>frame.value?.contentWindow?.postMessage(m,'*'),
      call:async(tool,args)=>(await props.api('pages',{op:'call',page:props.page.id,tool,arguments:args})).result})
    src.value='/page/'+encodeURIComponent(props.page.id)+'?'+Date.now()
    timer=setTimeout(()=>{if(turn===run&&!link.ready)problem.value='這個頁面沒有回應'},20000)
  }catch(e){if(turn===run)problem.value=e.name==='TimeoutError'?'太久沒有回應，請再試一次':e.message}
}
function receive(e){
  if(!link||!frame.value||e.source!==frame.value.contentWindow)return
  link.receive(e.data)
  if(link.ready&&!live.value){live.value=true;clearTimeout(timer);problem.value=''}
}
const themed=new MutationObserver(()=>link?.changed())
watch(()=>[props.hue,props.shown],()=>link?.changed(),{flush:'post'})
onMounted(()=>{window.addEventListener('message',receive);themed.observe(root,{attributeFilter:['data-theme']});start()})
onUnmounted(()=>{run++;clearTimeout(timer);window.removeEventListener('message',receive);themed.disconnect()})
</script>
<template>
<div v-show="shown" class="own-page">
  <div v-if="problem||!live" class="surface-wait" role="status">{{problem||'開啟中…'}}<button v-if="problem" @click="start">再試一次</button></div>
  <iframe v-if="src" ref="frame" :src="src" :title="page.name" sandbox="allow-scripts allow-forms" :allow="page.clipboard?'clipboard-write':''" referrerpolicy="no-referrer"></iframe>
</div>
</template>
<style scoped>
.own-page{position:relative;flex:1;min-height:0;background:var(--paper)}
iframe{display:block;width:100%;height:100%;border:0;color-scheme:normal}
</style>
