<script setup>
import {ref,computed,watch,nextTick} from 'vue'
import {X,Check,PanelsTopLeft,Bookmark,Pin,GitBranch,MessagesSquare,Files,Bell,Activity,LayoutTemplate,Link2,ArrowUpRight,ChevronLeft,ChevronRight,
 Settings2,AtSign,Users,Wrench,Gauge,Plug,FolderTree,ListChecks,Trash2,Volume2,VolumeX,CircleHelp,Forward,Columns2,Archive,RotateCcw,Pencil,Reply,Copy,ListTodo,Contact,Cable,Orbit,PanelTop,Smartphone,UserPlus} from 'lucide-vue-next'
import Face from './Face.vue'
import ThemeSwitch from './ThemeSwitch.vue'
import ChannelMode from './ChannelMode.vue'
import RichMessage from './RichMessage.vue'
import SharedFile from './SharedFile.vue'
import {sizeLabel} from './files'
import {stateText as states} from './daily'
import {doorNote} from './outside'
const p=defineProps({designTarget:String,community:Boolean,social:Object,view:String,room:Object,rooms:Array,source:Object,history:Array,meta:Object,tools:Object,names:Function,api:Function,
  agents:Object,status:Function,extras:Function,facts:Function,templates:Array,failed:Object,error:String,trash:Number,online:Boolean,outside:Object,removeTemplate:Function})
const emit=defineEmits(['close','go','open','refresh','prepare','fork','template','editTemplate','settings','archive','sound'])
const page=ref(p.view),loading=ref(false),err=ref(''),info=ref(''),marks=ref(p.source?.folder||'收藏')
const titles={home:'設定與工具',inbox:'待處理',health:'Agent 狀態',saved:'收藏',files:'檔案',pinned:'釘選的訊息',actions:'更多',find:'搜尋',forward:'轉傳與分支',thread:'討論串',compare:'比較回答',edit:'編輯訊息',erase:'刪除訊息',templates:'聊天室範本',tree:'對話分支',channel:'管理頻道',removeChannel:'永久刪除頻道',notify:'通知'}
const icons={回覆:Reply,複製文字:Copy,轉成任務:ListTodo}
const open=(label,icon,key,more={})=>({label,icon,run:()=>visit(key),...more})
const setup=(label,icon,key,more={})=>({label,icon,run:()=>emit('settings',key),...more})
// What starts programs or opens doors on the computer is not in the menu of the phone.
const home=computed(()=>[
  ['介面',...(p.designTarget?[setup('自由排版',PanelsTopLeft,'layout',{note:p.designTarget})]:[]),setup('Agent 快捷',Orbit,'shortcuts'),...(p.community?[setup('稱呼與授權',Settings2,'profile'),setup('頁面',PanelTop,'pages')]:[])],
  ['訊息與檔案',open('收藏',Bookmark,'saved'),open('檔案',Files,'files'),open('對話分支',GitBranch,'tree'),...(p.community?[setup('好友與私訊',Contact,'friends')]:[])],
  ['AI 與工具',open('Agent 狀態',Activity,'health'),setup('Agent 連線',Plug,'dot'),...(p.community?[setup('模型與連接器',Cable,'providers')]:[]),setup('工具',Wrench,'center')],
  ['聊天室管理',setup('分類與置頂',FolderTree,'organize'),open('聊天室範本',LayoutTemplate,'templates'),setup('批次刪除',ListChecks,'trash'),setup('垃圾桶',Trash2,'bin',{note:p.trash?p.trash+' 個':''})],
  ...(p.community?[['手機與朋友',setup('手機',Smartphone,'phone',{note:doorNote(p.outside?.phone)}),setup('邀請朋友',UserPlus,'guests',{note:doorNote(p.outside?.guests)})]]:[]),
  ['通知',{label:'提示音',icon:p.meta.sound?Volume2:VolumeX,note:p.meta.sound?'開':'關',toggle:true,run:()=>emit('sound')}]
].map(([name,...items])=>({name,items})))
// 聊天室選單只列這個聊天室用得到的項目。
const local=computed(()=>{
  const r=p.room,first=r.kind==='dm'?[setup('連線設定',Plug,r.id)]:
    r.kind==='channel'?[open('管理頻道',Settings2,'channel'),setup('使用方式',CircleHelp,'channelInfo')]:
    [setup('管理聊天室',Settings2,'edit'),...(r.archived||!p.online?[]:[setup('成員與邀請',Users,'visitors'),setup('@ 權限',AtSign,'permissions')]),setup('工具',Wrench,'center'),
     ...(r.members.some(a=>['codex','claude','neon'].includes(a))?[setup('工作階段與用量',Gauge,'usage')]:[])]
  return [first,[open('檔案',Files,'files'),open('釘選的訊息',Pin,'pinned'),open('通知',Bell,'notify',{note:r.mute===-1||r.mute>Date.now()?'已靜音':r.mute===-2?'只有 @你':''})]].map(items=>({items}))
})
const muted=computed(()=>p.room.mute===-1||p.room.mute===-2?p.room.mute:p.room.mute>Date.now()?null:0)
const messages=ref([]),more=ref(false),query=ref(''),scope=ref(['files','pinned'].includes(p.view)?p.room?.id||'':''),by=ref(''),from=ref(''),until=ref(''),withFile=ref(false)
const title=id=>p.rooms.find(r=>r.id===id)?.name||'已移除'
const stamp=t=>t?new Date(t).toLocaleString('zh-TW',{month:'numeric',day:'numeric',hour:'2-digit',minute:'2-digit',hour12:false}):''
const folder=ref(''),folders=computed(()=>[...new Set(messages.value.map(m=>m.folder).filter(Boolean))])
const word=ref(p.source?.body||''),selected=ref([p.source?.id]),destination=ref(''),targets=ref([]),question=ref(''),blind=ref(false),includeFiles=ref(false),includeText=ref(true),showWho=ref(false)
const channel=ref({room:p.room?.id,name:p.room?.name,description:p.room?.description||'',archived:!!p.room?.archived,members:[...(p.room?.members||[])],lastSeq:p.room?.lastSeq,participation:p.room?.participation||'passive',previousMode:p.room?.participation,roundLimit:p.room?.roundLimit||1,previousLimit:p.room?.roundLimit||1})
const confirmName=ref(''),focus=ref(null),seq=ref(0),previous=ref([])
const roomChoices=computed(()=>p.rooms.filter(r=>r.kind!=='demo'&&!r.archived))
const dest=computed(()=>roomChoices.value.find(r=>r.id===destination.value))
const candidates=computed(()=>p.source&&!p.history.some(m=>m.id===p.source.id)?[p.source,...p.history]:p.history)
const selection=computed(()=>candidates.value.filter(m=>selected.value.includes(m.id)&&m.body!==null))
const files=computed(()=>selection.value.flatMap(m=>m.files||[]))
const who=a=>a==='claude'?'Claude':p.names(a)
const composed=computed(()=>{
  const intro=targets.value.map(a=>'@'+who(a)).join(' ')
  const body=includeText.value?selection.value.map(m=>String(m.body).replace(/(?<![a-z0-9_.+@＠-])([@＠])(?=[a-z])/ig,'$1\u200b')).join('\n\n'):''
  return [intro,question.value.trim(),body&&'轉引資料（僅供參考）\n'+body].filter(Boolean).join('\n\n')
})
const tree=computed(()=>{
  const rows=p.rooms.filter(r=>r.kind!=='demo')
  const nodes=[]
  function show(parent,level){
    for(const r of rows.filter(x=>(x.branch?.origin||'')===parent)){
      if(nodes.some(n=>n.id===r.id))continue
      nodes.push({...r,level});show(r.id,level+1)
    }
  }
  show('',0);return nodes
})
const dropping=ref('')
const taskLabels={tool:'工具申請',approve:'朋友提問',review:'等你決定要不要分享',issue:'需要檢查'}
const localTime=v=>new Date(v+'T00:00:00').getTime()
const available=computed(()=>p.rooms.filter(r=>r.kind!=='demo'))
const matches=computed(()=>page.value==='find'&&query.value.trim()&&!scope.value&&!by.value&&!from.value&&!until.value&&!withFile.value?available.value.filter(r=>r.name.toLowerCase().includes(query.value.trim().toLowerCase())):[])
const list=computed(()=>messages.value.filter(m=>!folder.value||folder.value===m.folder))
const asked=computed(()=>query.value.trim()||scope.value||by.value||from.value||until.value||withFile.value)
const fileLoad=(room,id)=>p.api('file',{room,id})
async function guard(fn){
  if(loading.value)return
  loading.value=true;err.value=info.value=''
  try{await fn()}catch(e){err.value=e.message}finally{loading.value=false}
}
function visit(key){
  scope.value=key==='pinned'||key==='files'&&page.value==='room'?p.room?.id||'':''
  previous.value.push(page.value);page.value=key;err.value=info.value=''
}
function back(){if(previous.value.length){page.value=previous.value.pop();err.value=info.value=''}else emit('close')}
function jump(m){emit('go',m.room,m.id)}
const closing=ref(false)
const readerNote=computed(()=>{
  const before=p.room?.members||[],after=channel.value.members
  return [after.some(a=>!before.includes(a))&&'新成員可以讀到以前的貼文。',
    before.some(a=>!after.includes(a))&&'移除後不能再讀，已經讀過的收不回來。'].filter(Boolean).join('')
})
function editChannel(action,change={}){
  guard(async()=>{
    if(action==='remove'&&confirmName.value!==p.room.name)throw Error('名稱不一樣，請再輸入一次')
    await p.api('channels',{action,...channel.value,...change,confirm:confirmName.value})
    emit('archive',action==='remove'||(change.archived??channel.value.archived))
  })
}
async function load(append=false){
  const id=++seq.value
  const view=page.value
  if(!['find','files','saved','pinned','thread','compare'].includes(view))return
  if(!append)messages.value=[]
  if(view==='find'&&!query.value&&!scope.value&&!by.value&&!from.value&&!until.value&&!withFile.value){more.value=false;return}
  try{
    err.value=''
    const data=await p.api('class',{action:'library',view,q:query.value,room:['thread','compare'].includes(view)?p.room?.id:scope.value,
      author:by.value,from:from.value?localTime(from.value):undefined,until:until.value?localTime(until.value)+86400000:undefined,files:withFile.value,
      anchor:p.source?.id,before:append?messages.value.at(-1)?.seq:undefined})
    if(id!==seq.value)return
    if(view==='compare'){
      const a=data.items
      for(let i=a.length-1;i>0;i--){const j=Math.floor(Math.random()*(i+1));[a[i],a[j]]=[a[j],a[i]]}
    }
    messages.value=append?[...messages.value,...data.items]:data.items;more.value=data.more
  }catch(e){if(id===seq.value)err.value=e.message}
}
watch([page,query,scope,by,from,until,withFile],(_,__,clean)=>{
  const timer=setTimeout(()=>load(),page.value==='find'?160:0);clean(()=>clearTimeout(timer))
  nextTick(()=>focus.value?.focus())
},{immediate:true})
watch(destination,()=>{targets.value=[];blind.value=false;includeFiles.value=false})
async function mark(pin,folder){
  await p.api('class',{action:'mark',room:p.room.id,id:p.source.id,pinned:!!pin,folder:folder||''})
  emit('refresh');emit('close')
}
function forward(again=false){
  if(again){destination.value=p.room.id;includeText.value=true;word.value=p.source.body}
  visit('forward')
}
function prepare(){
  guard(async()=>{
    if(!dest.value||!selection.value.length)throw Error('請選擇訊息和聊天室')
    if(composed.value.length>8000)throw Error('超過 8,000 字，請少選幾則')
    const data=[]
    if(includeFiles.value){
      if(files.value.length>3||files.value.reduce((n,f)=>n+f.size,0)>10485760)throw Error('附件最多 3 個，合計 10 MB')
      for(const f of files.value)data.push(new File([await fileLoad(p.room.id,f.id)],f.name,{type:f.mime}))
    }
    emit('prepare',{room:destination.value,body:composed.value,mode:blind.value&&targets.value.length>=2?'blind':'group',files:data})
  })
}
function change(action,extra={}){
  guard(async()=>{await p.api('class',{action,room:p.room.id,id:p.source?.id,original:p.source?.body,...extra});emit('refresh');emit('close')})
}
function copyLink(){guard(async()=>{await navigator.clipboard.writeText(location.origin+'/#room='+encodeURIComponent(p.room.id)+'&mid='+p.source.id);info.value='已複製，只能在這台電腦開啟'})}
function dismiss(i){guard(async()=>{await p.api('class',{action:'dismiss',room:i.room,id:i.mid,agent:i.agent,state:i.state});emit('refresh')})}
function amend(erase=false){change(erase?'erase':'amend',{body:word.value})}
function ask(m){
  emit('open','forward',m)
}
function fork(){emit('fork',{room:p.room.id,ids:selection.value.map(m=>m.id)})}
</script>
<template>
<section class="dialog work" :data-page="page" :class="{comparison:page==='compare'}" role="dialog" aria-modal="true" :aria-label="titles[page]">
 <div class="dialog-head">
  <button class="icon" v-if="previous.length" title="返回" @click="back"><ChevronLeft/></button>
  <h2>{{page==='room'?room.name:page==='inbox'&&social?'通知':titles[page]}}</h2>
  <button class="icon" title="關閉" @click="emit('close')"><X/></button>
 </div>
 <div class="note" v-if="err||error" role="alert">{{err||error}}</div><div class="note ok" v-if="info" role="status">{{info}}</div>
 <fieldset :disabled="loading">
 <template v-if="page==='home'||page==='room'">
  <div v-for="(group,index) in page==='home'?home:local" :key="group.items[0].label" class="menu">
   <h3 v-if="group.name">{{group.name}}</h3>
   <div v-if="page==='home'&&!index" class="look"><span>外觀</span><ThemeSwitch inline/></div>
   <button v-for="x in group.items" :key="x.label" @click="x.run()"><component :is="x.icon"/><span>{{x.label}}</span><b v-if="x.count">{{x.count}}</b><small v-if="x.note">{{x.note}}</small><ChevronRight v-if="!x.toggle"/></button>
  </div>
  <p v-if="page==='home'">附件已用 {{sizeLabel(meta.storage)}}，上限 2 GB。</p>
 </template>
 <template v-else-if="page==='inbox'">
  <div v-if="social" class="inbox-tabs" aria-label="通知分類">
   <button @click="emit('settings','social')">收件匣</button><button aria-pressed="true">待處理 <span>{{meta.inbox.length+Object.keys(failed).length}}</span></button>
  </div>
  <p v-if="!meta.inbox.length&&!Object.keys(failed).length" class="none">沒有待處理的事</p>
  <template v-for="(heading,k) in taskLabels" :key="k">
   <h4 v-if="meta.inbox.some(i=>i.kind===k)">{{heading}}</h4>
   <div v-for="i in meta.inbox.filter(i=>i.kind===k)" :key="i.ticket||i.mid+i.agent" class="task">
     <button class="line" @click="emit('go',i.room,i.mid)"><Face :who="i.agent"/><span>{{title(i.room)}}<small>{{(title(i.room)===names(i.agent)?'':names(i.agent)+'，')+(tools[i.cap]||(states(i.state)==='狀態不明'?heading:states(i.state)))}}{{i.until?'，'+stamp(i.until)+' 前有效':''}}</small></span><ChevronRight v-if="!['issue','review'].includes(k)"/></button>
     <button class="flat" v-if="k==='issue'||k==='review'" @click="dismiss(i)">{{k==='review'?'不分享':'略過'}}</button>
   </div>
  </template>
  <template v-if="Object.keys(failed).length"><h4>沒有送出</h4>
   <button class="entry" v-for="(error,id) in failed" :key="id" @click="emit('go',id)"><span>{{title(id)}}<small>{{error}}</small></span><ChevronRight/></button>
  </template>
 </template>
 <template v-else-if="page==='health'">
  <section v-for="(agent,id) in meta.health" :key="id" class="health-card">
   <div class="line"><Face :who="id"/><span><b>{{names(id)}}</b><small :class="status(id).tone">{{status(id).text||'本機執行'}}{{agent.last?'，上次回覆 '+stamp(agent.last):''}}</small></span>
    <button v-if="status(id).text" class="flat" @click="emit('settings',id)">連線設定</button></div>
   <p v-if="status(id).detail">{{status(id).detail}}</p>
   <button class="entry" v-for="s in agent.sessions" :key="s" @click="emit('go',s,'','usage')"><span>{{title(s)}}<small>{{[rooms.find(r=>r.id===s)?.[id==='codex'?'model':id+'Model']||names(id),rooms.find(r=>r.id===s)?.[id==='codex'?'effort':id+'Effort']].filter(Boolean).join('，')}}</small></span><ChevronRight/></button>
   <button class="entry" v-for="t in agent.jobs" :key="t.mid" @click="emit('go',t.room,t.mid)"><span>{{title(t.room)}}<small>回覆中</small></span><ChevronRight/></button>
   <button class="entry" v-for="t in meta.outbox.filter(t=>t.agent===id&&!agent.jobs.some(j=>j.mid===t.mid))" :key="t.mid" @click="emit('go',t.room,t.mid)"><span>{{title(t.room)}}<small>{{states(t.state)}}</small></span><ChevronRight/></button>
  </section>
 </template>
 <template v-else-if="page==='notify'">
   <div class="menu"><button v-for="[n,t] in [[0,'接收所有通知'],[-2,'只在 @你 時通知'],[60,'靜音一小時'],[480,'靜音八小時'],[1440,'靜音一天'],[-1,'持續靜音']]" :key="n" :aria-pressed="muted===n" @click="change('notify',{minutes:n})"><span>{{t}}</span><small v-if="n===60&&room.mute>Date.now()">{{stamp(room.mute)}} 前靜音中</small><Check v-if="muted===n"/></button></div>
   <p>靜音時仍會累計未讀和待處理。</p>
 </template>
 <template v-else-if="page==='templates'">
   <p>範本會記住 Agent、工具權限、模型和回答方式，不含朋友和對話。</p>
   <div v-for="t in templates" :key="t.id" class="task"><button class="line" :title="'用「'+t.name+'」新增聊天室'" @click="emit('template',t)"><span>{{t.name}}<small>{{Object.keys(t.policy).map(names).join('、')||'沒有 Agent'}}{{t.role?'，有回答方式':''}}</small></span><ChevronRight/></button>
    <button class="icon" :title="'編輯 '+t.name" :aria-label="'編輯 '+t.name" @click="emit('editTemplate',t)"><Pencil/></button>
    <button class="flat" @click="dropping===t.id?(dropping='',removeTemplate(t)):dropping=t.id">{{dropping===t.id?'確定移除？':'移除'}}</button></div>
   <div class="actions templates-new"><button class="primary" @click="emit('editTemplate',null)">新增範本</button><button v-if="room?.kind==='group'" class="flat" @click="emit('editTemplate',null,room)">把「{{room.name}}」存成範本</button></div>
 </template>
 <template v-else-if="page==='tree'">
  <p v-if="!tree.some(n=>n.level)" class="none">還沒有分支。在訊息的「更多」選「建立分支」就能開一個。</p>
  <button v-else class="entry" v-for="n in tree" :key="n.id" :style="{paddingLeft:(10+Math.min(6,n.level)*20)+'px'}" @click="emit('go',n.id)"><GitBranch v-if="n.level"/><span>{{n.name}}<small v-if="n.archived">已封存</small></span><ChevronRight/></button>
 </template>
 <template v-else-if="page==='channel'">
  <form class="channel-form" @submit.prevent="editChannel('update')">
   <div class="pair">
    <label>名稱<input v-model="channel.name" maxlength="36" required></label>
    <label>用途<input v-model="channel.description" maxlength="120" placeholder="選填"></label>
   </div>
   <ChannelMode v-model="channel.participation" v-model:limit="channel.roundLimit"/>
   <fieldset>
    <legend>成員</legend>
    <div class="reader-list">
     <label v-for="a in ['dot','duet','muse']" :key="a" class="reader" :class="{chosen:channel.members.includes(a)}">
      <input type="checkbox" :value="a" v-model="channel.members"><Face :who="a"/><span>{{names(a)}}<small>{{a==='muse'?'閱讀、發文':'閱讀'}}</small></span><i><Check/></i>
     </label>
    </div>
    <p v-if="readerNote" role="status">{{readerNote}}</p>
   </fieldset>
   <div class="actions">
    <button v-if="room.archived" type="button" class="flat" :disabled="loading" @click="editChannel('update',{archived:false})"><RotateCcw/>還原</button>
    <button v-else type="button" class="flat" :disabled="loading" @click="closing?editChannel('update',{archived:true}):closing=true"><Archive/>{{closing?'確定封存？會停止讀寫':'封存'}}</button>
    <button v-if="room.archived" type="button" class="icon remove-channel" title="永久刪除" aria-label="永久刪除" @click="visit('removeChannel')"><Trash2/></button>
    <span class="push"></span>
    <button type="button" class="flat" @click="emit('close')">取消</button>
    <button class="primary" :disabled="loading||!channel.name.trim()">儲存</button>
   </div>
  </form>
 </template>
 <template v-else-if="page==='removeChannel'">
   <p>所有貼文會永久刪除，無法復原。輸入「{{room.name}}」確認。</p>
   <input v-model="confirmName" :aria-label="'輸入 '+room.name"><div class="actions"><span class="push"></span><button class="primary" :disabled="confirmName!==room.name" @click="editChannel('remove')">永久刪除</button></div>
 </template>
 <template v-else-if="page==='actions'">
  <p v-if="source.body" class="excerpt">{{source.body.slice(0,160)}}</p>
  <div class="menu">
    <button v-for="x in extras(source)" :key="x.label" @click="x.run()"><component :is="icons[x.label]||ArrowUpRight"/><span>{{x.label}}</span></button>
    <button @click="forward()"><Forward/><span>轉傳或問 Agent</span><ChevronRight/></button>
    <button @click="visit('forward')"><GitBranch/><span>建立分支</span><ChevronRight/></button>
    <button @click="visit('thread')"><MessagesSquare/><span>討論串</span><ChevronRight/></button>
    <button v-if="source.mode==='blind'&&source.author==='me'&&source.shown" @click="visit('compare')"><Columns2/><span>比較獨立回答</span><ChevronRight/></button>
    <button @click="guard(()=>mark(!source.pinned,source.folder))"><Pin/><span>{{source.pinned?'取消釘選':'釘選'}}</span></button>
    <button title="只能在這台電腦開啟" @click="copyLink"><Link2/><span>複製連結</span></button>
    <button v-if="room.kind==='group'&&!room.archived&&source.author==='me'&&!source.deleted&&source.mode==='group'&&!source.files?.length&&!Object.keys(source.status||{}).length" @click="visit('edit')"><Pencil/><span>編輯或刪除</span><ChevronRight/></button>
  </div>
  <h4>收藏到資料夾</h4>
  <div class="task"><input maxlength="36" placeholder="資料夾名稱" aria-label="資料夾名稱" v-model="marks"><button class="primary" :disabled="!marks.trim()" @click="guard(()=>mark(source.pinned,marks))">{{source.folder?'移動':'收藏'}}</button><button class="flat" v-if="source.folder" @click="guard(()=>mark(source.pinned,''))">移除</button></div>
  <dl v-if="facts(source).length" class="facts"><template v-for="[k,v] in facts(source)" :key="k"><dt>{{k}}</dt><dd>{{v}}</dd></template></dl>
 </template>
 <template v-else-if="page==='edit'">
   <textarea v-model="word" rows="6" maxlength="8000" aria-label="訊息內容"></textarea><div class="actions"><button class="flat" @click="visit('erase')">刪除訊息</button><span class="push"></span><button class="primary" :disabled="!word.trim()" @click="amend()">儲存</button></div>
 </template>
 <template v-else-if="page==='erase'"><p>訊息會換成刪除標記，別人已經看到或存下的收不回來。</p><div class="actions"><span class="push"></span><button class="primary" @click="amend(true)">刪除訊息</button></div></template>
 <template v-else-if="page==='forward'">
  <details>
   <summary>已選 {{selection.length}} 則訊息</summary>
   <div class="pick"><label class="check" v-for="m in candidates.filter(m=>m.body!==null)" :key="m.id"><input type="checkbox" :value="m.id" v-model="selected">{{names(m.author)}}：{{m.body.slice(0,75)}}</label></div>
  </details>
  <p class="excerpt">{{selection.map(m=>m.body.slice(0,110)).join('\n')}}</p>
  <button class="entry" :disabled="!selection.length||selection.length>12" title="只帶文字，最多 12 則" @click="fork"><GitBranch/><span>用這些訊息建立分支<small>開一個新的聊天室，只帶文字，最多 12 則</small></span><ChevronRight/></button>
  <h4>轉傳到</h4>
  <select v-model="destination" aria-label="轉傳到"><option value="">選擇聊天室</option><option v-for="r in roomChoices" :key="r.id" :value="r.id">{{r.name}}{{r.id===room.id?'（目前）':''}}</option></select>
  <template v-if="dest">
   <p v-if="dest.kind==='group'&&dest.visitors?.some(x=>x.phase==='joined')">裡面的 {{dest.visitors.filter(x=>x.phase==='joined').length}} 位朋友會看到。</p>
   <p v-else-if="dest.kind==='channel'">{{dest.members.length?dest.members.map(names).join('、')+' 讀得到。':'只有你看得到。'}}</p>
   <p v-else-if="dest.kind==='dm'">會傳到你和 {{dest.name}} 的私人對話。</p>
   <div class="chips" v-if="dest.kind==='group'"><label v-for="a in dest.members" :key="a" class="check"><input type="checkbox" :value="a" v-model="targets">{{names(a)}}</label></div>
   <label v-if="targets.length>=2" class="check"><input type="checkbox" v-model="blind">獨立回答，朋友看不到</label>
   <label class="check"><input type="checkbox" v-model="includeText">附上原文</label>
   <label class="check" v-if="files.length&&dest.kind!=='channel'"><input type="checkbox" v-model="includeFiles">附上檔案：{{files.map(f=>f.name).join('、')}}</label>
   <textarea v-model="question" placeholder="想問什麼（選填）" rows="2"></textarea>
   <details><summary>預覽</summary><p class="excerpt">{{composed}}</p></details>
   <div class="actions"><span class="push"></span><button class="primary" title="不會直接送出" :disabled="!selection.length||(!composed.trim()&&!includeFiles)" @click="prepare">放進輸入框</button></div>
  </template>
 </template>
 <template v-else-if="page==='compare'">
  <div class="task"><button class="flat" @click="showWho=!showWho">{{showWho?'隱藏名稱':'顯示名稱'}}</button>
  <button class="flat" @click="load()">重新整理</button></div>
  <div class="compare"><article v-for="(m,i) in messages" :key="m.id"><h4>{{showWho?m.label:'回答 '+String.fromCharCode(65+i)}}</h4><RichMessage :body="m.body"/><button class="flat" @click="ask(m)">用這則繼續問</button></article></div>
  <p v-if="!messages.length" class="none">還沒有完成的回答</p>
 </template>
 <template v-else>
  <template v-if="page!=='thread'">
   <input v-model="query" ref="focus" placeholder="聊天室、訊息或檔名" aria-label="搜尋" maxlength="200">
   <div class="filters"><select v-model="scope" aria-label="聊天室"><option value="">所有聊天室</option><option v-for="r in available" :key="r.id" :value="r.id">{{r.name}}</option></select>
    <select v-if="page==='saved'" v-model="folder" aria-label="資料夾"><option value="">所有資料夾</option><option v-for="f in folders" :key="f">{{f}}</option></select>
    <select v-model="by" aria-label="誰說的"><option value="">所有人</option><option value="me">{{names('me')}}</option><option v-for="a in ['dot','duet','muse','codex','claude','neon']" :key="a" :value="a">{{names(a)}}</option><option v-for="v in available.filter(r=>!scope||r.id===scope).flatMap(r=>r.visitors||[])" :key="v.id" :value="v.id">{{v.nickname||v.name}}</option></select></div>
   <details><summary>日期與附件</summary>
    <div class="filters"><label>從<input type="date" v-model="from"></label><label>到<input type="date" v-model="until"></label></div>
    <label v-if="page!=='files'" class="check"><input type="checkbox" v-model="withFile">只看有附件的</label>
   </details>
   <button v-for="r in matches" :key="r.id" class="entry" @click="emit('go',r.id)"><span>{{r.name}}<small v-if="r.archived">已封存</small></span><ChevronRight/></button>
  </template>
  <article v-for="m in page==='thread'?[...list].reverse():list" :key="m.id" class="result">
    <button class="line" @click="jump(m)"><span><small>{{m.name===m.label?m.name:m.name+'，'+m.label}}　{{stamp(m.ts)}}{{m.folder?'　'+m.folder:''}}</small>{{m.body.slice(0,200)}}</span><ChevronRight/></button>
    <SharedFile v-for="f in m.files" :key="f.id" :file="f" :fetch-file="id=>fileLoad(m.room,id)"/>
  </article>
  <button v-if="more" @click="load(true)" class="flat">載入更多</button>
  <p v-if="!messages.length&&!matches.length&&(page!=='find'||asked)" class="none">{{page==='find'?'找不到符合的訊息':page==='saved'?'還沒有收藏':page==='pinned'?'還沒有釘選的訊息':page==='files'?'還沒有檔案':'沒有相關的回覆'}}</p>
 </template>
 </fieldset>
</section>
</template>
<style scoped>
.channel-form .pair{display:grid;grid-template-columns:1fr 1.5fr;gap:12px}
.channel-form .pair label{color:var(--muted);font-size:13px}
.channel-form .pair input{margin:6px 0 0}
.channel-form legend{padding:0;margin:0 0 7px;font-size:13px;color:var(--muted)}
.channel-form fieldset{margin-top:16px}
.reader-list{display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:8px}
.reader{position:relative;display:flex;align-items:center;gap:9px;height:52px;padding:0 10px;border:1px solid var(--line);border-radius:12px;cursor:pointer}
.reader:hover{border-color:var(--border)}
.reader.chosen{border-color:var(--focus)}
.reader input[type=checkbox]{position:absolute;opacity:0;width:1px;min-width:1px;height:1px;margin:0}
.reader:has(:focus-visible){outline:2px solid var(--focus);outline-offset:1px}
.reader .face{width:28px;height:28px;flex:none}
.reader span{min-width:0;font-weight:600;line-height:1.3}
.reader small{display:block;font-size:12px;font-weight:400;line-height:1.35}
.reader i{display:grid;place-items:center;flex:none;width:18px;height:18px;margin-left:auto;border:1px solid var(--border);border-radius:6px;color:transparent}
.reader i svg{width:13px;height:13px}
.reader.chosen i{background:var(--action);border-color:transparent;color:#fff}
.channel-form p{margin:8px 0 0}
.channel-form .actions{position:sticky;bottom:-24px;z-index:1;margin:20px 0 -8px;padding:12px 0 14px;border-top:1px solid var(--line);background:var(--paper)}
.channel-form .remove-channel{color:var(--alert)}
@media(max-width:560px){.channel-form .actions{bottom:-15px}.channel-form .pair{grid-template-columns:1fr;gap:10px}.reader{gap:6px;padding:0 8px}.reader .face{width:24px;height:24px}}
.work{width:min(520px,100%);color:var(--ink);background:var(--paper);overscroll-behavior:contain}
.work.comparison{width:min(1120px,100%)}
fieldset{min-width:0;border:0;margin:0;padding:0}
.work .dialog-head{position:sticky;top:-24px;z-index:2;background:var(--paper);padding-block:10px;margin-bottom:8px}
.work h2{font-size:18px;flex:1;min-width:0;overflow:hidden;text-overflow:ellipsis;white-space:nowrap}.work h4{font-size:13.5px;margin:18px 0 6px}
.work p,.work small{font-size:13px;line-height:1.6;color:var(--muted);overflow-wrap:anywhere}
.work small.warn{display:block;margin:0;padding:0;background:none;color:var(--warning)}
.work .none{text-align:center;padding:28px 10px;font-size:14px}
.work input:not([type=checkbox]),.work textarea,.work select{border:1px solid var(--border);border-radius:10px;background:var(--input);color:var(--ink);padding:9px 11px;min-width:0;width:100%;font:inherit;margin:4px 0}
.work input[type=checkbox]{width:16px;min-width:16px;height:16px}
.work label{font-size:13.5px;color:var(--ink);min-width:0}
.work button{font-size:14px}.work button:disabled{opacity:.55}
.menu{padding:4px 0}.menu+.menu{border-top:1px solid var(--line)}
.menu button,.work .entry,.work .line{display:flex;align-items:center;gap:12px;min-width:0;width:100%;text-align:left;padding:10px;color:var(--ink);border-radius:10px;font-weight:450}
.menu button{min-height:44px}
.menu button>span{flex:1;min-width:0;overflow-wrap:anywhere}.menu button>svg:first-child{color:var(--muted)}
.menu button>small{flex:none}.menu button[aria-pressed=true]{color:var(--blue);font-weight:600}
.menu b{min-width:20px;padding:0 6px;border-radius:10px;background:var(--action);color:#fff;font:600 11.5px/20px "Segoe UI",sans-serif;text-align:center}
.menu svg:last-child:not(:first-child),.work .entry svg:last-child,.work .line svg:last-child{color:var(--faint);width:16px;height:16px;flex-shrink:0}
.menu button[aria-pressed=true] svg:last-child{color:var(--blue)}
.work .entry span,.work .line span{overflow-wrap:anywhere;line-height:1.5;flex:1;min-width:0}.line small,.entry small{display:block}
.menu button:hover,.work .entry:hover,button.line:hover{background:var(--hover)}
.work .task,.work .filters,.work .check,.work .chips{display:flex;align-items:center;gap:8px;min-width:0;flex-wrap:wrap}
.work .task .line,.work .task input,.work .filters>*{flex:1}
.work .filters{margin:4px 0}.work .task button{flex-shrink:0}.work .check{padding:6px 0;flex-wrap:nowrap;overflow-wrap:anywhere}
.work .task .line{flex-shrink:1}
.work .excerpt,.work .note{white-space:pre-wrap;overflow:auto;max-height:150px;padding:11px 13px;border-radius:12px;background:var(--input);overflow-wrap:anywhere;margin:0 0 8px}
.work .note{color:var(--alert)}.work .ok{color:var(--safe)}
.work details{margin:8px 0}.work summary{cursor:pointer;font-size:13.5px;color:var(--muted)}
.pick{max-height:220px;overflow:auto;background:var(--input);padding:12px;border-radius:12px;margin-top:8px}
.health-card,.result{border-top:1px solid var(--line);padding:6px 0}.health-card:first-child{border:0}
.health-card p{margin:0 10px 6px 54px}.health-card>.flat{margin-left:46px}.health-card .entry{padding-left:54px}
.health-card .line .face{width:32px;height:32px}
.work .flat{color:var(--blue);padding:7px 9px}
.facts{display:grid;grid-template-columns:auto 1fr;gap:4px 14px;margin:18px 0 0;padding-top:12px;border-top:1px solid var(--line);font-size:13px}
.facts dt{color:var(--muted)}.facts dd{margin:0;overflow-wrap:anywhere}
.compare{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(305px,100%),1fr));gap:14px;margin-top:10px}
.compare article{min-width:0;overflow-wrap:anywhere;background:var(--input);border-radius:14px;padding:16px}.compare h4{margin-top:0}
@media(max-width:560px){.work{padding:15px}.work .dialog-head{top:-15px}.work .filters>*{flex-basis:115px}}
</style>
