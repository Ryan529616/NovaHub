<script setup>
import {english,tr} from './language'
import {computed} from 'vue'
import {notices,enNotices} from './setup'
const props=defineProps({kind:String,on:Boolean,busy:Boolean})
const emit=defineEmits(['agree','withdraw'])
const text=computed(()=>(english.value?enNotices:notices)[props.kind])
</script>
<template>
  <details class="consent" :open="false">
    <summary><span><b>{{text.title}}</b><small>{{on?tr('已開啟','On'):tr('未開啟','Off')}}</small></span></summary>
    <p>{{text.does}}</p>
    <p class="risk">{{text.risk}}</p>
    <p>{{text.keeps}}</p>
    <button v-if="on" type="button" class="flat" :disabled="busy" @click="emit('withdraw')">{{tr('關閉','Turn off')}}</button>
    <button v-else type="button" class="primary" :disabled="busy" @click="emit('agree')">{{tr('我了解風險，開啟','I understand the risks. Turn on')}}</button>
  </details>
</template>
<style scoped>
.consent{border:1px solid var(--line);border-radius:13px;padding:0 14px;margin-top:8px}
summary{list-style:none;cursor:pointer;padding:12px 0}
summary::-webkit-details-marker{display:none}
summary span{display:flex;align-items:center;gap:12px}
summary b{flex:1;font-size:14px;font-weight:600}
summary small{flex:none;font-size:13px;color:var(--muted)}
.consent p{margin:0 0 9px;font-size:13.5px;line-height:1.65}
.consent .risk{color:var(--ink)}
.consent button{margin:3px 0 14px}
.consent .flat{color:var(--blue);background:var(--light);font-weight:550;padding:7px 12px}
</style>
