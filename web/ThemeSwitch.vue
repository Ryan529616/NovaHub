<script>
import {ref,computed,onMounted,onUnmounted} from 'vue'
import {Sun,Moon,Monitor,Check} from 'lucide-vue-next'
const modes=[['system','跟隨系統',Monitor],['light','淺色',Sun],['dark','深色',Moon]]
const key='agenthub.theme'
const pref=window.matchMedia('(prefers-color-scheme: dark)')
const choice=ref('system')
function apply(value){
  choice.value=modes.some(m=>m[0]===value)?value:'system'
  const dark=choice.value==='dark'||(choice.value==='system'&&pref.matches)
  document.documentElement.dataset.theme=dark?'dark':'light'
  document.querySelector('meta[name="theme-color"]')?.setAttribute('content',dark?'#161a2a':'#2a3350')
  if(typeof __HUB_OWNER_BUILD__!=='undefined'&&__HUB_OWNER_BUILD__)
    window.chrome?.webview?.postMessage?.('hub-theme-v1:'+document.documentElement.dataset.theme)
}
function load(){try{apply(localStorage.getItem(key))}catch{apply('system')}}
load()
pref.addEventListener('change',()=>apply(choice.value))
window.addEventListener('storage',e=>{if(e.key===key)load()})
</script>
<script setup>
defineProps({inline:Boolean,english:Boolean})
const opened=ref(false),root=ref(null)
const label=computed(()=>modes.find(m=>m[0]===choice.value)[1])
function select(v){
  apply(v)
  try{localStorage.setItem(key,v)}catch{}
  opened.value=false
}
function closeOutside(e){if(!root.value?.contains(e.target))opened.value=false}
onMounted(()=>document.addEventListener('pointerdown',closeOutside))
onUnmounted(()=>document.removeEventListener('pointerdown',closeOutside))
</script>
<template>
<div v-if="inline" class="theme-row" role="group" :aria-label="english?'Appearance':'外觀'">
  <button v-for="[value,title,icon] in modes" :key="value" type="button" :aria-pressed="choice===value" @click="select(value)"><component :is="icon"/>{{english?{system:'System',light:'Light',dark:'Dark'}[value]:title}}</button>
</div>
<div v-else ref="root" class="theme" @keydown.esc.stop="opened=false">
  <button class="icon" :aria-expanded="opened" :title="'外觀：'+label" @click="opened=!opened">
    <Moon v-if="choice==='dark'"/><Sun v-else-if="choice==='light'"/><Monitor v-else/>
  </button>
  <div v-if="opened" class="theme-options" role="group" aria-label="顯示外觀">
    <button v-for="[value,title,icon] in modes" :key="value" :aria-pressed="choice===value" @click="select(value)">
      <component :is="icon"/>{{title}}<Check v-if="choice===value" class="tick"/>
    </button>
  </div>
</div>
</template>
<style scoped>
.theme{position:relative;flex:none;line-height:1}
.theme-options{position:absolute;right:0;top:calc(100% + 6px);z-index:9;width:154px;font-size:14px;background:var(--paper);border:1px solid var(--line);border-radius:14px;box-shadow:0 9px 32px #10132a20;padding:5px;letter-spacing:normal}
.theme-options button{width:100%;padding:11px;justify-content:flex-start;font-weight:500;gap:9px}
.theme-options button:hover{background:var(--hover)}
.theme-options button[aria-pressed=true]{color:var(--blue);background:var(--light)}
.theme-options svg{width:16px;height:16px}.tick{margin-left:auto}
</style>
