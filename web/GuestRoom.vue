<script setup>
import {ref,computed,onMounted,onUnmounted,nextTick} from 'vue'
import {Users,Link2,X} from 'lucide-vue-next'
import ThemeSwitch from './ThemeSwitch.vue'
import MessageBox from './MessageBox.vue'
import {recipients} from './mentions'
import SharedFile from './SharedFile.vue'
import Face from './Face.vue'
import {faces} from './faces'
import RoomActivity from './RoomActivity.vue'
import TurnTools from './TurnTools.vue'
import ResearchLinks from './ResearchLinks.vue'
const requests=ref({})
import Readers from './Readers.vue'
import {usePresence} from './presence'
import RichMessage from './RichMessage.vue'
import Sources from './Sources.vue'
import {useFiles,useUpload} from './files'
import UploadProgress from './UploadProgress.vue'
const {upload,controls,submit,resumeHint,checkPending}=useUpload()
const st=ref(null),draft=ref(''),error=ref(''),busy=ref(false),log=ref(),editor=ref()
const {files,paste,pick,drop,remove,add}=useFiles(error,busy)
const pending=ref(false),denied=ref(false),name=ref(''),selfNamed=ref(false)
const older=ref([]),quote=ref(null),paging=ref(false),leaving=ref(false),ed=ref(null),word=ref(''),prior=ref(false)
let inviteKey=''
function sessionReturn(){sessionStorage.removeItem('pendingInvite');location.reload()}
function saveDraft(){
  if(!ticket)return
  try{sessionStorage.setItem('hub.guestDraft.'+ticket.slice(-16),draft.value)}catch{}
}
function restoreDraft(){
  try{draft.value=sessionStorage.getItem('hub.guestDraft.'+ticket.slice(-16))||''}catch{}
}
async function previous(){
  if(!st.value?.more||paging.value||reading||busy.value)return
  paging.value=true
  const height=log.value.scrollHeight
  try{
    const data=await api({action:'state',before:(older.value[0]||st.value.messages[0]).seq})
    if(!st.value)return
    older.value=[...data.messages,...older.value];st.value.more=data.more
    await nextTick()
    if(log.value)log.value.scrollTop+=log.value.scrollHeight-height
  }catch(e){error.value=e.message}finally{paging.value=false}
}
async function leave(){
  if(!leaving.value){leaving.value=true;return}
  busy.value=true;version++
  try{
    await api({action:'leave'})
    draft.value='';saveDraft();ticket='';st.value=null;older.value=[];denied.value=true;quote.value=null;files.value=[];prior.value=false
    try{for(const k of ['groupTicket','groupKey','pendingInvite'])sessionStorage.removeItem(k)}catch{}
  }catch(e){error.value=e.message}finally{busy.value=false}
}
function confirmErase(){if(window.confirm('確定刪除這則訊息？'))revise(true)}
async function revise(remove){
  busy.value=true;version++
  try{
    const m=ed.value
    await api({action:remove?'erase':'amend',id:m.id,body:word.value,original:m.body,rev:st.value.rev})
    older.value=[];ed.value=null;quote.value=null;await show(await api({action:'state'}))
  }catch(e){error.value=e.message}finally{busy.value=false}
}
let invite='',ticket='',timer,reading=false,version=0,sent,disposed=false
const allowed=computed(()=>st.value?.agents.filter(a=>a.access!=='deny')||[])
const deniedTarget=computed(()=>targets.value.some(a=>a.access==='deny'))
const targets=computed(()=>recipients(draft.value,st.value?.agents||[]))
async function api(data){
  const headers={'Content-Type':'application/json','X-Agent-Hub':'1'}
  if(ticket)headers.Authorization='Bearer '+ticket
  const res=await fetch('/hub/class',{method:'POST',headers,body:JSON.stringify(data),signal:AbortSignal.timeout(data.upload?115000:data.files?.length?70000:25000)})
  if(data.action==='file'&&res.ok)return res.blob()
  const obj=await res.json().catch(()=>{if(data.upload)throw Error('未收到送出確認，請按重試核對');return {}})
  if(!res.ok){
    if(res.status===403&&data.action!=='file'){
      denied.value=true;st.value=null;ticket='';pending.value=false;older.value=[];quote.value=null
      try{sessionStorage.removeItem('pendingInvite');if(data.action!=='join'){sessionStorage.removeItem('groupTicket');prior.value=false}else prior.value=!!sessionStorage.getItem('groupTicket')}catch{}
    }
    throw Error(obj.error||'無法連線')
  }
  return obj
}
const presence=usePresence(log,()=>st.value?'joined':'',()=>!busy.value&&!denied.value,(_,d)=>api({action:'presence',...d}))
const getFile=id=>api({action:'file',id})
async function show(data,force=false){
  const l=log.value,scroll=force||!l||l.scrollHeight-l.scrollTop-l.clientHeight<120
  if(denied.value||disposed)return
  if(data.unchanged)return
  if(data.versions){
    const known=new Map([...(st.value?.messages||[]),...data.messages].map(m=>[m.id,m]))
    data.messages=Object.keys(data.versions).map(id=>known.get(id)).filter(Boolean).sort((a,b)=>a.seq-b.seq)
  }
  if(older.value.length&&st.value&&data.messages.length){
    const first=data.messages[0].seq
    if(first>st.value.messages.at(-1)?.seq)older.value=[]
    else{
      older.value=[...older.value,...st.value.messages.filter(m=>m.seq<first)]
      data.more=st.value.more
    }
  }
  st.value=data;faces.name=data.host||'';document.title=data.title
  await nextTick()
  if(scroll&&log.value)log.value.scrollTop=log.value.scrollHeight
}
async function refresh(){
  if(!ticket||disposed||busy.value||reading||paging.value)return
  const v=version
  reading=true
  try{
    const data=await api({action:'state',since:st.value?.version,known:st.value?.versions||{}})
    if(v===version){await show(data);if(error.value==='正在重新連線…')error.value=''}
  }catch{if(!denied.value)error.value='正在重新連線…'}
  finally{reading=false}
}
async function join(){
  if(busy.value)return
  busy.value=true;error.value=''
  try{
    ticket=(await api({action:'join',token:invite,...(selfNamed.value?{name:name.value.trim()}:{})})).ticket
    pending.value=false;invite=''
    try{sessionStorage.removeItem('pendingInvite');sessionStorage.setItem('groupTicket',ticket);sessionStorage.setItem('groupKey',inviteKey);restoreDraft()}catch{}
    history.replaceState(null,'','/')
  }catch(e){error.value=e.message}finally{busy.value=false}
  await refresh()
}
async function send(){
  if(!st.value||busy.value||deniedTarget.value||(!draft.value.trim()&&!files.value.length))return
  presence.stop();version++;busy.value=true;error.value=''
  const body=draft.value,tools=requests.value,signature=JSON.stringify([body,tools,quote.value?.id,files.value.map(f=>f.key)])
  if(sent?.signature!==signature)sent={signature,id:crypto.randomUUID().replaceAll('-','')}
  try{
    const rev=st.value.rev
    const data=await submit('',ticket,files.value,sent.id,parts=>api({action:'send',rev,body,parent:quote.value?.id||null,requests:tools,...parts}))
    if(data.cancelled){sent=null;return}
    if(draft.value===body&&!data.alreadyPosted)draft.value=''
    sent=null;files.value=[];requests.value={};quote.value=null;saveDraft()
    await show(data.alreadyPosted?await api({action:'state'}):data,true)
    if(data.alreadyPosted)error.value='上次其實已經送到，沒有重複送出。'
    editor.value?.focus()
  }catch(e){error.value=e.message}finally{busy.value=false}
}
onMounted(async()=>{
  invite=location.hash.slice(1)
  try{
    const incoming=!!invite
    invite=invite||sessionStorage.getItem('pendingInvite')||''
    if(invite){
      inviteKey=Array.from(new Uint8Array(await crypto.subtle.digest('SHA-256',new TextEncoder().encode(invite)))).join('-')
      prior.value=!!sessionStorage.getItem('groupTicket')
      if(prior.value&&sessionStorage.getItem('groupKey')===inviteKey){
        ticket=sessionStorage.getItem('groupTicket');invite='';sessionStorage.removeItem('pendingInvite')
      }else sessionStorage.setItem('pendingInvite',invite)
      if(incoming)history.replaceState(null,'','/')
    }else ticket=sessionStorage.getItem('groupTicket')
  }catch{}
  selfNamed.value=!!invite?.startsWith('room.')
  pending.value=!!invite;denied.value=!ticket&&!invite
  if(ticket){restoreDraft();void checkPending(ticket);await refresh()}
  if(!disposed)timer=setInterval(refresh,2000)
})
onUnmounted(()=>{disposed=true;clearInterval(timer)})
</script>
<template>
<main class="guest-room">
  <header><Users/><strong class="crop">{{st?.title||'共享聊天室'}}</strong><span class="push"></span><button v-if="st" class="flat" @click="leave" :disabled="busy">{{leaving?'確認離開':'離開'}}</button><button class="flat" v-if="leaving&&st" @click="leaving=false">取消</button><ThemeSwitch/></header>
  <div v-if="!st" class="empty entry">
    <div class="note-intro"><Link2/></div>
    <h2>{{denied?'需要新的邀請':pending?'加入聊天室':'正在連線'}}</h2>
    <template v-if="pending&&!denied">
      <p>你只會看到加入後的訊息。你分享的附件，其他成員也能下載。</p>
      <form @submit.prevent="join">
        <label v-if="selfNamed">顯示名稱<input required maxlength="36" autocomplete="nickname" v-model="name" placeholder="大家會看到這個名字"></label>
        <button class="primary" :disabled="busy||(selfNamed&&!name.trim())">加入聊天室</button>
      </form>
    </template>
    <button class="flat" v-if="prior" @click="sessionReturn">回到原聊天室</button>
    <p v-if="denied">連結已失效，請向邀請你的人要新的連結。</p>
    <p v-else-if="error" role="alert">{{error}}</p>
  </div>
  <template v-else>
    <div class="room-roster"><span>{{st.host}}</span><span v-for="p in st.people" :key="p">{{p}}{{st.me===p?'（你）':''}}</span><span v-for="a in st.agents" :key="a.id" :class="{muted:a.access==='deny'}">@{{a.name}}（{{a.note}}）</span></div>
    <div class="thread" ref="log">
      <div class="empty entry" v-if="!st.messages.length"><div class="note-intro"><Users/></div><h2>嗨，{{st.me}}</h2><p>{{allowed.length?'輸入訊息，或用 @ 問 Agent。':'還沒有訊息。'}}</p></div>
      <div v-else class="log" role="log" aria-label="聊天室訊息">
        <button class="flat" :disabled="paging||busy" v-if="st.more" @click="previous">載入較早訊息</button>
        <div v-for="m in [...older,...st.messages]" :key="m.id" class="msg" :data-ack="m.canRead?m.id:null" :class="{mine:m.mine}">
          <Face :who="m.author===st.host?'me':m.bot?m.author.split(' ')[0].toLowerCase():'guest'"/>
          <div class="content">
            <div class="meta">{{m.author}} <time>{{new Date(m.ts).toLocaleTimeString('zh-TW',{hour:'2-digit',minute:'2-digit',hour12:false})}}</time><small v-if="m.edited&&!m.deleted">已編輯</small>
            <button v-if="!m.deleted" :disabled="busy" @click="quote=m;editor?.focus()">回覆</button>
            <button v-if="m.mutable&&m.mine&&!m.deleted&&!m.files.length" :disabled="busy" @click="ed=m;word=m.body">編輯</button>
            </div>
            <div v-if="m.quote" class="quote"><b>{{m.quote.author}}</b> {{m.quote.body}}</div>
            <div v-if="m.body!=='〔附件〕'||!m.files.length" class="bubble"><RichMessage :body="m.body"/></div>
            <SharedFile v-for="f in m.files" :key="f.id" :file="f" :fetch-file="getFile"/>
            <ResearchLinks :links="m.links"/>
            <small v-for="q in m.toolPending" :key="q.agent">{{q.agent}} 想使用「{{q.name}}」，等 {{st.host}} 同意</small>
            <small v-if="m.reviewing?.length">{{m.reviewing.join('、')}} 已回答，等 {{st.host}} 看過</small>
            <Sources v-if="m.sources?.length" :items="m.sources"/>
            <Readers :message="m"/>
            <small v-if="m.pending.length">等 {{st.host}} 同意 {{m.pending.join('、')}} 回答</small>
            <small v-if="m.declined">有些提問沒有送出或沒有完成</small>
          </div>
        </div>
      </div>
    </div>
    <div class="dock" @input="e=>{presence.edit(e);nextTick(saveDraft)}" @focusout="presence.blur">
      <RoomActivity :typing="st.typing" :processing="st.processing"/>
      <div v-if="error" role="alert" class="warn">{{error}}<button @click="error=''"><X/></button></div>
      <div v-if="resumeHint&&!files.length" class="hint">有未完成的附件，依原順序選回相同檔案並送出即可續傳。</div>
      <UploadProgress v-if="upload&&(busy||files.length)" :state="upload" :controls="controls" @retry="send" @dismiss="upload=null;error=''"/>
      <TurnTools v-model="requests" guest :busy="busy" :members="allowed" :tools="st.tools" :targets="targets.map(a=>a.id)"
        @mention="a=>{draft='@'+a.name+' '+draft;editor?.focus()}"/>
      <div class="hint" v-if="quote">回覆 {{quote.author}}：{{quote.body.slice(0,55)}} <button @click="quote=null">取消</button></div>
      <div class="warn" v-if="ed"><textarea v-model="word" maxlength="2000"/><button @click="revise(false)" :disabled="busy">儲存</button><button @click="confirmErase">刪除</button><button @click="ed=null">取消</button></div>
      <MessageBox voice @voice="file=>add([file])" ref="editor" label="聊天室訊息" v-model="draft" :limit="2000" :files="files" :busy="busy"
        :members="allowed" :disabled="deniedTarget||(!draft.trim()&&!files.length)" placeholder="輸入訊息"
        :notice="targets.length?'朋友可下載原檔，依提問權限和 Agent 設定提供內容。':'附件只分享給已加入的朋友。'"
        @send="send" @paste="paste" @pick="pick" @drop="drop" @remove="remove"/>
      <div v-if="targets.length" class="hint">{{targets.map(a=>a.name+'（'+a.note+'）').join('　')}}</div>
    </div>
  </template>
</main>
</template>
<style scoped>
.guest-room{height:100dvh}.guest-room header strong{font-size:18px;min-width:0}
.entry{max-width:410px;gap:15px;padding:22px}.entry p{line-height:1.8}
.entry form{display:grid;gap:14px;width:100%;max-width:300px}
.entry label{display:grid;gap:6px;text-align:left;font-size:13px;color:var(--muted)}
.entry label input{width:100%;padding:10px 13px;font-size:16px;color:var(--ink);background:var(--paper);border:1px solid var(--border);border-radius:10px}
.entry .primary{padding:11px 24px;border-radius:12px}
.guest-room .content small{margin-top:6px}
</style>
