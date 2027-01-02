<script setup>
import {watch,ref,onUnmounted} from 'vue'
import {X,FileText} from 'lucide-vue-next'
import {sizeLabel} from './files'
const props=defineProps({items:Array,notice:String})
defineEmits(['remove'])
const urls=ref({})
function clear(){Object.values(urls.value).forEach(url=>URL.revokeObjectURL(url));urls.value={}}
watch(()=>props.items,items=>{
  clear()
  for(const x of items)if(/\.(png|jpg|jpeg|webp|gif)$/i.test(x.file.name))urls.value[x.key]=URL.createObjectURL(x.file)
},{immediate:true})
onUnmounted(clear)
</script>
<template>
<div v-if="items.length" class="tray">
  <div class="strip"><div v-for="x in items" :key="x.key" class="chip">
    <img v-if="urls[x.key]" :src="urls[x.key]" alt="待送圖片"><FileText v-else/>
    <div><span>{{x.file.name}}</span><small>{{sizeLabel(x.file.size)}}</small></div>
    <button :title="'移除 '+x.file.name" @click="$emit('remove',x.key)"><X/></button>
  </div></div>
  <small v-if="notice">{{notice}}</small>
</div>
</template>
<style scoped>
.tray{padding:0 4px 9px}.strip{display:flex;gap:6px;overflow-x:auto;padding-bottom:5px}.chip{display:flex;align-items:center;gap:8px;padding:6px 7px;background:#f3f4fa;border-radius:10px;max-width:100%}.chip img{height:42px;width:46px;object-fit:contain;background:white;border-radius:6px}.chip span{display:block;max-width:132px;text-overflow:ellipsis;overflow:hidden;white-space:nowrap;font-size:13px}.chip svg{width:17px}.chip button{width:25px;height:32px;flex:none}.chip button:hover{background:#e5e7f2}
</style>
