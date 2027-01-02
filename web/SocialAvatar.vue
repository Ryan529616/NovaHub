<script setup>
import {computed,ref,watch} from 'vue'
import {UserRound} from 'lucide-vue-next'
import {socialInitial} from './socialDisplay'
import PersonalMark from './PersonalMark.vue'
import SocialText from './SocialText.vue'
const props=defineProps({item:{type:Object,required:true},app:{type:Object,required:true}})
const emit=defineEmits(['settled'])
const photo=computed(()=>/^data:image\/jpeg;base64,[A-Za-z0-9+/]{1,24000}={0,2}$/.test(props.item.avatar||'')?props.item.avatar:'')
const failed=ref(false)
const generic=computed(()=>!props.item.title||props.item.title.toLowerCase()===props.app.name.toLowerCase())
const photoHint=computed(()=>({
  lineContact:'LINE 聊天列表頭貼',lineGroup:'LINE 群組頭貼',
  igMatched:'與 IG 收件列表的頭貼及通知資訊相符',
  instagramInbox:'IG 收件列表頭貼',igSimilar:'圖片相似，尚未核對傳送者',
  igNotification:'IG 通知附圖，尚未核對傳送者',igLogo:'已略過 IG 平台圖示'
}[props.item.avatarKind]||''))
watch(photo,()=>{failed.value=false})
</script>
<template>
  <span class="sender" :class="[item.source,{'photo-error':failed}]" :title="photoHint||undefined" aria-hidden="true">
    <img v-if="photo&&!failed" :key="photo" :src="photo" alt="" draggable="false" @load="emit('settled')" @error="failed=true;emit('settled')">
    <UserRound v-else-if="generic&&item.source==='instagram'"/>
    <span v-else-if="generic" class="platform"><component :is="app.icon"/></span>
    <span v-else><SocialText :text="socialInitial(item.title)"/></span>
    <i v-if="item.archivedWeb" class="web-logo"><PersonalMark :site="item.source"/></i>
    <i v-else-if="(photo&&!failed)||!generic||item.source==='instagram'"><component :is="app.icon"/></i>
  </span>
</template>
<style scoped>
.sender{position:relative;display:grid;place-items:center;flex:none;width:40px;height:40px;border-radius:50%;background:var(--light);color:var(--blue);font-size:17px;font-weight:600}
.sender img{width:100%;height:100%;border-radius:inherit;object-fit:cover}
.platform{display:grid;place-items:center;width:100%;height:100%;border-radius:inherit;color:white;background:var(--tag)}
.platform svg{width:23px;height:23px}
i{position:absolute;right:-3px;bottom:-2px;display:grid;place-items:center;border:2px solid var(--paper);background:var(--tag);width:19px;height:19px;border-radius:50%;color:white}
.sender i svg{width:11px;height:11px;stroke-width:2.3}
.instagram{--tag:linear-gradient(35deg,#ee7533,#ca236a,#8051dd)}.line{--tag:#068644}
.sender i.web-logo{border:none}.sender i.web-logo svg{width:18px;height:18px}.messenger{--tag:#4169f3}.threads{--tag:#1b1d25}
</style>
