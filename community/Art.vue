<script setup>
import {ref,watch} from 'vue'
import {photoSrc,t} from './hub.js'
const props=defineProps({image:[String,Object]})
const src=ref('')
watch(()=>props.image?.id||props.image,async (_,old,onCleanup)=>{
  let stale=false
  onCleanup(()=>{stale=true})
  src.value=''
  try{
    const url=await photoSrc(props.image)
    if(!stale)src.value=url
  }catch{}
},{immediate:true})
</script>
<template><img v-if="src" :src="src" :alt="typeof image==='object'?t('分享的照片','Shared photo'):image==='orbit'?t('星際旅人與日落的山谷','A traveler under a ringed planet'):t('湖畔日出','Sunrise by the lake')"></template>
