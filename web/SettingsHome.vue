<script setup>
import {computed,nextTick,onMounted,ref,watch} from 'vue'
import {Search,X,ChevronRight,ChevronDown,SlidersHorizontal,MessagesSquare,Smartphone,HardDrive,PanelTop,
 Languages,Palette,Volume2,VolumeX,Inbox,Users,FolderTree,LayoutTemplate,GitBranch,PanelsTopLeft,
 Activity,Orbit,Cable,Wrench,Plug,Puzzle,UserPlus,Bookmark,Files,Trash2,ListChecks,FlaskConical} from 'lucide-vue-next'
import {tr,english,setEnglish} from './language'
import Face from './Face.vue'
import ThemeSwitch from './ThemeSwitch.vue'
import {sizeLabel} from './files'

const p=defineProps({meta:Object,community:Boolean,social:Object,designTarget:String,names:Function,outside:Object,trash:Number,
  current:String,filter:String,error:String})
const emit=defineEmits(['close','view','setting','sound','select','filter'])
const search=ref(null),scroll=ref(null),root=ref(null)
const term=computed(()=>p.filter.trim().toLocaleLowerCase())
const doors=kind=>{
 const status=p.outside?.[kind]
 if(!status)return tr('關閉','Off')
 return status==='open'?tr('已開啟','On'):status==='opening'?tr('開啟中','Starting'):tr('待處理','Check')
}
const option=(key,icon,zh,en,desc='',descEn='',extra={})=>({
  key,icon,title:tr(zh,en),desc:tr(desc,descEn),lookup:[zh,en,desc,descEn,extra.keywords].join(' ').toLowerCase(),...extra
})
const groups=computed(()=>[
 {id:'general',icon:SlidersHorizontal,title:tr('一般','General'),items:[
   p.community&&option('profile',null,p.names('me'),p.names('me'),'個人資料、頭像與授權','Profile, avatar and permissions',{keywords:'名稱 稱呼 帳號 個人 登入 同意 風險 授權 permission profile account nickname'}),
   option('language',Languages,'語言','Language','','',{keywords:'繁體中文 英文 english 中文'}),
   option('theme',Palette,'外觀','Appearance','','',{keywords:'主題 深色 淺色 暗色 亮色 跟隨系統 dark light system theme'}),
   option('sound',p.meta.sound?Volume2:VolumeX,'訊息提示音','Message sounds','收到新訊息時播放提示音','Play a sound when a message arrives',{keywords:'音效 通知 通知聲 靜音 mute notification'}),
   p.designTarget&&option('layout',PanelsTopLeft,'自訂版面','Customize layout','調整欄位、元件和配色','Arrange panels and change the accent color',{keywords:'自由排版 顏色 layout'})
 ]},
 {id:'chats',icon:MessagesSquare,title:tr('聊天與社群','Chats & social'),items:[
   p.social&&option('sources',Inbox,'通知來源與同步狀態','Sources & sync status','管理 LINE、Instagram、Messenger 和 Threads','Manage LINE, Instagram, Messenger and Threads',{keywords:'IG 收件匣 同步 登入 login sync 配對 啟動 startup'}),
   p.community&&option('demoInbox',FlaskConical,'示範模式','Demo mode','用範例來訊體驗社群收件匣','Try the social inbox with sample messages',{keywords:'demo sample 免登入 試用'}),
   p.community&&option('friends',Users,'好友與私訊','Friends and messages','管理社群好友與對話','Manage friends and direct messages'),
   option('organize',FolderTree,'分類與置頂','Organize chats','變更聊天室分類、順序與置頂','Edit categories, order and pins',{keywords:'排序 釘選'}),
   option('templates',LayoutTemplate,'聊天室範本','Chat templates','儲存常用成員、工具與回答方式','Reuse agents, tools and instructions',{view:true}),
   option('tree',GitBranch,'對話分支','Chat branches','查看原始對話與分支','Find a conversation and its branches',{view:true})
 ]},
 {id:'ai',icon:Wrench,title:tr('AI 與工具','AI & tools'),items:[
   p.community&&option('extensions',Puzzle,'擴充中心','Extensions','管理通訊平台、跨平台聯絡人與 Agent','Manage messaging connectors, linked people and agents',{keywords:'擴充 聯絡人 外掛 extension connector plugin sdk people'}),
   option('dot',Plug,'Agent 連線','Agent connections','登入、重新連線或管理私人 AI','Connect and manage private AI chats',{keywords:'登入 帳號 Claude Codex Dot Duet Muse Neon'}),
   option('health',Activity,'Agent 狀態','Agent status','檢查服務狀態與執行中的工作','Check availability and active jobs',{view:true}),
   option('shortcuts',Orbit,'Agent 快捷','Agent shortcuts','自訂側邊欄的 AI 捷徑','Choose AI shortcuts for the sidebar'),
   option('center',Wrench,'工具與權限','Tools & access','管理內建工具和自己的 MCP 伺服器','Manage built-in tools and MCP servers'),
   p.community&&option('providers',Cable,'模型與連接器','Models & connectors','設定社群空間使用的服務','Choose services for Community'),
   p.community&&option('pages',PanelTop,'自訂頁面','Custom pages','新增、隱藏或移除側邊欄頁面','Add or manage sidebar pages')
 ]},
 p.community&&{id:'devices',icon:Smartphone,title:tr('裝置與分享','Devices & sharing'),items:[
   option('phone',Smartphone,'手機連線','Phone access','用自己的手機或平板開啟 NovaHub','Use NovaHub on your own phone or tablet',{note:doors('phone'),keywords:'Tailscale iPhone Android'}),
   option('guests',UserPlus,'邀請朋友','Guest access','決定如何讓朋友加入指定聊天室','Choose how guests join a room',{note:doors('guests'),keywords:'分享 連結 Tailscale'})
 ]},
 {id:'files',icon:HardDrive,title:tr('檔案與儲存','Files & storage'),items:[
   option('saved',Bookmark,'收藏','Saved messages','查看已收藏的訊息和資料夾','Browse bookmarks and folders',{view:true}),
   p.social&&option('manageData',HardDrive,'資料管理','Manage data','查看用量、匯出社群來訊或清理快取','Review storage, export social previews or clear caches',{keywords:'儲存 頭像 清理 快取 下載 管理 資料 export cache photos cleanup storage'}),
   option('files',Files,'檔案','Files','尋找聊天室的附件','Find attachments across chats',{view:true}),
   option('bin',Trash2,'垃圾桶','Trash','還原或永久刪除聊天室','Restore or permanently delete chats',{note:String(p.trash||0)}),
   option('trash',ListChecks,'批次刪除聊天室','Delete multiple chats','選取要移到垃圾桶的聊天室','Select chats to move to Trash',{warning:true})
 ]}
].filter(Boolean).map(g=>({...g,items:g.items.filter(Boolean)})))
const currentGroup=computed(()=>groups.value.find(g=>g.id===p.current)||groups.value[0])
const shown=computed(()=>!term.value?[currentGroup.value]:groups.value.map(g=>({
  ...g,items:g.items.filter(o=>(g.title+' '+o.lookup).toLocaleLowerCase().includes(term.value))
})).filter(g=>g.items.length))
const storage=computed(()=>Math.max(0,p.meta.storage||0))
function select(id){emit('select',id);emit('filter','')}
function run(item){if(item.key==='sound')emit('sound');else emit(item.view?'view':'setting',item.key)}
function escape(e){if(term.value){e.stopPropagation();emit('filter','');search.value.focus()}}
function cycle(e){
 const nodes=[...root.value.querySelectorAll('button:not(:disabled),input,select')].filter(el=>el.getClientRects().length)
 if(!nodes.length)return
 const first=nodes[0],last=nodes.at(-1)
 if(e.shiftKey&&(document.activeElement===first||document.activeElement===root.value)){e.preventDefault();last.focus()}
 else if(!e.shiftKey&&document.activeElement===last){e.preventDefault();first.focus()}
}
watch([term,()=>p.current],()=>nextTick(()=>{if(scroll.value)scroll.value.scrollTop=0}))
onMounted(()=>{root.value.focus({preventScroll:true})})
</script>
<template>
<section ref="root" class="settings-shell" tabindex="-1" role="dialog" aria-modal="true" aria-labelledby="settings-title" @keydown.esc="escape" @keydown.tab="cycle">
  <div class="settings-nav">
    <h2 id="settings-title">{{tr('設定','Settings')}}</h2>
    <label class="lookup"><Search/><input ref="search" type="search" autocomplete="off" :value="filter" :placeholder="tr('搜尋設定','Search settings')" :aria-label="tr('搜尋設定','Search settings')" @input="emit('filter',$event.target.value)"></label>
    <div class="categories" :aria-label="tr('設定分類','Categories')" role="navigation">
      <button v-for="g in groups" :key="g.id" :data-section="g.id" :aria-current="!term&&g.id===currentGroup.id?'page':null" @click="select(g.id)">
        <component :is="g.icon"/>{{g.title}}
      </button>
    </div>
    <label class="compact-tabs"><select :aria-label="tr('設定分類','Categories')" :value="term?'':currentGroup.id" @change="select($event.target.value)">
      <option v-if="term" disabled value="">{{tr('搜尋結果','Search results')}}</option><option v-for="g in groups" :key="g.id" :value="g.id">{{g.title}}</option>
    </select><ChevronDown/></label>
  </div>
  <div class="settings-main">
    <div class="pref-heading">
      <h3>{{term?tr('搜尋結果','Search results'):currentGroup.title}}</h3>
      <button class="icon" :title="tr('關閉設定','Close settings')" :aria-label="tr('關閉設定','Close settings')" @click="emit('close')"><X/></button>
    </div>
    <div ref="scroll" class="pref-scroll">
      <p v-if="error" role="alert">{{error}}</p>
      <div v-if="!shown.length" class="no-settings"><Search/><strong>{{tr('找不到符合的設定','No matching settings')}}</strong><button @click="emit('filter','');search.focus()">{{tr('清除搜尋','Clear search')}}</button></div>
      <div v-for="g in shown" :key="g.id" class="pref-group">
        <h4 v-if="term">{{g.title}}</h4>
        <div v-if="!term&&g.id==='files'" class="usage">
          <span>{{tr('附件儲存空間','Attachment storage')}}</span><small>{{storage?sizeLabel(storage):'0 KB'}} / 2 GB</small>
          <progress :value="storage" :max="2147483648"></progress>
        </div>
        <template v-for="o in g.items" :key="o.key">
          <div v-if="o.key==='theme'||o.key==='language'" class="pref-row preference" :data-pref="o.key">
            <div class="setting-label"><component :is="o.icon"/><strong>{{o.title}}</strong></div>
            <div v-if="o.key==='language'" class="segmented" role="group" :aria-label="o.title">
              <button lang="zh-Hant" :aria-pressed="!english" @click="setEnglish(false)">繁體中文</button>
              <button lang="en" :aria-pressed="english" @click="setEnglish(true)">English</button>
            </div>
            <ThemeSwitch v-else inline :english="english"/>
          </div>
          <button v-else class="pref-row" :class="{dangerZone:o.warning,identity:o.key==='profile'}" :data-pref="o.key"
             :role="o.key==='sound'?'switch':null" :aria-checked="o.key==='sound'?!!meta.sound:null" @click="run(o)">
            <Face v-if="o.key==='profile'" who="me"/><component v-else :is="o.icon"/>
            <span class="row-title"><strong>{{o.title}}</strong><small v-if="o.desc">{{o.desc}}</small></span>
            <span v-if="o.key==='sound'" class="sound-switch" aria-hidden="true"></span>
            <template v-else><small v-if="o.note" class="pref-value">{{o.note}}</small><ChevronRight class="more"/></template>
          </button>
        </template>
      </div>
    </div>
  </div>
</section>
</template>
<style scoped>
.settings-shell{width:min(830px,100%);height:min(570px,90dvh);display:grid;grid-template-columns:214px minmax(0,1fr);border:1px solid var(--line);background:var(--paper);border-radius:20px;overflow:hidden;box-shadow:0 20px 80px #0b0b272d;color:var(--ink);outline:0}
.settings-nav{padding:24px 14px;background:var(--side);border-right:1px solid var(--line);overflow:auto;scrollbar-width:thin}
h2,h3,h4{margin:0;line-height:1.4;letter-spacing:-.03em}h2{padding:0 10px 21px;font-size:21px}h3{font-size:19px}h4{font-size:13px;color:var(--muted);padding:10px}
.lookup{display:flex;align-items:center;gap:7px;border-radius:10px;border:1px solid var(--line);padding:0 10px;margin:0 2px 19px;background:var(--paper);color:var(--muted)}
.lookup:focus-within{border-color:var(--focus);box-shadow:0 0 0 2px var(--desk-tint)}
.lookup input{border:none;background:none;outline:none;width:100%;min-width:0;line-height:36px;padding:0;font-size:13.5px;color:var(--ink)}
.lookup input::placeholder{color:var(--muted)}
.settings-shell svg{flex:none;width:19px;height:19px;stroke-width:1.8}
.lookup svg{width:16px;height:16px}
.categories{display:grid;gap:5px}
.categories button{justify-content:flex-start;font-size:14px;font-weight:550;gap:12px;padding:12px;border-radius:11px;text-align:left;color:var(--muted)}
.categories button:hover,.pref-heading button:hover,button.pref-row:hover{background:var(--input);color:var(--ink)}
.categories button[aria-current]{background:var(--desk-tint);color:var(--desk-ink);font-weight:650}
.settings-main{min-width:0;min-height:0;display:flex;flex-direction:column}
.pref-heading{display:flex;align-items:center;justify-content:space-between;flex:none;padding:20px 24px 15px 30px}
.pref-heading button{height:34px;width:34px;border-radius:50%;color:var(--muted)}
.pref-scroll{overflow:auto;overscroll-behavior:contain;scrollbar-width:thin;padding:0 20px 20px}
.pref-group+.pref-group{margin-top:18px}
.pref-row{display:flex;align-items:center;gap:15px;padding:15px 11px;width:100%;text-align:left;justify-content:flex-start;min-height:73px;border-radius:10px;position:relative}
.pref-row+.pref-row:before{position:absolute;content:'';left:46px;right:12px;top:0;height:1px;background:var(--line)}
.pref-row strong,.usage span{font-size:15px;font-weight:590;line-height:1.45}
.row-title{display:grid;gap:3px;min-width:0;overflow-wrap:anywhere;flex:1}
.row-title small,.pref-value,.usage small{color:var(--muted);font-size:13px;line-height:1.5}
.pref-row svg{color:var(--muted)}.pref-row .more{width:16px;height:16px}
.identity{min-height:84px}.identity strong{font-size:17px}.identity :deep(.face){width:43px;height:43px;border-radius:50%}
.dangerZone strong,.dangerZone svg:first-child{color:var(--alert)}
.preference{justify-content:space-between}
.setting-label{display:flex;align-items:center;gap:15px}
.segmented,.preference :deep(.theme-row){display:inline-flex;gap:3px;flex:none;padding:3px;background:var(--input);border-radius:11px}
.segmented button,.preference :deep(.theme-row button){color:var(--muted);background:transparent;gap:5px;font-size:13px;line-height:20px;font-weight:550;padding:6px 12px;border-radius:8px;width:auto;border:1px solid transparent}
.preference :deep(.theme-row button svg){width:15px;height:15px}
.segmented button[aria-pressed=true],.preference :deep(.theme-row button[aria-pressed=true]){color:var(--desk-ink);background:var(--paper);box-shadow:0 1px 4px #10153120;border-color:var(--line)}
.sound-switch{display:flex;align-items:center;width:40px;height:24px;padding:3px;border-radius:20px;background:var(--muted);flex:none}
.sound-switch:after{content:'';width:18px;height:18px;border-radius:50%;background:white;box-shadow:0 1px 3px #1114}
[aria-checked=true] .sound-switch{background:var(--action)}
[aria-checked=true] .sound-switch:after{transform:translateX(16px)}
.usage{display:grid;grid-template-columns:1fr auto;gap:8px;align-items:center;padding:15px 10px 22px}
.usage progress{grid-column:1/-1;width:100%;height:7px;accent-color:var(--action)}
.no-settings{padding:15% 0;display:grid;gap:12px;justify-items:center}
.no-settings button{color:var(--blue)}
.compact-tabs{display:none}
@media(max-width:700px){
 .settings-shell{position:relative;grid-template-columns:minmax(0,1fr);grid-template-rows:auto minmax(0,1fr);height:min(690px,94dvh)}
 .settings-nav{background:var(--paper);padding:16px 15px 12px;display:grid;grid-template-columns:1fr auto;gap:12px 8px;align-items:center;overflow:visible;border:none;border-bottom:1px solid var(--line)}
 h2{padding:0 5px;font-size:19px;grid-column:1/-1}.categories,h3{display:none}
 .pref-heading{position:absolute;right:13px;top:12px;padding:0}
 .lookup{margin:0;min-width:0;background:var(--input)}
 .compact-tabs{display:flex;align-items:center;position:relative;font-size:13px;color:var(--desk-ink)}
 .compact-tabs select{appearance:none;border:0;font:inherit;background:var(--desk-tint);border-radius:10px;height:38px;color:inherit;padding:0 26px 0 10px;font-weight:600}
 .compact-tabs svg{position:absolute;right:7px;width:15px;pointer-events:none}
 .pref-scroll{padding:4px 10px 15px}
 .pref-row{padding:13px 8px;gap:11px;min-height:67px}
 .setting-label{gap:11px}.preference{flex-wrap:wrap}.preference :deep(.theme-row button),.segmented button{padding-inline:9px}
 .pref-row+.pref-row:before{left:38px}
}
@media(max-width:460px){.preference[data-pref=theme]{flex-direction:column;align-items:stretch;gap:9px}.preference :deep(.theme-row button){flex:1;padding-inline:3px;white-space:nowrap}}
@media(prefers-reduced-motion:no-preference){.sound-switch:after{transition:transform .14s ease}}
</style>
