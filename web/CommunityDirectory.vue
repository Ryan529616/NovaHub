<script setup>
import {computed,onMounted,ref} from 'vue'
import {Plus,Hash,ChevronRight,ChevronDown,SlidersHorizontal,Orbit,Pencil,Settings2} from 'lucide-vue-next'
import {h,sync} from './community/hub.js'
import {communityOpen} from './desktopLayout'
const emit=defineEmits(['enter'])
const props=defineProps({collapsed:Boolean})
const loading=ref(false)
const title=computed(()=>h.space?.name||'社群空間')
async function refresh(){
  if(h.me||loading.value||h.active)return
  loading.value=true
  try{await sync(undefined,true)}catch{/* Retry in the conversation area, never block AI chats. */}
  finally{loading.value=false}
}
onMounted(refresh)
defineExpose({canDesign:computed(()=>!!h.admin&&!h.canvasEditing)})
</script>

<template>
  <section class="community-directory">
    <div class="label">
      <button class="fold" :aria-expanded="!props.collapsed" @click="emit('enter','fold')">
        <ChevronRight/><span>社群</span>
      </button>
      <button class="community-space-row" title="切換或建立社群空間" @click="emit('enter',h.space?'spaces':'')">
        <span class="crop">{{loading?'連接中…':title}}</span><ChevronDown/>
      </button>
      <button v-if="h.admin" class="icon" title="新增社群頻道" aria-label="新增社群頻道" @click="emit('enter','channel')"><Plus/></button>
    </div>
    <template v-if="!props.collapsed">
      <button class="community-channel" v-for="channel in h.space?.channels" :key="channel.id"
        :aria-current="communityOpen&&h.channel===channel.id?'page':undefined"
        @click="emit('enter','room',channel.id)">
        <Hash/><span class="crop">{{channel.name}}</span>
      </button>
      <template v-if="communityOpen&&h.space">
        <div class="community-tools">
          <button v-if="h.admin" title="自訂空間" @click="emit('enter','edit')"><SlidersHorizontal/>自訂空間</button>
          <button title="社群帳號" @click="emit('enter','account')"><Settings2/>帳號</button>
          <button v-if="h.owner&&!h.space.agents.length" title="新增空間助手" @click="emit('enter','agent')"><Plus/>助手</button>
        </div>
        <div v-if="h.operator&&h.native" class="community-tools">
          <button @click="emit('enter','native')"><Orbit/>AI 對話</button>
        </div>
        <div v-if="h.space.agents.length" class="label community-agent-title">
          <span class="crop">空間助手</span>
          <button v-if="h.owner" class="icon" title="新增空間助手" @click="emit('enter','agent')"><Plus/></button>
        </div>
        <div class="community-agent" v-for="a in h.space.agents" :key="a.id">
          <button class="community-channel" @click="emit('enter','mention',a.id)"><span>@</span><span class="crop">{{a.name}}</span></button>
          <button class="icon" v-if="h.owner" :title="'編輯 '+a.name" @click="emit('enter','agent',a.id)"><Pencil/></button>
        </div>
      </template>
    </template>
  </section>
</template>
