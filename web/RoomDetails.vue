<script setup>
import {computed} from 'vue'
import {AtSign,Bookmark,Check,ChevronRight,FolderOpen,Pin,Settings2,UserPlus,Users,X} from 'lucide-vue-next'
import Face from './Face.vue'
import RoomIcon from './RoomIcon.vue'
const p=defineProps({room:Object,online:Boolean,guests:Array,agents:Array,targets:Array,marks:Array,names:Function,status:Function})
const emit=defineEmits(['dismiss','panel','mention','members','manage','locate'])
const dm=computed(()=>p.room.kind==='dm')
const group=computed(()=>p.room.kind==='group')
const canMention=computed(()=>!p.room.archived && (group.value||['mention','free'].includes(p.room.participation)))
const kind=computed(()=>dm.value?'私人對話':group.value?'聊天室':'共享頻道')
const resources=[['pinned','釘選訊息',Pin],['files','聊天室檔案',FolderOpen],['saved','我的收藏',Bookmark]]
</script>
<template>
<section class="room-details" aria-label="對話資訊">
  <div class="details-head"><h2>{{dm?'對話資訊':group?'聊天室資訊':'頻道資訊'}}</h2><button class="icon" title="收起" aria-label="收起對話資訊" @click="emit('dismiss')"><X/></button></div>
  <div class="room-card">
    <RoomIcon :room="room"/>
    <span><strong>{{room.name}}</strong>
      <small v-if="dm">{{status(room.id).text||kind}}</small>
      <small v-else>{{room.archived?'已封存 · ':''}}{{kind}}</small></span>
  </div>
  <div class="room-block" v-if="!dm">
    <h3>成員 <span>{{agents.length+guests.length+1}}</span>
      <button v-if="online&&group&&!room.archived" title="邀請朋友" @click="emit('members')"><UserPlus/></button>
    </h3>
    <div class="person-row"><Face who="me"/><span>{{names('me')}}</span><small>你</small></div>
    <div v-for="v in guests" :key="v.id" class="person-row"><Face :who="v.id"/><span class="crop">{{v.nickname||v.name}}</span></div>
    <button v-for="a in agents" :key="a" class="person-row" :title="canMention?(targets.includes(a)?'取消提及 ':'提及 ')+names(a):names(a)"
      :disabled="!canMention" :aria-pressed="targets.includes(a)" @click="emit('mention',a)">
      <Face :who="a"/><span class="crop">{{names(a)}}</span><small class="ai-tag">AI</small>
      <Check v-if="targets.includes(a)"/><AtSign v-else-if="canMention"/>
    </button>
    <button v-if="!agents.length&&group&&!room.archived" class="join-agent" @click="emit('manage')"><Users/>加入 Agent</button>
  </div>
  <div class="room-block">
    <h3>訊息與檔案</h3>
    <button v-for="[id,label,icon] in resources" :key="id" class="room-link" @click="emit('panel',id)">
      <component :is="icon"/>{{label}}<ChevronRight/>
    </button>
    <button class="pin-line" v-for="m in marks.slice(-2).reverse()" :key="m.id" @click="emit('locate',m.id)">
      <b>{{names(m.author)}}</b><span>{{m.body||'附件'}}</span>
    </button>
  </div>
  <div class="room-block"><button class="room-link" @click="emit('manage')"><Settings2/>{{dm?'連線設定':group?'管理聊天室':'管理頻道'}}<ChevronRight/></button></div>
</section>
</template>
