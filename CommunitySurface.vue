<script setup>
import {computed,ref,shallowRef,nextTick,watch,onUnmounted} from 'vue'
import {Bell,Menu,Orbit,RefreshCw} from 'lucide-vue-next'
import {communityOpen} from './desktopLayout'
const emit=defineEmits(['back','notifications','directory'])
const props=defineProps({catalog:Object,notifications:Object})
const root=ref(null),problem=ref(''),loading=ref(false)
let client,serial=0
// True while the member and tool column takes part in the layout.
const side=shallowRef(null),panels=computed(()=>!!side.value?.value)
async function show(panel='',target=''){
  const turn=++serial
  communityOpen.value=true;loading.value=!client||!!problem.value;problem.value=''
  try{
    await nextTick()
    client=await import('./communityOwner')
    side.value=client.panels
    if(communityOpen.value&&turn===serial)await client.show(root.value,panel,props.catalog,target)
  }catch{if(turn===serial)problem.value='社群暫時連不上。原本的聊天仍可使用。'}
  finally{if(turn===serial)loading.value=false}
}
watch(communityOpen,v=>{if(!v){serial++;loading.value=false;client?.hide()}})
onUnmounted(()=>client?.hide())
defineExpose({show,panels})
</script>
<template>
  <div class="community-surface" v-show="communityOpen">
    <div class="returnBar">
      <button class="compact-directory" aria-label="開啟選單" @click="emit('directory')"><Menu/></button>
      <b>社群空間</b>
      <button v-if="notifications" class="compact-inbox" aria-label="全部通知" @click="emit('notifications')"><Bell/>{{notifications.total||''}}</button>
    </div>
    <div class="surface-wait" v-if="loading||problem"><Orbit/>{{problem||'開啟社群中…'}}<button v-if="problem" @click="show()"><RefreshCw/>重試</button><button @click="emit('back')">返回聊天</button></div>
    <div ref="root" id="community-host"></div>
  </div>
</template>
