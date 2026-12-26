<script setup>
import {onMounted} from 'vue'
import Canvas from './Canvas.vue'
import {design,privateHub} from './hub.js'
import {Orbit, Contact, Cable, PanelsTopLeft} from 'lucide-vue-next'
import {Hash, Plus, Search, ChevronDown, Settings2, Sun, Moon, Menu, PanelRight, UserPlus, Pencil, SlidersHorizontal, Sparkles, LayoutGrid, Earth, Telescope, Mountain, Layers3, ArrowLeft, X, Languages, CircleHelp, MessageCircle, Paintbrush, Users} from 'lucide-vue-next'
import Avatar from './Avatar.vue'
import Conversation from './Conversation.vue'
import Panels from './Panels.vue'
import Dialogs from './Dialogs.vue'
import {h,t,start,switchSpace,selectRoom,mention,edit,editAgent,makeInvite,open,close,colors,templates} from './hub.js'
const newSpace=()=>open('create',{name:'',view:'chat'})
onMounted(()=>{
  if(!h.embedded)start().then(()=>{
    if(h.admin&&new URLSearchParams(location.search).get('studio')==='1'){
      design()
      history.replaceState(null,'',location.pathname)
    }
  })
  window.addEventListener('keydown',e=>{
    if(!h.active||h.embedded&&document.querySelector('.shell.open,.shell .veil,dialog[open]'))return
    if(e.key==='Escape'&&!['join','login'].includes(h.modal)){
      if(h.modal||h.drawer||h.reaction)close()
      else if(h.fullWidget)h.fullWidget=''
      else {h.editor=null;h.canvasEditing=false}
    }
    if((e.ctrlKey||e.metaKey)&&e.key.toLowerCase()==='k'&&h.space){
      e.preventDefault();open('search',{q:''})
    }
  })
})
</script>
<template>
<div class="community" :class="{dark:h.dark,dense:h.layout.compact,reverse:h.layout.side==='left',noSide:!h.editor&&(h.hidePanels||!h.layout.panels.length),editing:h.editor&&!h.canvasEditing,canvasMode:h.canvas,arranging:h.canvasEditing}" :style="{'--accent':colors[h.layout.color]}" @click="h.reaction=''">
  <template v-if="h.space">
    <div v-if="h.drawer" class="shade navigationShade" @click="close"></div>
    <div class="nav" v-if="!h.embedded" :class="{shown:h.drawer==='nav'}">
      <nav class="rail" v-if="!h.embedded">
        <button class="brand" aria-label="Agent Hub" @click="open('about')" title="Agent Hub"><img src="/orbit.svg" alt="Agent Hub"></button>
        <span class="rule"></span>
        <button v-for="s in h.spaces" :key="s.id" class="server" :class="[s.icon,{active:s.id===h.space.id}]" :title="s.name" :aria-label="s.name" :aria-pressed="s.id===h.space.id" @click="switchSpace(s.id)">
          <svg v-if="s.icon==='chat'" viewBox="0 0 36 36" width="30" height="30" fill="none" stroke="currentColor" stroke-width="2.1"><circle cx="18" cy="18" r="10.5" fill="currentColor" fill-opacity=".23"/><ellipse cx="18" cy="18" rx="17" ry="4.3" transform="rotate(-33 18 18)"/><path d="M7 3v6M4 6h6M29 26v5M26 28.5h6"/></svg>
          <Layers3 v-else-if="s.icon==='board'" :size="23"/><Mountain v-else :size="23"/>
        </button>
        <button v-if="h.operator||h.me.handle" class="createSpace" :title="t('建立空間','New space')" :aria-label="t('建立空間','New space')" @click="newSpace"><Plus/></button>
        <div class="fill"></div>
        <button class="railUtil" @click="open(h.me.handle?'friends':'register')" :title="t('好友與私訊','Friends')" aria-label="Friends"><Contact/></button>
        <button class="railUtil" @click="open('providers')" v-if="h.operator" :title="t('模型與連接器','Models')" aria-label="Providers"><Cable/></button>
        <button class="railUtil" @click="h.en=!h.en" :aria-label="t('English','繁體中文')" :title="t('English','繁體中文')"><Languages/></button>
        <button class="railUtil" @click="h.dark=!h.dark" :title="t('切換深淺色','Toggle theme')" :aria-label="t('切換深淺色','Toggle theme')"><Sun v-if="h.dark"/><Moon v-else/></button>
      </nav>
      <aside class="sidebar">
        <button class="spaceTitle" @click="open('spaces')"><strong>{{h.editor?.name||h.space.name}}</strong><ChevronDown :size="17"/></button>
        <div class="sidebarBody">
          <button class="searchbox" @click="open('search',{q:''})"><Search :size="16"/>{{t('搜尋訊息','Search')}}<kbd>Ctrl K</kbd></button>
          <div class="sectionTitle">{{t('文字頻道','Channels')}}<button v-if="h.admin" :aria-label="t('新增頻道','New channel')" @click="open('channel',{name:''})"><Plus :size="17"/></button></div>
          <button v-for="c in h.space.channels" :key="c.id" class="channel" :class="{selected:c.id===h.channel}" @click="selectRoom(c.id)"><Hash :size="18"/><span>{{c.name}}</span></button>
          <div v-if="h.native&&h.embedded" class="sectionTitle">{{t('私人 AI','Private AI')}}<Orbit :size="15"/></div>
          <button v-if="h.native&&h.embedded" v-for="(name,key) in h.privateAgents" :key="key" class="channel privateAgent" @click="privateHub(key,'')">
            <component :is="'DeskFace'" :who="key" width="28" height="28"/><span>{{name}}</span>
          </button>
          <div class="sectionTitle" v-if="h.owner||h.space.agents.length">{{t('空間助手','Space agents')}}<button v-if="h.owner" :aria-label="t('新增助手','New agent')" @click="editAgent()"><Plus :size="17"/></button></div>
          <button v-if="h.owner&&!h.space.agents.length" class="channel" @click="editAgent()"><Plus :size="17"/>{{t('設定助手','Set up an agent')}}</button>
          <div v-for="a in h.space.agents" :key="a.id" class="agentRow">
            <button @click="mention(a)" :title="'@'+a.name"><Avatar v-bind="a"/><span>{{a.name}}</span><small>{{a.behavior==='model'?'AI':t('本機','Local')}}</small></button>
            <button v-if="h.owner" class="modify" :aria-label="t('編輯','Edit')+a.name" @click="editAgent(a)"><Pencil :size="14"/></button>
          </div>
          <div class="sectionTitle" v-if="h.operator">{{t('私人工作區','Private')}}</div>
          <button v-if="h.native" class="channel launchHub" @click="open('native')"><Orbit :size="18"/>{{t('AI 對話','AI chats')}}</button>
          <button v-if="h.operator" class="channel launchProvider" @click="open('providers')"><Cable :size="18"/>{{t('模型與連接器','Model settings')}}</button>
          <button class="channel" @click="open(h.me.handle?'friends':'register')"><Contact :size="18"/>{{t('好友與私訊','Friends')}}</button>
          <button v-if="h.admin" class="custom" @click="edit"><SlidersHorizontal :size="17"/>{{t('自訂空間','Customize')}}</button>
        </div>
        <button class="account" @click="open('account',{name:h.me.name})">
          <Avatar :icon="h.owner?'owner':'guest'" :name="h.me.name"/>
          <div><b>{{h.me.name}}</b><small><i class="indicator" :class="{bad:h.network}"></i>{{h.network?t('重新連線中','Reconnecting'):t('線上','Online')}}</small></div><Settings2 :size="18"/>
        </button>
      </aside>
    </div>
    <main class="stage">
      <header class="roomBar">
        <button v-if="!h.embedded" class="icon menu" :aria-label="t('空間選單','Spaces')" @click="h.drawer='nav'"><Menu/></button>
        <Hash class="hash"/><h1>{{h.room.name}}</h1>
        <span class="demoTag" v-if="h.space.examples.length">{{t('範例空間','Demo space')}}</span>
        <div class="fill"></div>
        <button class="icon inline-search" v-if="h.embedded" @click="open('search',{q:''})" aria-label="搜尋社群訊息" title="搜尋社群訊息"><Search/></button>
        <button v-if="!h.embedded" class="icon topSearch" @click="open('search',{q:''})" :aria-label="t('搜尋','Search')"><Search/></button>
        <button v-if="!h.embedded&&h.admin&&!h.canvasEditing" class="designTop" @click="design" :title="t('自由排版','Design canvas')"><PanelsTopLeft :size="17"/><span>{{t('自由排版','Design')}}</span></button>
        <button class="invite" v-if="h.admin&&!h.embedded&&!h.canvasEditing" @click="makeInvite"><UserPlus :size="17"/><span>{{t('邀請','Invite')}}</span></button>
        <button class="icon editToggle" v-if="h.admin&&!h.canvasEditing" @click="edit" :aria-label="t('自訂空間','Customize')"><SlidersHorizontal/></button>
        <button v-if="!h.canvas&&h.layout.panels.length" class="icon sideToggle" aria-label="Toggle panels" @click="h.hidePanels=!h.hidePanels"><PanelRight/></button>
        <button class="icon smallSide" v-if="!h.canvas&&h.layout.panels.length" :aria-label="t('頻道資訊','Room details')" @click="h.drawer='side'"><PanelRight/></button>
      </header>
      <Canvas v-if="h.canvas" :key="h.space.id+(h.canvasEditing?'edit':'view')"/>
      <Conversation v-else :key="h.chatKey"/>
    </main>
    <Panels v-if="!h.canvas||h.editor&&!h.canvasEditing"/>
  </template>
  <div v-else-if="!h.modal" class="welcome"><img width="52" src="/orbit.svg"><h2>Agent Hub</h2><p v-if="h.me?.handle">{{t('還沒有加入任何空間。','No spaces yet.')}}</p><p v-else>{{h.error||t('正在開啟空間…','Opening your space…')}}</p><button v-if="h.me?.handle" class="primary" @click="newSpace">{{t('建立第一個空間','Create your space')}}</button><button v-if="h.error" class="primary" @click="start">{{t('重新連線','Reconnect')}}</button></div>
  <Dialogs v-if="h.modal" :key="h.modal"/>
  <div v-if="h.toast" class="toast" role="status">{{h.toast}}</div>
</div>
</template>
