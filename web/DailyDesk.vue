<script setup>
import {ref,computed,onMounted,onUnmounted,nextTick,watch} from 'vue'
import {Search,FolderHeart,Clock3,X,Star,Sparkles,Bookmark,ArrowUpRight,Settings2,SquareStack,Sunrise,Plus,Check,Ellipsis,PanelTopOpen,LockKeyhole,Share2,ArrowLeft,Puzzle,Mail,ChevronRight,Pin,Trash2} from 'lucide-vue-next'
import {tr,english} from './language'
import {inboxId,socialInitial} from './socialDisplay'
import SocialText from './SocialText.vue'
import {brands} from './extensionInbox'
import {freshDesk,uid,stampOf,indexMessages,bodyOf,tokenOf,linkOf,later,dateField,catchUp,classify,pendingHint} from './dailyDesk'
import SocialAvatar from './SocialAvatar.vue'
import {Instagram,MessageCircle,MessagesSquare,AtSign} from 'lucide-vue-next'
import DeskAI from './DeskAI.vue'
import DeskSystem from './DeskSystem.vue'
import './dailyDesk.css'

const props=defineProps({demo:Boolean,api:Function,rows:Array,sites:Array,rooms:Array,destinations:Array,activeItem:Object,
  canOpen:Boolean,place:Function,stage:Function,desktop:Boolean,health:Object})
const emit=defineEmits(['locate','web','room','extensions','people','preferences','refresh','notice','site-order'])
const root=ref(),search=ref(),page=ref('quick'),q=ref(''),selected=ref(0),limit=ref(40)
const data=ref(freshDesk()),ready=ref(false),error=ref(''),feedback=ref(''),busy=ref(false)
const usage=ref({}),resources=ref([]),conflicts=ref([]),mini=ref(false),rev=ref(''),now=ref(Date.now())
const entries=ref([]),people=ref([]),catalog=ref([]),checking=ref(false)
const open=ref(false),editor=ref(null),space=ref(''),filter=ref(''),name=ref(''),marked=ref([]),ai=ref(null)
const prefs=computed(()=>data.value.prefs)
const focus=computed(()=>prefs.value.focus&&(!prefs.value.until||prefs.value.until>now.value)?prefs.value.focus:'')
const messages=computed(()=>indexMessages(props.rows||[]))
const favorite=id=>data.value.favorites.some(f=>f.id===id)
const starred=computed(()=>data.value.favorites.map(f=>messages.value.threads.get(f.id)?.[0]).filter(Boolean))
const status=computed(()=>({saved:tr('收藏','Saved'),reply:tr('等我回覆','My turn'),waiting:tr('等對方回覆','Waiting'),plan:tr('已有約定','Plans'),done:tr('已處理','Done')}))
const demoPrompt=ref('')
const nav=computed(()=>[
 ['quick',Search,tr('速覽','Quick find')],['catch',Sunrise,tr('離開期間','Catch up')],
 ['later',Clock3,tr('待回覆','Follow up')],['spaces',FolderHeart,'Spaces'],['saved',Bookmark,tr('收藏夾','Saved')],
 ['ai',Sparkles,tr('AI 範本','Recipes')],['market',Puzzle,tr('擴充市集','Catalog')],['prefs',Settings2,tr('偏好設定','Preferences')]
].filter(([key])=>!props.demo||!['market','prefs'].includes(key)))
function native(s){if(!props.demo&&props.desktop)window.chrome?.webview?.postMessage('hub-daily:'+s)}
function hostPrefs(){
 if(props.demo)return
 native('keys:'+(prefs.value.hotkey||'K'))
 native(focus.value?'quiet':'normal')
 emit('preferences',{...prefs.value,focus:focus.value,stars:data.value.favorites.map(f=>f.id)})
}
watch([prefs,focus],()=>{if(ready.value)hostPrefs()})
let saving=false,timer,noticeTimer,loading=false
function note(s){feedback.value=s;clearTimeout(noticeTimer);noticeTimer=setTimeout(()=>feedback.value='',4000)}
async function load(){
 if(loading)return
 loading=true
 try{
  const result=await props.api('extensions',{op:'desk'})
  if(result.data)data.value=result.data
  rev.value=result.rev||'';ready.value=true;error.value='';hostPrefs()
 }catch(e){error.value=e.message}finally{loading=false}
}
async function update(action){
 if(!ready.value||saving)return false
 error.value='';busy.value=saving=true
 try{
  const next=JSON.parse(JSON.stringify(data.value))
  action(next)
  if(props.demo){data.value=next;return true}
  const result=await props.api('extensions',{op:'saveDesk',data:next,rev:rev.value})
  if(!result.rev)throw Error(tr('沒有收到儲存確認','No confirmation'))
  rev.value=result.rev;data.value=next
  return true
 }catch(e){error.value=e.message;return false}
 finally{busy.value=saving=false}
}
async function refresh(){
 if(props.demo||checking.value)return
 checking.value=true
 try{
  const m=await props.api('extensions',{op:'list'})
  entries.value=m.extensions||[];people.value=m.people||[]
  if(['market','prefs'].includes(page.value)){
   const store=await props.api('extensions',{op:'market'})
   catalog.value=store.catalog||[];usage.value=store.usage||{}
  }
 }catch(e){error.value=e.message}finally{checking.value=false}
}
function go(next){
 if(props.demo&&next==='ai')demoPrompt.value=''
 page.value=next;editor.value=ai.value=null;q.value=name.value=filter.value=space.value=''
 marked.value=[];selected.value=0;limit.value=40;feedback.value=''
 if(next==='market'||next==='prefs'||next==='ai')refresh()
 if(next==='market')native('resources')
 nextTick(()=>{root.value?.querySelector('.d-body')?.scrollTo(0,0);search.value?.focus()})
}
function show(tab='quick',item=null){
 if(!props.canOpen&&!open.value||busy.value)return
 if(!open.value){
  if(!root.value?.isConnected)return
  open.value=true;root.value.showModal()
  if(!ready.value)load()
  }
 now.value=Date.now()
 go(tab)
 if(!['market','prefs','ai'].includes(tab))refresh()
 if(item)edit(item)
}
function close(action=false){
 if(busy.value)return
 root.value?.close();open.value=false;editor.value=ai.value=null
 q.value=name.value='';marked.value=[];entries.value=[];people.value=[]
 native(action?'commit':'dismiss')
}
function jump(type,...args){
 close(true)
 nextTick(()=>emit(type,...args))
}
function locate(m){
 if(!m||!messages.value.receipts.has(tokenOf(m))){error.value=tr('找不到原文，可能已過期。','Original no longer available.');return}
 jump('locate',inboxId(m),m.key)
}
function toggle(m){
 const id=inboxId(m)
 update(d=>{
  if(favorite(id))d.favorites=d.favorites.filter(f=>f.id!==id)
  else d.favorites.push({id,key:m.key})
 })
}
function when(t){return t?new Date(t).toLocaleString(english.value?'en-GB':'zh-TW',{year:'numeric',month:'numeric',day:'numeric',hour:'2-digit',minute:'2-digit',hourCycle:'h23'}):'—'}
const platform=s=>brands[s]||s
const icons={instagram:Instagram,line:MessageCircle,messenger:MessagesSquare,threads:AtSign}
const jobs=computed(()=>data.value.cards.filter(c=>!['saved','done'].includes(c.state)))
const overdue=computed(()=>jobs.value.filter(c=>hint(c)).length)
const hint=c=>pendingHint(c,messages.value.threads,now.value)
const reasons=computed(()=>({new:tr('有新回音','New message'),replied:tr('已回覆？確認完成','Replied? Mark done'),due:tr('提醒到期','Due')}))
function openLink(c){
 try{
  const url=new URL(linkOf(c.text))
  if(!['http:','https:'].includes(url.protocol)||url.username||url.password)return
  if(confirm(tr('用瀏覽器開啟連結？','Open this link in your browser?')+'\n'+url.href))window.open(url.href,'_blank','noopener,noreferrer')
 }catch{error.value=tr('無法識別網址','Invalid URL')}
}
const currentSpace=computed(()=>data.value.spaces.find(s=>s.id===space.value))
const matching=computed(()=>{
 const term=q.value.trim().toLowerCase(),prefix=term[0],arg=term.slice(1).trim()
 const match=(text,s=term)=>!!text&&text.toLowerCase().includes(s)
 const hits=[]
 if(prefix==='/'||prefix==='>'){
  if(prefix==='/'){
   for(const [key,,title] of nav.value)if(match(title,arg)||match(key,arg))hits.push({title,cmd:key})
   for(const [title,cmd] of [[tr('未讀','Unread'),'unread'],[tr('稍後','Later'),'later']])if(match(title,arg)||match(cmd,arg))hits.unshift({title,cmd})
  }else{
   for(const site of props.sites)if(match(site.name,arg))hits.push({site:site.id,title:site.name,desc:tr('網站','Website')})
   for(const room of props.rooms)if(!room.archived&&room.kind!=='demo'&&match(room.name,arg))hits.push({room:room.id,title:room.name,desc:tr('聊天室','Chat')})
  }
  return hits
 }
 if(prefix==='?')return [{title:tr('先預覽，再選擇 Agent','Review and choose an agent'),ask:term.slice(1).trim()}]
 if(term&&prefix!=='#'){
  for(const p of people.value)if(match(p.name,prefix==='@'?arg:term))hits.push({person:p.id,title:p.name,desc:tr('聯絡人','Person')+' · '+p.links.length})
 }
 let pool=messages.value.latest
 if(prefix==='#'||(term&&prefix!=='@'))pool=messages.value.sorted
 if(filter.value==='unread')pool=term?pool.filter(m=>m.unread):[...messages.value.threads.values()].map(g=>g.find(m=>m.unread)).filter(Boolean)
 for(const m of pool){
  const title=m.title||platform(m.source),desc=bodyOf(m)
  if(term&&!(prefix==='@'?match(title,arg):prefix==='#'?match(desc,arg):match(title)||match(desc)))continue
  hits.push({title,desc:(m.mine?tr('我：','Me: '):'')+desc,m})
  if(hits.length>=limit.value)break
 }
 return hits
})
watch(q,()=>{selected.value=0;limit.value=40})
function move(step){
 const size=matching.value.length
 if(!size)return
 selected.value=(selected.value+step+size)%size
 nextTick(()=>root.value.querySelector('.d-hit.current')?.scrollIntoView({block:'nearest'}))
}
function choose(v){
 if(!v)return
 if(v.m)return locate(v.m)
 if(v.site)return jump('web',v.site)
 if(v.room)return jump('room',v.room)
 if(v.person)return jump('people',v.person)
 if(v.ask!==undefined)return ask(v.ask)
 if(v.cmd==='unread'){go('quick');filter.value='unread';return}
 go(v.cmd)
}
const leftAt=ref(0)
function visibility(){
 // Capture only a timestamp, no conversation or message data.
 if(document.hidden){
  leftAt.value=Date.now()
  try{localStorage.setItem('hub.desk.left',String(leftAt.value))}catch{}
 }else{now.value=Date.now()}
}
const cut=computed(()=>{
 const at=prefs.value.checkpoint
 if(at&&at<=now.value)return at
 return leftAt.value&&leftAt.value<=now.value?leftAt.value:now.value-86400000
})
const arrivals=computed(()=>catchUp(messages.value.sorted,cut.value,now.value))
const groups=computed(()=>[
 ['question',tr('可能需要回覆','Questions')],['event',tr('可能的約定','Possible plans')],['other',tr('其他動態','Other updates')]
].map(([id,title])=>({id,title,items:arrivals.value.filter(m=>classify(m)===id)})))
const saved=computed(()=>data.value.cards.filter(c=>{
 if(page.value==='spaces'&&c.space!==space.value)return false
 if(page.value==='later'&&(!filter.value?['saved','done'].includes(c.state):c.state!==filter.value))return false
 if(page.value!=='later'&&filter.value&&(filter.value==='link'?!linkOf(c.text):filter.value==='file'?!c.file:filter.value!==c.kind))return false
 return (c.title+' '+c.text+' '+c.tags+' '+c.filename).toLowerCase().includes(q.value.trim().toLowerCase())
}).sort((a,b)=>page.value==='later'?Number(!!hint(b))-Number(!!hint(a))||(a.due||Infinity)-(b.due||Infinity)||b.changed-a.changed:b.changed-a.changed))
function edit(m,state='saved'){
 const existing=m?.key&&data.value.cards.find(c=>c.key===m.key&&c.thread===inboxId(m)&&c.space===space.value)
 if(existing){editor.value={...existing};return}
 editor.value={id:uid(),thread:m?inboxId(m):'',key:m?.key||'',title:(m?.title||'').slice(0,120),source:m?.source||'',
   at:stampOf(m||{})||Date.now(),mine:m?.mine?'1':'0',text:(m?bodyOf(m):'').slice(0,16000),state,kind:m?'message':state==='saved'?'note':'task',
   due:state==='waiting'?later('follow'):0,changed:Date.now(),space:space.value,tags:'',file:'',filename:''}
 if(m?.image&&/^data:image\/(png|jpeg|webp);base64,/.test(m.image)&&m.image.length<=2000000){
   editor.value.file=m.image;editor.value.kind='photo';editor.value.filename='photo.'+m.image.split(/[;/]/)[1]
 }
}
function original(c){return messages.value.receipts.get(JSON.stringify([c.thread,c.key]))}
async function removeCard(c){
 if(confirm(tr('刪除此本機副本？原始訊息不受影響。','Remove this copy? The original stays intact.'))){
  if(await update(d=>{d.cards=d.cards.filter(a=>a.id!==c.id)}))marked.value=marked.value.filter(id=>id!==c.id)
 }
}
function saveAnswer(text){
 const prev=space.value
 newText(text,tr('Agent 回覆','Agent response'))
 if(editor.value)editor.value.space=prev
}
function newText(text,title='',site=''){
 show('saved');if(!open.value)return
 edit(null);Object.assign(editor.value,{text:text.slice(0,16000),title:title.slice(0,120),source:site})
}
function changeState(c,state){
 c.state=state;c.due=state==='waiting'?later('follow'):0
}
async function store(){
 const card={...editor.value,changed:Date.now()}
 if(!card.title.trim())return
 if(await update(d=>{d.cards=[card,...d.cards.filter(c=>c.id!==card.id)]})){
  editor.value=null;note(props.demo?tr('已加入範例，離開即清除。','Saved until you exit the demo.'):tr('已加密保存在本機','Saved locally'))
 }
}
function laterCard(c,right){
 update(d=>{
  const a=d.cards.find(i=>i.id===c.id)
  if(!a)return
  if(right)changeState(a,'done')
  else{a.due=later('tomorrow');if(['saved','done'].includes(a.state))a.state='reply'}
  a.changed=Date.now()
 })
}
let touch
function swipe(e,c){
 const t=e.changedTouches[0]
 if(touch&&touch.id===c.id&&Math.abs(t.clientX-touch.x)>75&&Math.abs(t.clientY-touch.y)<35)laterCard(c,t.clientX>touch.x)
 touch=null
}
async function loadFile(e){
 const file=e.target.files[0];e.target.value=''
 if(!file)return
 if(file.size>1500000||!file.size){error.value=tr('單個附件上限 1.5 MB','File limit 1.5 MB');return}
 const current=editor.value,r=new FileReader()
 r.onload=()=>{
  if(!current||editor.value!==current)return
  current.file=String(r.result).replace(/^data:[^,]+,/,/^image\/(jpeg|png|webp)$/.test(file.type)?'data:'+file.type+';base64,':'data:application/octet-stream;base64,')
  current.filename=file.name.slice(-120);current.kind=current.file.startsWith('data:image/')?'photo':'file'
  current.title||=current.filename
 }
 r.readAsDataURL(file)
}
async function addSpace(){
 const label=name.value.trim()
 if(!label)return
 const id=uid()
 if(await update(d=>{d.spaces.push({id,name:label,note:''})})){space.value=id;name.value=''}
}
async function removeSpace(){
 if(!confirm(tr('移除主題？內容將留在收藏夾。','Remove this space? Keep all saved items.')))return
 if(await update(d=>{d.spaces=d.spaces.filter(s=>s.id!==space.value);for(const c of d.cards)if(c.space===space.value)c.space=''}))space.value=''
}
function ask(text='',m=null,task='',mode='compose'){
 const spaceId=space.value
 go('ai');space.value=spaceId
 if(props.demo)demoPrompt.value=tr('請幫我整理週末活動與需要回覆的問題。','Summarize the ride and questions to answer.')+'\n\n'+text
 ai.value={text,m,task,mode}
}
function answer(body,origin){
 show('ai')
 if(open.value)ai.value={text:'',m:original(origin),answer:body,mode:'compose'}
}
function batchAI(){
 const sources=page.value==='catch'?arrivals.value.filter(m=>marked.value.includes(tokenOf(m))).map(m=>({m,text:bodyOf(m)})):
   data.value.cards.filter(c=>marked.value.includes(c.id)).map(c=>({m:original(c),text:c.text}))
 ask(sources.map((r,i)=>'['+(i+1)+'] '+r.text).join('\n\n'),null,'summary')
 ai.value.sources=sources.map(r=>r.m)
}
function nextUnread(){
 const rows=messages.value.sorted.filter(m=>m.unread)
 const start=rows.findIndex(m=>m.key===props.activeItem?.key)
 if(rows.length)locate(rows[(start+1)%rows.length])
 else{show();filter.value='unread'}
}
function event({data:d}){
 if(d?.type!=='hub-desk-v1')return
 conflicts.value=d.conflicts||[];mini.value=!!d.mini
 if(d.resources)resources.value=d.resources
 if(!props.canOpen||busy.value)return
 if(d.action==='quick'){
  if(!open.value)show()
  else if(!editor.value&&page.value==='quick')close()
  else search.value?.focus()
 }
 if(d.action==='mini'&&!open.value&&d.mini)show()
 if(open.value)return
 if(d.action==='unread')nextUnread()
 if(d.action==='bookmark')show('saved',props.activeItem)
 if(d.action==='switch'&&props.sites.length){
  const i=props.sites.findIndex(s=>s.active)
  emit('web',props.sites[(i+1)%props.sites.length].id)
 }
}
let dueSet=new Set()
function tick(){
 now.value=Date.now()
 const due=jobs.value.filter(c=>c.due&&c.due<=now.value)
 const ids=due.map(c=>c.id+'/'+c.due)
 if(!focus.value&&ids.some(id=>!dueSet.has(id))){
  native('due');emit('notice',tr('有待處理事項到期','A reminder is due'))
  dueSet=new Set(ids)
 }
}
onMounted(()=>{
 if(props.demo){
  const model=freshDesk()
  model.spaces=[{id:'ride',name:tr('週六單車行','Saturday ride'),note:''}]
  data.value=model;ready.value=true
  return
 }
 try{leftAt.value=Number(localStorage.getItem('hub.desk.left'))||0}catch{}
 document.addEventListener('visibilitychange',visibility)
 window.addEventListener('pagehide',visibility)
 load();timer=setInterval(tick,15000);window.chrome?.webview?.addEventListener('message',event)})
onUnmounted(()=>{document.removeEventListener('visibilitychange',visibility);window.removeEventListener('pagehide',visibility);clearInterval(timer);clearTimeout(noticeTimer);window.chrome?.webview?.removeEventListener('message',event)})
defineExpose({show,open,busy,overdue,starred,locate,nextUnread,newText,answer,focus})
</script>
<template>
 <dialog ref="root" class="daily" :class="{mini}" @cancel.prevent="editor?editor=null:close()" aria-label="Nova Deck">
  <template v-if="open">
   <header class="d-bar">
    <strong><SquareStack/> Nova Deck</strong><small v-if="demo">{{tr('示範 · 離開即清除','Demo · temporary')}}</small>
    <span class="d-fill"></span>
    <button v-if="focus" @click="go('prefs')" class="d-tag">{{tr('專注中','Focus on')}}</button>
    <button v-if="desktop" @click="native('privacy')" :title="tr('隱私遮罩','Privacy screen')"><LockKeyhole/></button>
    <button v-if="desktop" @click="native('mini')" :aria-pressed="mini" :title="tr('迷你置頂視窗','Compact always on top')"><PanelTopOpen/></button>
    <button class="d-close" :disabled="busy" @click="close()" :aria-label="tr('關閉','Close')"><X/></button>
   </header>
   <div v-if="error||feedback" :role="error?'alert':'status'" class="d-info" :class="{bad:error}">{{error||feedback}} <button @click="error=feedback=''">×</button></div>
   <div class="d-layout">
    <nav class="d-nav">
     <button v-for="[id,icon,title] in nav" :key="id" :data-go="id" :aria-pressed="page===id" :disabled="busy" @click="go(id)">
      <component :is="icon"/>{{title}} <b v-if="id==='later'&&jobs.length">{{jobs.length}}</b>
     </button>
    </nav>
    <section class="d-body">
     <div v-if="!ready" class="d-empty"><button @click="load">{{tr('重新載入','Reload')}}</button></div>
     <fieldset v-else-if="editor" class="d-stack d-edit" :disabled="busy">
      <div class="d-line"><button @click="editor=null"><ArrowLeft/></button><h2>{{tr('保存至工作區','Save to workspace')}}</h2><span class="d-fill"></span>
       <button v-if="original(editor)" @click="toggle(original(editor))" :aria-pressed="favorite(editor.thread)"><Star/>{{tr('常用','Favorite')}}</button></div>
      <div v-if="editor.source" class="d-muted">{{platform(editor.source)}} · {{when(editor.at)}}</div>
      <input v-model="editor.title" maxlength="120" :placeholder="tr('名稱','Title')" class="d-title">
      <textarea v-model="editor.text" rows="4" maxlength="16000" :placeholder="tr('訊息、網址或備註…','Text, URL or note…')"></textarea>
      <div class="d-line">
       <select v-model="editor.space" class="d-fill"><option value="">{{tr('所有收藏','Unfiled')}}</option><option v-for="s in data.spaces" :key="s.id" :value="s.id">{{s.name}}</option></select>
       <select class="d-kind" v-model="editor.kind"><option v-for="[k,n] in Object.entries({message:tr('訊息','Message'),link:tr('連結','Link'),task:tr('待辦','Task'),note:tr('筆記','Note'),chat:tr('相關對話','Chat'),photo:tr('圖片','Photo'),file:tr('檔案','File')})" :value="k" :key="k">{{n}}</option></select>
      </div>
      <input v-model="editor.tags" maxlength="180" :placeholder="tr('標籤，例如 旅行 餐廳','Tags, e.g. travel food')">
      <div v-if="!demo" class="d-line"><label class="d-upload"><Plus/>{{tr('附件','File')}} · 1.5 MB<input type="file" hidden @change="loadFile"></label>
       <button v-if="editor.file" @click="editor.file=editor.filename='';editor.kind='note'">{{editor.filename}} <X/></button>
      </div>
      <div class="d-line d-wrap"><button v-for="(s,k) in status" :key="k" :data-state="k" :aria-pressed="editor.state===k" @click="changeState(editor,k)">{{s}}</button></div>
      <template v-if="!['saved','done'].includes(editor.state)">
       <div class="d-line d-wrap"><span>{{tr('提醒','Reminder')}}</span><button @click="editor.due=later('tonight')">{{tr('今晚','Tonight')}}</button><button @click="editor.due=later('tomorrow')">{{tr('明天','Tomorrow')}}</button><button @click="editor.due=later('follow')">{{tr('三天後','In 3 days')}}</button>
       <input type="datetime-local" :value="dateField(editor.due)" @input="editor.due=Date.parse($event.target.value)||0"></div>
      </template>
      <small v-if="!demo">{{tr('保存一份獨立副本，清除來源後仍會保留。刪除請至收藏夾。','Saves a separate copy. Remove it from Saved even if the original is deleted.')}}</small>
      <div class="d-line d-wrap">
       <button v-if="!demo" @click="ask(editor.text,original(editor),'','share')"><Share2/>{{tr('分享','Share')}}</button>
       <button @click="ask(editor.text,original(editor))"><Sparkles/>Agent</button>
       <span class="d-fill"></span>
       <button class="d-primary d-save" :disabled="!editor.title.trim()" @click="store"><Check/>{{tr('確認保存','Save')}}</button>
      </div>
     </fieldset>
     <template v-else-if="page==='quick'">
      <label class="d-find"><Search/><input ref="search" class="d-search" type="search" v-model="q" :placeholder="tr('找人、搜尋訊息，或輸入指令…','Find people, messages or actions…')" @keydown.down.prevent="move(1)" @keydown.up.prevent="move(-1)" @keydown.enter.prevent="!$event.isComposing&&choose(matching[selected])"/></label>
      <div class="d-line d-wrap d-prefixes">
       <button v-for="[p,n] in [['@',tr('找人','People')],['#',tr('訊息','Text')],['/',tr('操作','Actions')],['>',tr('切換','Switch')],['?','Agent']]" :key="p" @click="q=p;search.focus()">{{p}} {{n}}</button>
       <button @click="filter=filter?'':'unread'" :aria-pressed="!!filter">{{tr('未讀','Unread')}}</button>
      </div>
      <div v-if="starred.length&&!q" class="d-favorites">
       <button v-for="m in starred" :key="inboxId(m)" @click="locate(m)"><Star/><span><SocialText :text="m.title||''"/></span><small>{{platform(m.source)}}</small></button>
      </div>
      <div class="d-line d-section"><h3>{{q?tr('搜尋結果','Results'):tr('最近對話','Recent chats')}}</h3><span class="d-fill"></span><small>{{tr('↑ ↓ 選擇　Enter 開啟','↑ ↓ select · Enter open')}}</small></div>
      <div v-for="(v,i) in matching" :key="i" class="d-hit" :class="{current:i===selected}">
       <button class="d-result" @click="choose(v)">
        <span v-if="v.m" class="d-person" :class="{fresh:v.m.unread}"><SocialAvatar :item="v.m" :app="{name:platform(v.m.source),icon:icons[v.m.source]||MessagesSquare}"/></span>
        <span v-else class="d-symbol"><SocialText :text="socialInitial(v.title)"/></span>
        <span class="d-fill"><strong><SocialText :text="v.title"/></strong><small><SocialText :text="v.desc||(v.m?tr('只有通知，沒有內文','Preview unavailable'):'')"/></small></span>
        <small v-if="v.m">{{platform(v.m.source)}}<br>{{when(stampOf(v.m))}}</small>
       </button>
       <template v-if="v.m">
        <button class="d-star" :aria-label="tr('常用','Favorite')" :aria-pressed="favorite(inboxId(v.m))" @click="toggle(v.m)"><Star/></button>
        <button class="d-more" :aria-label="tr('收藏或稍後處理','Save or follow up')" @click="edit(v.m)"><Ellipsis/></button>
       </template>
      </div>
      <p v-if="!matching.length" class="d-empty">{{tr('沒有符合的結果。可輸入 / 瀏覽操作。','No results. Type / for commands.')}}</p>
      <button v-if="matching.length>=limit" @click="limit+=40">{{tr('顯示更多','More')}}</button>
     </template>
     <template v-else-if="page==='catch'">
      <h2>{{tr('離開期間','Catch up')}}</h2>
      <p class="d-muted">{{tr('從','Since')}} {{when(cut)}} · {{tr('只統計時間可確認的新預覽，不含匯入、靜音或僅有日期的紀錄。','Timed incoming previews only. Imports, muted and date-only entries are excluded.')}}</p>
      <div class="d-line d-wrap d-count">
       <strong>{{arrivals.length}}</strong>{{tr('則來訊','messages')}} · {{new Set(arrivals.map(inboxId)).size}} {{tr('段對話','chats')}} · {{new Set(arrivals.map(m=>m.source)).size}} {{tr('個來源','sources')}}
       <span class="d-fill"></span>
       <button @click="update(d=>d.prefs.checkpoint=now)">{{tr('看到這裡','Caught up')}}</button>
      </div>
      <div class="d-line d-wrap"><button @click="marked=[];update(d=>d.prefs.checkpoint=0)">{{tr('上次離開','Last away')}}</button><button v-for="h in [8,24,72]" :key="h" @click="marked=[];update(d=>d.prefs.checkpoint=Date.now()-h*3600000)">{{h}}h</button>
       <button class="d-primary" :disabled="!marked.length" @click="batchAI"><Sparkles/>{{tr('預覽摘要請求','Review prompt')}} · {{marked.length}}</button>
      </div>
      <p class="d-muted">{{tr('依文字線索分類，可能不完整。勾選後才能交給 Agent。','Keyword hints from available previews. Review selections before sharing.')}}</p>
      <p class="d-muted" v-for="(state,id) in health" :key="id" v-show="state!=='ready'">{{platform(id)}} · {{state}}</p>
      <template v-for="g in groups" :key="g.id">
       <h3 v-if="g.items.length">{{g.title}} · {{g.items.length}}</h3>
       <div v-for="m in g.items.slice(0,limit)" :key="tokenOf(m)" class="d-line d-arrival">
        <input type="checkbox" v-model="marked" :value="tokenOf(m)" :disabled="!bodyOf(m)||marked.length>=10&&!marked.includes(tokenOf(m))">
        <button class="d-result" @click="locate(m)"><span class="d-fill"><strong><SocialText :text="m.title||''"/> · {{platform(m.source)}}</strong><small><SocialText :text="bodyOf(m)||'—'"/></small></span></button>
        <button @click="edit(m,'reply')"><Clock3/>{{tr('稍後','Later')}}</button>
       </div>
      </template>
      <p v-if="!arrivals.length" class="d-empty">{{tr('這段時間沒有符合條件的新來訊。','No matching arrivals.')}}</p>
      <button v-if="groups.some(g=>g.items.length>limit)" @click="limit+=40">{{tr('顯示更多','More')}}</button>
     </template>
     <template v-else-if="['spaces','saved','later'].includes(page)">
      <div class="d-line"><button v-if="space" @click="go('spaces')"><ArrowLeft/></button><h2 class="d-fill">{{currentSpace?.name||nav.find(x=>x[0]===page)[2]}}</h2>
       <button v-if="space" @click="removeSpace"><Trash2/></button>
       <button v-if="page!=='spaces'||space" class="d-primary d-new" @click="edit(null,page==='later'?'reply':'saved')"><Plus/>{{tr('新增','New')}}</button>
      </div>
      <template v-if="page==='spaces'&&!space">
       <p class="d-muted">{{tr('把不同平台的對話、連結、筆記和待辦放在同一個主題。','Bring conversations, links, notes and tasks together.')}}</p>
       <form class="d-line" @submit.prevent="addSpace"><input class="d-fill d-new-space" maxlength="72" v-model="name" :placeholder="tr('主題名稱，例如 沖繩旅行','Space name')"><button class="d-primary" :disabled="!name.trim()"><Plus/>{{tr('建立','Create')}}</button></form>
       <div class="d-grid">
        <button class="d-space" v-for="s in data.spaces" :key="s.id" @click="space=s.id"><FolderHeart/><strong>{{s.name}}</strong><small>{{data.cards.filter(c=>c.space===s.id).length}} {{tr('項','items')}} · {{jobs.filter(c=>c.space===s.id).length}} {{tr('待辦','open')}}</small></button>
       </div>
      </template>
      <template v-else>
       <div class="d-line d-wrap">
        <input ref="search" class="d-fill" type="search" v-model="q" :placeholder="tr('搜尋內容、標籤或檔名','Text, tag or file name')">
        <select v-if="page==='later'" v-model="filter"><option value="">{{tr('未完成','Open')}}</option><option v-for="(v,k) in status" v-show="k!=='saved'" :key="k" :value="k">{{v}}</option></select>
        <select v-else v-model="filter"><option value="">{{tr('全部','All')}}</option><option value="link">{{tr('連結','Links')}}</option><option value="file">{{tr('附件','Files')}}</option><option value="photo">{{tr('圖片','Photos')}}</option><option value="chat">{{tr('相關對話','Chats')}}</option><option value="task">{{tr('待辦','Tasks')}}</option></select>
        <button class="d-primary" v-if="marked.length" @click="batchAI"><Sparkles/>{{tr('選取','Review')}} {{marked.length}}</button>
       </div>
       <p v-if="page==='later'" class="d-muted">{{tr('右滑完成，左滑延到明天。收到新訊息或有回覆證據時會提示你核對。','Swipe right to finish or left to snooze. Review hints before marking complete.')}}</p>
       <p v-if="!saved.length" class="d-empty">{{tr('這裡還沒有項目。在收件匣按訊息旁的書籤，或在這裡新增。','Use the bookmark beside a message or create an item here.')}}</p>
       <article v-for="c in saved.slice(0,limit)" :key="c.id" class="d-card" @touchstart.passive="touch={id:c.id,x:$event.touches[0].clientX,y:$event.touches[0].clientY}" @touchend.passive="swipe($event,c)">
        <div class="d-line"><input type="checkbox" :value="c.id" v-model="marked" :disabled="!c.text||marked.length>=10&&!marked.includes(c.id)">
         <button class="d-fill d-caption" @click="editor={...c}"><span><SocialText :text="c.title"/></span></button>
         <small>{{c.source?platform(c.source)+' · ':''}}{{status[c.state]}}</small>
         <button @click="editor={...c}"><Ellipsis/></button>
        </div>
        <p class="d-copy"><SocialText :text="c.text||''"/></p>
        <img v-if="c.file?.startsWith('data:image/')" class="d-image" :src="c.file" alt="">
        <a v-if="c.file" :href="c.file" :download="c.filename">{{c.filename}}</a>
        <div class="d-line d-wrap"><small class="d-fill">{{c.tags}} {{c.due?when(c.due):''}}</small><b v-if="hint(c)" class="d-tag">{{reasons[hint(c)]}}</b></div>
        <div class="d-line d-wrap">
         <button v-if="!demo&&linkOf(c.text)" @click="openLink(c)"><ArrowUpRight/>{{tr('開啟連結','Open link')}}</button>
         <button v-if="original(c)" @click="locate(original(c))"><ArrowUpRight/>{{tr('原文','Source')}}</button>
         <button v-if="!demo&&c.text" @click="ask(c.text,original(c),'','share')"><Share2/>{{tr('分享','Share')}}</button>
         <button v-if="c.text" @click="ask(c.text,original(c))"><Sparkles/>Agent</button>
         <button v-if="c.state!=='done'" @click="laterCard(c,true)"><Check/>{{tr('完成','Done')}}</button>
         <button v-if="c.state!=='saved'" @click="laterCard(c,false)"><Clock3/>{{tr('明天','Tomorrow')}}</button>
         <span class="d-fill"></span><button @click="removeCard(c)" :aria-label="tr('刪除','Delete')"><Trash2/></button>
        </div>
       </article>
       <button v-if="saved.length>limit" @click="limit+=40">{{tr('顯示更多','More')}}</button>
      </template>
     </template>
     <div v-else-if="demo&&page==='ai'" class="d-stack">
      <h2>{{tr('預覽 AI 草稿','Preview AI draft')}}</h2>
      <small>{{tr('這裡只編輯範例文字，不會連接 AI 或傳送。','Edit this local sample. No AI connection or delivery.')}}</small>
      <textarea rows="8" maxlength="4000" v-model="demoPrompt" :placeholder="tr('在離開期間勾選來訊，試試預覽摘要。','Select messages in Catch up to preview a prompt.')"></textarea>
      <button @click="go('catch')">{{tr('選擇範例訊息','Choose sample messages')}}</button>
     </div>
     <DeskAI v-else-if="page==='ai'" :initial="ai" :entries="entries" :destinations="destinations" :messages="messages" :data="data" :update="update" :api="api" :stage="stage" :place="place" :busy="busy" :space="space" @note="note" @error="error=$event" @close="close(true)" @busy="busy=$event" @save="saveAnswer" @locate="locate"/>
     <DeskSystem v-else @site-order="emit('site-order',$event)" :page="page" :usage="usage" :prefs="prefs" :entries="entries" :catalog="catalog" :data="data" :update="update" :native="native" :resources="resources" :conflicts="conflicts" :sites="sites" :api="api" :desktop="desktop" :busy="busy" @extensions="jump('extensions',$event)" @note="note" @error="error=$event" @refresh="refresh();emit('refresh')"/>
    </section>
   </div>
  </template>
 </dialog>
</template>
