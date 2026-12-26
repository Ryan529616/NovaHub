<script setup>
import {ref,computed,onMounted,onUnmounted,nextTick} from 'vue'
import {h,t,request,authenticate,errText,act,open,close,roles,timeText,toast,makeInvite} from './hub.js'
import {Check,ChevronLeft,ChevronRight,MessagesSquare,UserPlus,Send,Shield,Users,X,LogOut,KeyRound} from 'lucide-vue-next'
import Avatar from './Avatar.vue'
const mode=ref(h.modal==='join'?'new':'')
const username=ref(h.modal==='register'?h.me?.handle||'':'')
const password=ref(''),current=ref(''),name=ref(''),lookup=ref(''),friends=ref([]),active=ref(null),body=ref(''),messages=ref([]),chat=ref(null)
const adminRole=key=>h.owner||key!=='admin'
const passwordChange=computed(()=>h.modal==='register'&&!!h.me?.handle)
let timer,serial=0
async function submit(){
  if(h.modal==='join'&&mode.value==='guest')return act('join',{name:name.value,code:h.invite},close)
  const fields={handle:username.value,password:password.value,current:current.value}
  if(h.modal==='join')Object.assign(fields,{code:h.invite,name:name.value,existing:mode.value==='existing'})
  await authenticate(h.modal,fields)
}
async function go(op,handle='',extra={},silent=false){
  if(!silent)h.error=''
  const seq=++serial
  try{
    const result=await request({op,handle,...extra})
    if(seq!==serial)return
    if(result.friends){friends.value=result.friends;active.value=null}
    if(result.messages){
      const scroll=messages.value.at(-1)?.id!==result.messages.at(-1)?.id
      messages.value=result.messages
      if(op==='direct')body.value=''
      if(scroll)nextTick(()=>{if(chat.value)chat.value.scrollTop=chat.value.scrollHeight})
    }
    if(op==='requestFriend')lookup.value=''
  }catch(e){if(!silent||e.message==='denied')h.error=errText(e.message)}
}
function show(friend){active.value=friend;messages.value=[];body.value='';go('chat',friend.handle)}
function remove(v){if(confirm(t('移除這個好友或取消邀請？','Remove connection?')))go('unfriend',v.handle)}
onMounted(()=>{
  if(h.modal==='friends'){
    go('friends')
    timer=setInterval(()=>{if(h.active&&!document.hidden&&h.modal==='friends')active.value?go('chat',active.value.handle,{},true):go('friends','',{},true)},3200)
  }
})
onUnmounted(()=>{serial++;clearInterval(timer)})
</script>
<template>
<div class="flow" v-if="h.modal==='members'">
  <label v-if="h.owner" class="checkLine">{{t('開放成員使用本機助手','Enable local assistants')}}<input type="checkbox" :checked="h.space.guestAgents" @change="act('permission',{enabled:$event.target.checked})"></label>
  <small>{{t('管理員能調整版面、頻道與成員，版主能釘選、管理投票與任務。唯讀成員不可以發言。私人工作區只對本機擁有者開放。','Admins manage layouts, channels and members. Moderators manage tasks, polls and pins. Readers cannot post. Hub access stays with the local operator.')}}</small>
  <div v-for="a in h.people" :key="a.id" class="person member">
    <Avatar v-bind="a"/><div class="fill"><b>{{a.name}}</b><small v-if="a.handle">@{{a.handle}}</small></div>
    <template v-if="!a.owner&&a.id!==h.me.id&&adminRole(a.role)">
      <select :aria-label="a.name" :value="a.role" @change="act('role',{role:$event.target.value,person:a.id})"><option v-for="k in Object.keys(roles()).filter(k=>k!=='owner'&&adminRole(k))" :value="k">{{roles()[k]}}</option></select>
      <button class="icon" :title="t('移除','Remove')" @click="act('remove',{person:a.id})"><X/></button>
    </template>
    <small v-else>{{roles()[a.role]}}</small>
  </div>
  <button class="secondary" @click="act('revoke',{},()=>toast(t('邀請已撤回','Invites revoked')))">{{t('撤銷未使用的邀請','Revoke invitations')}}</button>
  <button class="primary" @click="makeInvite">{{t('邀請成員','Invite member')}}</button>
</div>
<div class="flow" v-else-if="h.modal==='friends'">
  <template v-if="active">
    <button class="softLink" @click="go('friends')"><ChevronLeft :size="16"/>{{active.name}} · @{{active.handle}}</button>
    <div ref="chat" class="privateLog">
      <small v-if="!messages.length">{{t('只有兩位好友能在這裡讀寫訊息。','This conversation is between two friends.')}}</small>
      <div v-for="m in messages" :key="m.id" :class="{mine:m.sender===h.me.id}"><p>{{m.body}}</p><time>{{timeText(m.ts)}}</time></div>
    </div>
    <form class="copyLine" @submit.prevent="go('direct',active.handle,{body})"><input v-model="body" required maxlength="2500" :placeholder="t('傳送私訊','Private message')"><button class="primary" :disabled="!body.trim()"><Send :size="15"/>{{t('送出','Send')}}</button></form>
  </template>
  <template v-else>
    <small>{{t('我的帳號','My ID')}} · @{{h.me.handle}}</small>
    <form class="copyLine" @submit.prevent="go('requestFriend',lookup.trim().replace(/^@/,''))"><input required v-model="lookup" :placeholder="t('輸入對方帳號','Friend’s handle')"><button class="primary"><UserPlus :size="16"/>{{t('加好友','Add')}}</button></form>
    <div v-for="f in friends" :key="f.handle" class="person member">
      <Avatar :name="f.name" icon="guest"/><div class="fill"><b>{{f.name}}</b><small>@{{f.handle}}</small></div>
      <button v-if="f.state==='incoming'" class="primary" @click="go('acceptFriend',f.handle)">{{t('接受','Accept')}}</button>
      <small v-else-if="f.state==='sent'">{{t('邀請中','Pending')}}</small>
      <button v-else class="secondary" @click="show(f)"><MessagesSquare :size="15"/>{{t('私訊','Message')}}</button>
      <button class="icon" @click="remove(f)" :title="t('移除','Remove')"><X/></button>
    </div>
    <p class="notice" v-if="!friends.length">{{t('分享你的帳號給朋友，或輸入對方的帳號送出好友申請。','Share your handle or send a request using a friend’s handle.')}}</p>
  </template>
</div>
<form class="flow" @submit.prevent="submit" v-else>
  <div v-if="h.modal==='join'" class="segmented">
    <button type="button" v-for="(v,k) in {new:t('註冊','Register'),existing:t('已有帳號','Sign in'),guest:t('訪客','Guest')}" :class="{chosen:mode===k}" @click="mode=k;h.error=''">{{v}}</button>
  </div>
  <label v-if="h.modal==='join'&&mode!=='existing'">{{t('顯示名稱','Display name')}}<input v-model="name" required maxlength="24" autocomplete="nickname"></label>
  <template v-if="mode!=='guest'">
    <label>{{t('帳號','Handle')}}<input v-model="username" :readonly="passwordChange" autocomplete="username" required minlength="3" maxlength="32" placeholder="studio.name"></label>
    <label v-if="passwordChange">{{t('目前密碼','Current password')}}<input required v-model="current" type="password" autocomplete="current-password"></label>
    <label>{{passwordChange?t('新密碼','New password'):t('密碼','Password')}}<input v-model="password" type="password" required minlength="10" maxlength="256" :autocomplete="h.modal==='login'||mode==='existing'?'current-password':'new-password'" :placeholder="t('至少 10 個字元','At least 10 characters')"></label>
  </template>
  <small v-if="h.modal==='join'">{{t('這是一次性邀請。加入後能看到此空間的所有頻道與歷史訊息。','Invitations are single use and grant access to this space’s channels and past posts.')}}</small>
  <small v-else-if="h.modal==='register'">{{t('帳號保存在本機社群伺服器，與私人工作區的帳號分開。請使用獨立密碼。','Community logins are independent of the private workspace. Use a unique password.')}}</small>
  <button class="primary" :disabled="h.busy">{{h.modal==='login'?t('登入','Sign in'):h.modal==='join'?t('加入','Join'):passwordChange?t('更新密碼','Change password'):t('建立永久帳號','Create login')}}</button>
</form>
</template>
