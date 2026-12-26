<script setup>
import {computed,onMounted,ref} from 'vue'
import {X,Search,Copy,ChevronRight,Check,Plus,ArrowRight,Crown,Trash2,SlidersHorizontal,UserPlus,ShieldCheck,Languages,Moon,Sun,TriangleAlert} from 'lucide-vue-next'
import HubDesk from './HubDesk.vue'
import Accounts from './Accounts.vue'
import Providers from './Providers.vue'
import {authenticate,roles} from './hub.js'
import Avatar from './Avatar.vue'
import Art from './Art.vue'
import {h,t,open,close,act,copy,who,locate,preset,templates,edit,editAgent,makeInvite,toast,switchSpace,iconSrc,send} from './hub.js'
const f=computed(()=>h.form)
const kind=computed(()=>h.modal)
const titles=computed(()=>({providers:t('模型與連接器','Models & connections'),register:h.me?.handle?t('更改密碼','Change password'):t('設定永久帳號','Create a login'),friends:t('好友與私訊','Friends & messages'),login:t('登入社群','Community sign in'),create:t('建立空間','New space'),spaces:t('切換空間','Spaces'),channel:t('新增頻道','New channel'),search:t('搜尋訊息','Search messages'),join:t('加入社群','Join a space'),invite:t('邀請成員','Invite someone'),agent:t('設定 AI 夥伴','Agent settings'),members:t('成員與權限','Members & access'),account:t('個人設定','Your profile'),task:t('新增任務','New task'),poll:t('新投票','New poll'),confirm:t('確認傳給模型','Send to model?'),pins:t('釘選訊息','Pinned messages'),about:'Agent Hub'}))
const behaviors=computed(()=>({brief:t('討論摘錄','Recent highlights'),color:t('插畫配色','Art palette'),todo:t('任務與投票','Tasks and votes'),model:t('外部模型','Model endpoint')}))
const results=computed(()=>h.space?.channels.flatMap(c=>c.messages.filter(m=>kind.value==='pins'?(c.id===h.channel&&m.pinned):m.body.toLowerCase().includes((f.value.q||'').toLowerCase().trim())).map(m=>({m,c}))).sort((a,b)=>b.m.time-a.m.time).slice(0,60))
const dialog=ref(null)
onMounted(()=>dialog.value?.querySelector('input:not([type="checkbox"]),textarea')?.focus())
function submit(){
  const v=f.value
  const run=(op,data)=>act(op,data,close)
  switch(kind.value){
    case 'channel':return run('channel',{name:v.name})
    case 'create':return run('create',{name:v.name,layout:preset(v.view)})
    case 'account':return run('rename',{name:v.name})
    case 'agent':return run('agent',{agent:{...v,provider:v.provider==='env'?null:v.provider}})
    case 'task':return run('addTask',{text:v.text})
    case 'poll':return run('poll',v)
    case 'confirm':return send(v.target.id)
  }
}
function leave(){if(!['join','login'].includes(kind.value))close()}
</script>
<template>
<div class="shade modalScreen" @click.self="leave">
  <HubDesk v-if="kind==='native'&&h.native&&h.operator"/>
  <button v-else-if="kind==='art'" @click="close" class="lightbox"><Art :image="f.image"/><X/></button>
  <section v-else class="dialog" role="dialog" aria-modal="true" :aria-label="titles[kind]" ref="dialog">
    <header><img v-if="['join','about'].includes(kind)" src="/orbit.svg" width="32"><h2>{{titles[kind]}}</h2><button v-if="!['join','login'].includes(kind)" class="icon" aria-label="Close" @click="close"><X/></button></header>
    <Accounts v-if="['friends','register','login','join','members'].includes(kind)"/>
    <Providers v-else-if="kind==='providers'&&h.operator"/>
    <div v-else-if="kind==='about'" class="flow"><b>Community · 0.2</b>
      <p>{{t('Community 使用獨立的社群帳號與資料庫。私人工作區只會在站長的私人面板中顯示。','This local community has its own accounts and conversations. Private conversations are only visible to the owner.')}}</p>
      <p>{{t('本機助手使用內建規則。已連接的模型及私人工作區會在確認後送出，兩者的對話範圍不同。','Local helpers use rules. Model and the private workspace actions require confirmation.')}}</p>
      <button class="primary" @click="close">{{t('回到空間','Back to space')}}</button>
    </div>
    <div v-else-if="kind==='invite'" class="flow">
      <p>{{t('分享這個連結，讓另一個瀏覽器加入','Share this link to join')}} <b>{{h.space.name}}</b> {{t('的所有頻道，包含既有訊息。','including existing messages in every channel.')}}</p>
      <div class="copyLine"><input readonly :value="f.link" @focus="$event.target.select()"><button class="primary" :disabled="!f.link" @click="copy(f.link)"><Copy :size="16"/>{{t('複製','Copy')}}</button></div>
      <small>{{t('一次有效 · 30 分鐘後失效 · 本機網址只能在同一台電腦使用','Single use · 30 minutes · Local addresses only work on this device')}}</small>
      <button class="secondary" @click="open('members')">{{t('設定成員與助手權限','Manage access')}}</button>
    </div>
    <div v-else-if="kind==='spaces'" class="flow">
      <button class="result" v-for="s in h.spaces" @click="switchSpace(s.id)"><b>{{s.name}}</b><Check :size="16" v-if="s.id===h.space.id"/></button>
      <button v-if="h.operator||h.me.handle" class="secondary" @click="open('create',{name:'',view:'chat'})"><Plus :size="17"/>{{t('建立空間','New space')}}</button>
      <button v-if="h.admin" class="secondary" @click="open('members')"><ShieldCheck :size="17"/>{{t('成員與權限','Access')}}</button>
      <button v-if="h.admin" class="primary" @click="edit"><SlidersHorizontal :size="17"/>{{t('自訂空間','Customize')}}</button>
    </div>
    <div v-else-if="kind==='search'||kind==='pins'" class="flow">
      <input v-if="kind==='search'" v-model="f.q" :placeholder="t('搜尋空間內的所有頻道','Search all channels')">
      <div class="resultList"><button v-for="{m,c} in results" class="result" :key="m.id" @click="locate(m,c.id)"><div><small># {{c.name}} · {{who(m.author).name}}</small><p>{{m.body||t('插畫','Art')}}</p></div><ChevronRight :size="17"/></button><p v-if="!results.length">{{t('找不到相符的訊息','No matches')}}</p></div>
    </div>
    <form v-else class="flow" @submit.prevent="submit">
      <label v-if="['join','channel','create','account','agent'].includes(kind)">
        {{kind==='agent'?t('助手名稱，不含空格','Agent name, no spaces'):kind==='create'?t('空間名稱','Space name'):kind==='channel'?t('頻道名稱','Channel name'):t('顯示名稱','Display name')}}
        <input v-model="f.name" required :maxlength="kind==='agent'?20:kind==='create'?28:24">
      </label>
      <template v-if="kind==='join'"><p>{{t('此邀請僅限使用一次。加入後可查看這個空間內的頻道及歷史訊息。','This invitation is single-use. Members can see all channels and their history.')}}</p></template>
      <template v-if="kind==='account'">
        <small v-if="h.me.handle">@{{h.me.handle}} · {{roles()[h.me.role]}}</small>
        <button type="button" class="secondary" @click="open('register')">{{h.me.handle?t('更改密碼','Change password'):t('設定永久帳號','Create a login')}}</button>
        <button type="button" v-if="h.me.handle&&!h.embedded" class="secondary" @click="authenticate('logout')">{{t('登出','Sign out')}}</button>
        <button type="button" class="secondary" @click="h.en=!h.en"><Languages :size="16"/>{{t('English','繁體中文')}}</button>
        <button type="button" class="secondary" @click="h.dark=!h.dark"><Sun v-if="h.dark" :size="16"/><Moon v-else :size="16"/>{{t('切換深淺色','Toggle theme')}}</button>
      </template>
      <template v-if="kind==='create'">
        <div class="layouts"><button type="button" v-for="(v,key) in templates" :key="key" :class="{chosen:f.view===key}" @click="f.view=key">{{v[Number(h.en)]}}</button></div>
        <small>{{t('新空間會從空白頻道開始，不會複製訊息或成員。','Starts empty. No messages or members are copied.')}}</small>
      </template>
      <template v-if="kind==='agent'">
        <div class="portraitList"><button v-for="icon in ['nova','pixel','echo']" :class="{chosen:icon===f.icon}" type="button" @click="f.icon=icon" :aria-label="icon"><Avatar :icon="icon"/></button></div>
        <label>{{t('功能','Behavior')}}<select v-model="f.behavior"><option v-for="(v,k) in behaviors" :value="k" :disabled="k==='model'&&!(h.model||h.providers.length)">{{v}}</option></select></label>
        <label v-if="f.behavior==='model'">{{t('模型連線','Model connection')}}<select v-model="f.provider" required><option v-if="h.model" value="env">ENV · {{h.model}}</option><option v-for="p in h.providers" :value="p.id">{{p.name}} · {{p.model}}</option></select></label>
        <button type="button" class="softLink" v-if="h.operator" @click="open('providers')">{{t('管理連接器','Manage connections')}}</button>
        <label>{{f.behavior==='model'?t('公開角色指令','Public role prompt'):t('助手介紹','Description')}}<textarea rows="3" required v-model="f.description" maxlength="320"></textarea></label>
        <small>{{f.behavior==='model'?t('角色指令對空間成員可見，請勿填入金鑰。','Role prompts are visible to members.'):t('本機助手依規則運作。可以透過連接器使用外部模型。','Local helpers use built-in rules. Configure a model on the server to enable it.')}}</small>
      </template>
      <label v-if="kind==='task'">{{t('任務內容','Task')}}<input v-model="f.text" maxlength="110" required></label>
      <template v-if="kind==='poll'">
        <label>{{t('投票問題','Question')}}<input required v-model="f.title" maxlength="72"></label>
        <input v-for="(o,i) in f.options" :key="i" v-model="f.options[i]" :placeholder="t('選項 ','Option ')+(i+1)" required maxlength="32">
        <button v-if="f.options.length<5" class="secondary" type="button" @click="f.options.push('')">{{t('增加選項','Add option')}}</button>
        <small v-if="h.room.poll">{{t('新投票會取代這個頻道原有的投票與票數。','This replaces the previous poll and its votes.')}}</small>
      </template>
      <template v-if="kind==='confirm'"><p>{{t('只傳送以下文字和助手角色指令至','Send only this message and the agent role to')}} {{f.config?.model||h.model}} {{t('。可能產生費用。','This may incur charges.')}}</p><small>{{f.config?.url}}</small><p class="confirmation">{{f.target.description}}</p><p class="confirmation">{{h.draft}}</p><small>{{t('這個頻道的成員都能看到問題和回答。','Everyone in this channel will see your question and the reply.')}}</small></template>
      <div class="buttons"><button type="button" v-if="kind!=='join'" class="secondary" @click="close">{{t('取消','Cancel')}}</button><button class="primary" type="submit" :disabled="h.busy">{{kind==='join'?t('加入','Join'):kind==='confirm'?t('確認送出','Send'):['agent','account'].includes(kind)?t('儲存','Save'):t('建立','Create')}}</button></div>
    </form>
    <p class="error" v-if="h.error" role="alert">{{h.error}}</p>
  </section>
</div>
</template>
