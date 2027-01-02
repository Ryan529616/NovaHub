<script setup>
import {ref} from 'vue'
import {Inbox,ChevronRight,ChevronLeft,FlaskConical,MessagesSquare} from 'lucide-vue-next'
import {tr,english,setEnglish} from './language'
import Welcome from './Welcome.vue'
const props=defineProps({api:Function,beat:Number,desktop:Boolean,connected:Boolean})
const emit=defineEmits(['demo','social','done','changed'])
const ai=ref(false),waiting=ref(false),issue=ref('')
async function startSocial(){
  if(!props.connected||waiting.value)return
  waiting.value=true
  try{
    // Choosing this workspace never grants the separate social permission.
    await props.api('setup',{op:'settings',ready:true})
    emit('social')
  }catch(e){issue.value=e.message}
  finally{waiting.value=false}
}
</script>
<template>
  <template v-if="ai">
    <button class="setup-back" @click="ai=false"><ChevronLeft/>{{tr('返回','Back')}}</button>
    <Welcome first :api="api" :beat="beat" @changed="emit('changed')" @done="emit('done',$event)"/>
  </template>
  <div v-else class="first-choice">
    <div class="start-brand"><img src="/orbit.svg" alt=""><span>NovaHub</span>
      <button @click="setEnglish(!english)">{{english?'繁體中文':'English'}}</button>
    </div>
    <h1>{{tr('想先從哪裡開始？','Where would you like to start?')}}</h1>
    <p>{{tr('聊天和社群各有自己的清單，隨時可以切換。','Your social inbox and AI chats have separate lists. Switch anytime.')}}</p>
    <button class="start-route start-social" v-if="desktop" :disabled="waiting||!connected" @click="startSocial">
      <span><Inbox/></span><div><b>{{tr('打開社群收件匣','Open social inbox')}}</b>
      <small>{{connected?tr('LINE、Instagram、Messenger、Threads','LINE, Instagram, Messenger, Threads'):tr('正在連接桌面程式…','Connecting to the desktop app…')}}</small></div><ChevronRight/>
    </button>
    <button class="start-route start-demo" :disabled="waiting" @click="emit('demo')">
      <span><FlaskConical/></span><div><b>{{tr('先用範例試試','Try demo')}}</b>
      <small>{{tr('用虛構來訊試試提醒和整理，不用登入。','Explore reminders and drafts with sample messages. No sign-in.')}}</small></div><ChevronRight/>
    </button>
    <button class="start-route start-ai" :disabled="waiting" @click="ai=true">
      <span><MessagesSquare/></span><div><b>{{tr('使用 AI 聊天室','Set up AI chats')}}</b>
      <small>{{tr('設定稱呼、AI 連線，或略過連線直接開始。','Choose a name, connect an AI or skip connections.')}}</small></div><ChevronRight/>
    </button>
    <p v-if="issue" role="alert">{{issue}}</p>
    <p class="first-note">{{desktop?tr('選擇收件匣後，下次會先開這裡。讀取通知需要另外同意。','Choosing the inbox makes it your start screen. Notification access is a separate choice.'):tr('連接真實社群帳號請使用 Windows 桌面版。','Open the Windows desktop app to connect real accounts.')}}</p>
  </div>
</template>
<style scoped>
.start-brand,.start-route,.start-route span,.setup-back{display:flex;align-items:center}
.start-brand{gap:10px;font-size:18px;font-weight:700}
.start-brand span{letter-spacing:-.5px;font-size:20px}.start-brand small{color:var(--muted);font-size:12px;font-weight:500;letter-spacing:0;white-space:nowrap}
.start-brand img{width:36px;height:36px}
.start-brand button,.setup-back{font-size:13px;font-weight:550;color:var(--blue);padding:7px 9px}
.start-brand button{margin-left:auto}
.setup-back{position:absolute;margin:-6px 0 0 -9px}
.setup-back svg{width:16px}
h1{font-size:25px;letter-spacing:-.65px;line-height:1.25;margin:26px 0 0}
.first-choice p{line-height:1.55;margin:9px 0 19px;font-size:14px}
.start-route{width:100%;padding:15px 13px;gap:13px;margin:10px 0;border:1px solid var(--line);border-radius:16px;text-align:left;justify-content:flex-start;background:var(--paper)}
.start-route>.lucide{width:17px;flex:none;color:var(--muted);margin-left:auto}
.start-route span{background:var(--input);color:var(--desk-ink);flex:none;border-radius:13px;width:42px;height:42px;justify-content:center}
.start-route b,.start-route small{display:block}
.start-route b{font-size:15px;line-height:1.4}
.start-route small{font-size:13px;line-height:1.5;color:var(--muted);margin-top:4px}
.start-route:hover,.start-brand button:hover,.setup-back:hover{background:var(--input)}
.start-social{background:var(--desk-tint);border-color:color-mix(in srgb,var(--desk-hue) 30%,transparent)}
.start-social span{background:var(--action);color:white}
.start-social b,.start-social>.lucide{color:var(--desk-ink)}
.first-choice .first-note{font-size:12px;margin:15px 0 0;text-align:center}
@media(max-width:460px){.start-route{gap:9px;padding:11px 9px}.start-route span{width:34px;height:34px}.start-route svg{width:19px}h1{font-size:21px}.first-choice p{font-size:13px}.start-route small{font-size:12.5px}}
</style>
