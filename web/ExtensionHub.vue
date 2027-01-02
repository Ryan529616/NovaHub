<script setup>
import {ref,computed,onMounted,onBeforeUnmount,nextTick,watch} from 'vue'
import {Puzzle,X,Plus,Users,MessageCircle,Bot,Check,RefreshCw,Trash2,ArrowLeft,ArrowUp,Link2,Unlink,ChevronRight,ShieldCheck,TriangleAlert,FolderOpen,Search,LockKeyhole} from 'lucide-vue-next'
import {tr,english} from './language'
import {socialInitial} from './socialDisplay'
import ReplyComposer from './ReplyComposer.vue'
import PersonalMark from './PersonalMark.vue'
import {FileText,Paperclip,CornerUpLeft,ArrowUpRight,Download} from 'lucide-vue-next'
import {brands,channels,resolveLink,personTimeline,linkRequest,deliveryLabel,composeAnchor,linkedOriginal} from './extensionInbox'

const props=defineProps({marketStart:[String,Object],api:Function,localReply:Function,webEnabled:Boolean,openedSites:Array,local:Array,drafts:Map,peopleStart:Object})
const emit=defineEmits(['close','locate','open-web','web-change','archive','excerpt'])
const root=ref(),scroll=ref(),editor=ref()
const model=ref({extensions:[],people:[]})
const repeat=ref(false),proposal=ref(null),recipient=ref('')
const busy=ref(false),error=ref(''),info=ref(''),path=ref(''),review=ref(),trusted=ref(false)
const tab=ref('manage'),selected=ref(''),thread=ref(''),picker=ref(false),name=ref(''),query=ref('')
const picked=ref(null),pendingSend=ref(null),confirm=ref(null),personKey=ref('')
const entries=computed(()=>model.value.extensions)
const people=computed(()=>model.value.people)
const executables=computed(()=>entries.value.filter(e=>e.kind!=='web'))
const addingSite=ref(false),newName=ref(''),newUrl=ref('https://'),newIcon=ref(''),consent=ref(false)
const siteHost=computed(()=>{try{return new URL(newUrl.value).hostname}catch{return ''}})
function addSite(){
 if(!consent.value||!newName.value.trim()||!siteHost.value)return
 request('addSite',{name:newName.value.trim(),home:newUrl.value.trim(),icon:newIcon.value.trim(),confirmed:true},()=>{
   addingSite.value=consent.value=false;newName.value=newIcon.value='';newUrl.value='https://'
   info.value=tr('已加入側欄，點開才會連線。','Added. Connects only when opened.')
 })
}
function archive(site){
 root.value?.close();emit('archive',site)
}
function useExcerpt(m){
 if(!sourceOf(m)?.archive)return
 root.value?.close();emit('excerpt',{site:sourceOf(m).source,title:m.platform+' · '+sourceOf(m).title,selection:m.text,mine:m.mine,thread:sourceOf(m).archive})
}
const personal=computed(()=>[['discord','Discord','discord.com'],['telegram','Telegram','web.telegram.org'],...entries.value.filter(e=>e.kind==='web'&&e.id.startsWith('web.site-')).map(e=>[e.id.slice(4),e.name,new URL(e.home).host])].map(([site,name,host])=>{
 const entry=entries.value.find(e=>e.kind==='web'&&e.id==='web.'+site)
 return {site,name,host,entry,available:!!entry?.enabled&&model.value.webSites?.includes(site),open:props.openedSites?.includes(site)}
}))
const shortcuts=computed(()=>personal.value.filter(s=>s.available))
function launch(site){
 if(!props.webEnabled||!shortcuts.value.some(x=>x.site===site)||busy.value)return
 root.value?.close()
 emit('open-web',site)
}
const agent=computed(()=>tab.value==='agent')
const mode=computed(()=>tab.value==='people')
const current=computed(()=>mode.value?chosenRoute.value?.entry:entries.value.find(i=>i.instance===selected.value&&i.enabled&&i.kind===tab.value))
const active=computed(()=>entries.value.filter(i=>i.enabled&&i.kind===tab.value))
const personSearch=ref(''),preferred=ref(''),changeName=ref(false),alias=ref('')
const filteredPeople=computed(()=>people.value.filter(p=>p.name.toLowerCase().includes(personSearch.value.toLowerCase())))
const occupied=c=>props.drafts.has(c.id)||props.drafts.has(c.id+'#rich')
// One linked chat is the only way to answer. With more, the owner chooses.
const only=computed(()=>person.value?.links.length===1?person.value.links[0].id:'')
const routeId=computed(()=>preferred.value||person.value?.preferred||only.value)
const chosenRoute=computed(()=>routes.value.find(r=>r.link.id===routeId.value)?.route)
// Opened from the sidebar as People, this is a page beside it. Otherwise it is a window above everything.
const page=!!props.peopleStart
const rich=computed(()=>!!channel.value?.entry?.capabilities.includes('sendRich'))
const connected=computed(()=>channels(entries.value))
const chats=computed(()=>connected.value.filter(c=>c.entry.instance===selected.value))
const channel=computed(()=>mode.value?(chosenRoute.value?.entry?chosenRoute.value:null):chats.value.find(c=>c.id===thread.value))
const person=computed(()=>people.value.find(p=>p.id===personKey.value))
// The same face in the list and above the chat.
const faces=computed(()=>new Map(people.value.map(p=>[p.id,p.links.map(l=>resolveLink(l,props.local,connected.value)?.avatar).find(Boolean)||''])))
const shown=new Map()
const routes=computed(()=>person.value?.links.map(link=>({link,route:resolveLink(link,props.local,connected.value,shown.get(link.id))}))||[])
watch(routes,list=>{for(const {link,route} of list)if(route?.follow)shown.set(link.id,new Set(route.messages.map(m=>m.id)))},{immediate:true,flush:'sync'})
const feed=computed(()=>mode.value?personTimeline(routes.value.map(r=>r.route)):
  agent.value?current.value?.history||[]:channel.value?.messages||[])
const draftKey=computed(()=>agent.value?current.value?.instance:channel.value?.id)
const extras=computed(()=>props.drafts.get(draftKey.value+'#rich')||{})
function setExtra(field,value){
 const key=draftKey.value+'#rich',next={...extras.value,[field]:value}
 if(value==null)delete next[field]
 if(next.replyTo||next.image||next.file)props.drafts.set(key,next)
 else props.drafts.delete(key)
}
const excerpt=ref(null)
const anchor=ref(''),localEditor=ref(null),located=ref(''),zoom=ref('')
const canFile=computed(()=>rich.value&&channel.value.entry.capabilities.includes('sendFiles'))
const quotation=computed(()=>excerpt.value&&feed.value.find(m=>m.route===chosenRoute.value?.id&&m.route===excerpt.value.route&&m.id===excerpt.value.id&&m.text===excerpt.value.text))
const localComposer=computed(()=>mode.value&&chosenRoute.value?.source&&props.localReply?.(chosenRoute.value,anchor.value))
const routeToken=computed(()=>JSON.stringify([mode.value,personKey.value,routeId.value,chosenRoute.value?.id]))
watch(routeToken,()=>{
 excerpt.value=null
 zoom.value=''
 anchor.value=composeAnchor(chosenRoute.value)
 located.value=''
},{immediate:true,flush:'sync'})
const messageKey=m=>m.key||m.id
function sourceOf(m){
 return mode.value?routes.value.find(r=>r.route?.id===m.route)?.route:channel.value
}
function attachmentName(f){
 const bytes=f.data.length*.75-(f.data.endsWith('==')?2:f.data.endsWith('=')?1:0)
 return f.name+' · '+(bytes<1024?bytes+' B':Math.ceil(bytes/1024)+' KiB')
}
function quoteText(m){
 const parent=linkedOriginal(m,feed.value)
 return m.quote||parent?.text||parent?.file?.name||(parent?.image?tr('圖片','Photo'):tr('引用原文未保留','Original not saved'))
}
function reveal(m){
 if(!m){info.value=tr('原文已不在本機紀錄中。','Original no longer available.');return}
 located.value=messageKey(m)
 nextTick(()=>{
  const el=[...scroll.value?.querySelectorAll('[data-line]')||[]].find(e=>e.dataset.line===located.value)
  el?.scrollIntoView({block:'center',behavior:'instant'})
  el?.focus({preventScroll:true})
 })
}
function original(m){
 const c=sourceOf(m)
 if(!c)return
 if(c.source){root.value.close();emit('locate',c.id,m.original);return}
 go(c);nextTick(()=>reveal(channel.value?.messages.find(row=>row.id===m.id)))
}
function replyHere(m,quote=false){
 const route=sourceOf(m)
 if(!route||busy.value||pendingSend.value)return
 if(mode.value){
  const link=routes.value.find(r=>r.route?.id===route.id)?.link
  if(!link)return
  preferred.value=link.id
 }
 if(route.source){
  anchor.value=m.anchor
  excerpt.value=m.text?{route:route.id,id:m.id,text:m.text}:null
  nextTick(()=>localEditor.value?.focus())
 }else{
  if(quote&&rich.value&&channel.value?.id===route.id&&route.entry.send)setExtra('replyTo',m.id)
  nextTick(()=>editor.value?.focus())
 }
}
function focusHold(){
 excerpt.value=null
 const item=chosenRoute.value?.messages.find(m=>m.held)
 if(item)anchor.value=item.id
}
let fileTicket=0
watch(draftKey,()=>{fileTicket++;zoom.value=''},{flush:'sync'})
async function attach(event){
 const file=event.target.files?.[0],key=draftKey.value,ticket=++fileTicket
 event.target.value=''
 if(!file||!rich.value||!key)return
 const picture=['image/png','image/jpeg'].includes(file.type)
 const doc=canFile.value&&/\.(pdf|txt|md)$/i.test(file.name)
 if((!picture&&!doc)||!file.size||file.size>262144){
  error.value=tr('請選擇支援的附件，單檔上限 256 KiB。','Choose a supported attachment up to 256 KiB.');return
 }
 error.value=''
 try{
  const encoded=await new Promise((resolve,reject)=>{
   const r=new FileReader()
   r.onload=()=>resolve(r.result)
   r.onerror=r.onabort=reject
   r.readAsDataURL(file)
  })
  if(fileTicket!==ticket||draftKey.value!==key||busy.value||pendingSend.value||!rich.value)return
  if(picture){
   setExtra('file',null);setExtra('image',encoded)
  }else if(canFile.value){
   setExtra('image',null);setExtra('file',{name:file.name,data:encoded.split(',')[1]})
  }
 }catch{error.value=tr('無法讀取附件。','Cannot read attachment.')}
}
function download(file){
 // Never auto-open a connector document. Use a local blob, not a remote URL.
 const bytes=Uint8Array.from(atob(file.data),c=>c.charCodeAt(0))
 const href=URL.createObjectURL(new Blob([bytes],{type:'application/octet-stream'}))
 const a=document.createElement('a')
 a.href=href;a.download=file.name;a.click()
 setTimeout(()=>URL.revokeObjectURL(href),30000)
}
const quoteOf=id=>channel.value?.messages.find(m=>m.id===id)
const draft=computed({
 get:()=>props.drafts.get(draftKey.value)||'',
 set:value=>{if(draftKey.value){if(value)props.drafts.set(draftKey.value,value);else props.drafts.delete(draftKey.value)}}
})
const options=computed(()=>[...connected.value,...props.local].filter(c=>[c.title,c.platform].some(x=>x.toLowerCase().includes(query.value.toLowerCase()))))
const samples=computed(()=>[
 ['postcard','Postcard',MessageCircle,tr('離線訊息收發','Offline messages')],
 ['pocket','Pocket',MessageCircle,tr('第二個模擬平台','A second local inbox')],
 ['notebook','Notebook',Bot,tr('離線清單助手','Offline checklist agent')],
 ['lagoon','Lagoon',MessageCircle,tr('圖片、引用與送達狀態','Photos, quotes and receipts')],
 ['parcel','Parcel',Paperclip,tr('檔案、圖片與引用','Files, photos and replies')],
 ['node-echo','Echo JS',Bot,tr('需要 Node.js','Requires Node.js')]
])
const tabs=computed(()=>[
 ['messaging',MessageCircle,tr('通訊','Chats')],['people',Users,tr('聯絡人','People')],
 ['agent',Bot,'Agents'],['manage',Puzzle,tr('管理','Manage')]
])
const kindLabel=e=>e.kind==='agent'?'Agent':tr('通訊','Messaging')
const stamp=m=>!m.at?'—':(m.estimated?'≈ ':'')+new Date(m.at).toLocaleString(english.value?'en-GB':'zh-TW',
 {year:new Date(m.at).getFullYear()===new Date().getFullYear()?undefined:'numeric',month:'numeric',day:'numeric',...(m.dayOnly?{}:{hour:'2-digit',minute:'2-digit',hourCycle:'h23'})})
const bound=e=>({id:e.id,instance:e.instance})
const sync=e=>request('sync',bound(e),()=>{if(!channel.value&&current.value?.instance===e.instance)thread.value=chats.value[0]?.id||''})
function reset(){addingSite.value=false;located.value='';zoom.value='';preferred.value='';changeName.value=false;proposal.value=null;repeat.value=false;error.value=info.value='';confirm.value=review.value=pendingSend.value=null;trusted.value=picker.value=false;picked.value=null}
function leave(){
 if(busy.value)return
 if(addingSite.value){addingSite.value=false;return}
 if(zoom.value){zoom.value='';return}
 if(confirm.value){confirm.value=null;return}
 if(proposal.value){proposal.value=null;return}
 if(pendingSend.value){
  const ticket=pendingSend.value.ticket
  pendingSend.value=null;repeat.value=false
  request('cancel',{ticket});return
 }
 if(review.value){review.value=null;return}
 if(picker.value){picker.value=false;return}
 root.value?.close();emit('close')
}
function show(key,entry=null){
 if(busy.value)return
 reset();tab.value=key
 selected.value=entry?.instance||active.value[0]?.instance||''
 thread.value=chats.value[0]?.id||''
 if(!person.value)personKey.value=people.value[0]?.id||''
}
function go(c){
 if(c.source){root.value?.close();emit('locate',c.id);return}
 show('messaging',c.entry);thread.value=c.id
}
function chooseThread(c){reset();thread.value=c.id}
function selectPerson(p){reset();personKey.value=p.id}
function rename(){
 if(!person.value||!alias.value.trim())return
 request('renamePerson',{person:person.value.id,name:alias.value.trim(),confirmed:true},()=>{changeName.value=false})
}
function saveRoute(){
 if(chosenRoute.value&&preferred.value)request('prefer',{person:person.value.id,link:preferred.value})
}
async function request(op,params={},after){
 if(busy.value)return
 busy.value=true;error.value=info.value=''
 try{
  const result=await props.api('extensions',{op,...params})
  if(result.extensions){
   const changed=JSON.stringify(result.webSites||[])!==JSON.stringify(model.value.webSites||[])
   model.value=result
   if(changed&&props.webEnabled)emit('web-change')
  }
  after?.(result)
 }catch(e){
  error.value=e.message
  if(op==='send'||op==='install'||op==='prepare'){
   review.value=pendingSend.value=null
   try{const latest=await props.api('extensions',{op:'list'});if(latest.extensions)model.value=latest}catch{}
  }
 }finally{busy.value=false}
}
function inspect(location,entry){
 trusted.value=false
 request('inspect',entry?bound(entry):{path:location},r=>{review.value=r})
}
const updating=computed(()=>review.value?.review.replaces||null)
function install(){
 if(!review.value||(!trusted.value&&review.value.review.kind!=='web'))return
 request('install',{ticket:review.value.ticket,trusted:true},r=>{
  const was=updating.value,kind=review.value.review.kind,name=review.value.review.name,version=review.value.review.version
  review.value=null;path.value='';trusted.value=false
  info.value=was&&kind==='web'?name+tr(' 已重新加入側欄。',' is back in the sidebar.'):was?name+' '+version+tr(' 已更新，對話和聯絡人都保留。',' updated. Chats and contacts are kept.')+(was.send?tr('傳送已關閉，請重新允許。',' Allow sending again to use it.'):''):
   name+tr(' 已加入。按「開啟」開始使用。',' added. Select Open to use it.')
 })
}
function askConfirm(title,detail,op,params,action){
 confirm.value={title,detail,op,params,action}
}
function approve(){
 const box=confirm.value
 if(!box)return
 request(box.op,box.params,r=>{confirm.value=null;box.action?.(r)})
}
function manage(e,op){
 const args=bound(e),enabled=op==='grant'?!e.send:!e.enabled
 if(e.kind==='web'&&(op==='remove'||!enabled)){
  return askConfirm((op==='remove'?tr('移除 ','Remove '):tr('停用 ','Disable '))+e.name+'？',
   tr('頁面將關閉，未送出的內容可能消失。若要登出請先在網站內操作。','Closing the page can discard unsent edits. Sign out on the site first if needed.')+
   (op==='remove'?(e.id.startsWith('web.site-')?tr('重新加入會使用新的登入環境。',' Re-adding uses a fresh profile.'):tr('移除會清除匯入紀錄和連結，網站登入仍保留。',' Removal clears imports and links but keeps the website login.')):''),
   op,{...args,enabled:false,confirmed:true})
 }
 if(op==='grant'&&enabled)return askConfirm(e.capabilities.includes('sendFiles')?tr('允許傳送文字、圖片、檔案與引用？','Allow text, photos, documents and quotes?'):e.capabilities.includes('sendRich')?tr('允許傳送文字、圖片與引用？','Allow text, photos and quotes?'):tr('允許傳送文字？','Allow text sending?'),
  e.name+tr(' 將能處理你逐次確認的傳送要求。',' can process sends that you confirm individually.'),op,{...args,enabled})
 if(op==='resolve')return askConfirm(tr('已在原平台核對了嗎？','Have you checked the original chat?'),
  tr('這只解除暫停，不會重送。請先確認對方是否已收到訊息。','This only clears the hold. Check for prior delivery before composing again.'),op,
  {...args,checked:true,request:e.pending.request})
 if(op==='remove'||op==='enable'&&!enabled){
  const affected=[...props.drafts.keys()].filter(key=>key===e.instance||key.startsWith('["'+e.instance+'",'))
  if(op==='remove'||affected.length)return askConfirm((op==='remove'?tr('移除 ','Remove '):tr('停用 ','Disable '))+e.name+'？',
   (op==='remove'?tr('刪除這個擴充在 Hub 的歷史及連結，保留原始資料夾。','Remove this extension’s Hub history and links. The original folder stays.'):'')+
    (affected.length?tr(' 將捨棄其未送出的草稿。',' Its unsent drafts will be discarded.'):''),
   op,{...args,enabled:false,confirmed:true},()=>affected.forEach(key=>props.drafts.delete(key)))
 }
 request(op,{...args,enabled})
}
function compose(){
 const e=current.value,key=draftKey.value,body=draft.value.trim()
 if((!body&&!(rich.value&&(extras.value.image||extras.value.file)))||!key||!e||busy.value||pendingSend.value)return
 if(agent.value)return request('ask',{...bound(e),text:body},()=>{props.drafts.delete(key);nextTick(()=>editor.value?.focus())})
 if(channel.value&&e.send&&!e.pending&&(!extras.value.file||canFile.value)){
   repeat.value=false
   request('prepare',{...linkRequest(channel.value),text:body,...(rich.value?extras.value:{})},r=>{pendingSend.value={...r,key,entry:bound(e)}})
 }
}
function commit(){
 const p=pendingSend.value
 if(!p||draftKey.value!==p.key||draft.value.trim()!==p.review.text||p.review.duplicate&&!repeat.value||
    extras.value.replyTo!==p.review.replyTo||extras.value.image!==p.review.image||
    extras.value.file?.name!==p.review.file?.name||extras.value.file?.data!==p.review.file?.data)return
 request('send',{...p.entry,ticket:p.ticket,confirmed:true,repeat:repeat.value},()=>{
   props.drafts.delete(p.key);props.drafts.delete(p.key+'#rich');pendingSend.value=null;repeat.value=false
   info.value=current.value?.sample?tr('已在本機模擬傳送，沒有對外發訊。','Simulated locally. No external delivery.'):
    tr('擴充已接受，尚未確認送達。','Accepted by the extension. Delivery is unconfirmed.')
 })
}
function propose(m){
 reset();recipient.value='';proposal.value={text:m.text,author:current.value.name}
}
function place(){
 const c=connected.value.find(x=>x.id===recipient.value)
 if(!proposal.value||!c||occupied(c))return
 const body=proposal.value.text
 go(c);draft.value=body
 info.value=tr('只放入草稿。請先檢查內容，沒有傳送。','Draft only. Review it before sending.')
}
function beginLink(create){
 reset();picker.value=true;name.value='';query.value=''
 if(create)personKey.value=''
}
function link(){
 const c=picked.value
 if(!c)return
 const live=options.value.find(x=>x.id===c.id)
 if(!live||live.title!==c.title||JSON.stringify(linkRequest(live))!==JSON.stringify(linkRequest(c))){
  picked.value=null;error.value=tr('對話已變動，請重新選擇。','Conversation changed. Choose again.');return
 }
 request('link',{...linkRequest(c),confirmed:true,person:person.value?.id,name:name.value.trim()},r=>{
   picker.value=false;picked.value=null
   if(!personKey.value)personKey.value=r.people.at(-1)?.id
 })
}
function unlink(link){
 const p=person.value
 askConfirm(link?tr('解除這段對話的連結？','Unlink this chat?'):tr('刪除這張聯絡人卡？','Delete this contact card?'),
   tr('保留原平台和 Hub 裡的對話。最後一個連結解除後，聯絡人卡也會移除。','Original chats stay intact. A card with no links is removed.'),
   link?'unlink':'deletePerson',{person:p.id,link:link?.id,confirmed:true},()=>{if(!person.value)personKey.value=people.value[0]?.id||''})
}
watch([draftKey,personKey,()=>feed.value.length,()=>localComposer.value?.item?.replySlot,()=>!!extras.value.file,()=>!!extras.value.image,()=>!!extras.value.replyTo],(values,prior)=>{
 const el=scroll.value
 if(el&&values[1]===prior[1]&&el.scrollHeight-el.scrollTop-el.clientHeight>60&&mode.value)return
 nextTick(()=>{if(scroll.value&&!located.value)scroll.value.scrollTop=scroll.value.scrollHeight})
})
function escape(e){if(e.key==='Escape'&&!e.defaultPrevented&&!document.querySelector('dialog:modal')){e.preventDefault();leave()}}
onBeforeUnmount(()=>document.removeEventListener('keydown',escape))
onMounted(()=>{
 if(page){root.value.show();document.addEventListener('keydown',escape)}
 else root.value.showModal()
 request('list',{},r=>{
 if(props.peopleStart){
  showInitial('people')
  if(props.peopleStart.person&&people.value.some(p=>p.id===props.peopleStart.person))personKey.value=props.peopleStart.person
  const route=props.local.find(c=>c.id===props.peopleStart.id)
  if(props.peopleStart.id&&!route)error.value=tr('尚未核對此私人對話。','This chat is not verified.')
  if(route){
    const prior=people.value.find(p=>p.links.some(l=>resolveLink(l,props.local,connected.value)?.id===route.id))
    if(prior)personKey.value=prior.id
    else {beginLink(true);picked.value=route;name.value=route.title}
  }
 }
 else if(props.marketStart){
  showInitial('manage')
  const start=props.marketStart
  if(start!=='manage')nextTick(()=>typeof start==='string'?inspect(start):inspect(null,start))
 }
 else if(r.extensions?.some(e=>e.enabled&&e.kind==='messaging'))showInitial('messaging')
 else if(r.webSites?.length&&props.webEnabled)showInitial('messaging')
 else if(r.extensions?.some(e=>e.enabled&&e.kind==='agent'))showInitial('agent')
})})
function showInitial(key){tab.value=key;selected.value=active.value[0]?.instance||'';thread.value=chats.value[0]?.id||'';personKey.value=people.value[0]?.id||''}
</script>

<template>
 <dialog class="ext" :class="{page}" ref="root" @cancel.prevent="leave" :aria-label="mode?tr('聯絡人','People'):tr('擴充中心','Extensions')">
  <header :inert="!!zoom">
   <h2><Users v-if="mode"/><Puzzle v-else/>{{mode?tr('聯絡人','People'):tr('擴充中心','Extensions')}}</h2>
   <small v-if="!page" class="version">NovaHub</small>
   <button class="close-ext" :disabled="busy" :aria-label="tr('關閉','Close')" @click="leave"><X/></button>
  </header>
  <nav v-if="!page||!mode" :inert="!!zoom">
   <button v-for="[key,icon,label] in tabs" :key="key" :data-tab="key" :aria-pressed="tab===key" :disabled="busy||!!pendingSend||!!review||!!confirm||!!proposal" @click="show(key)"><component :is="icon"/>{{label}}</button>
  </nav>
  <p v-if="error" role="alert" class="problem">{{error}}</p>
  <p v-else-if="busy" role="status" class="notice">{{tr('正在處理，請稍候…','Working…')}}</p>
  <p v-else-if="info" role="status" class="notice">{{info}}</p>
  <section v-if="zoom" class="photo-preview" @click.self="zoom=''">
   <button class="close-photo" autofocus @click="zoom=''"><X/>{{tr('關閉圖片','Close photo')}}</button>
   <img :src="zoom" :alt="tr('放大的訊息圖片','Photo preview')">
  </section>
  <section class="stage" :inert="busy||!!zoom">
   <form v-if="addingSite" class="review-card site-form" @submit.prevent="addSite">
    <h3>{{tr('加入自訂網站','Add a website')}}</h3>
    <label>{{tr('網站名稱','Name')}}<input required maxlength="30" v-model="newName" placeholder="Workspace"></label>
    <label>{{tr('HTTPS 網址','HTTPS URL')}}<input required type="url" v-model="newUrl" maxlength="300" autocomplete="off" placeholder="https://chat.example.com/"></label>
    <label>{{tr('圖示文字或 Emoji','Initials or emoji')}}<input maxlength="6" v-model="newIcon" placeholder="💬"></label>
    <div class="row site-preview"><span class="custom-badge">{{newIcon||newName.slice(0,1)||'+'}}</span><div>{{newName}}<small>{{siteHost}}</small></div></div>
    <p>{{tr('只允許同一 HTTPS 主機。使用獨立登入環境，請使用公開網域，不能附加登入參數或自訂程式。需要跨站登入、通話或下載時請使用瀏覽器。','One HTTPS host per isolated profile. Use the browser for cross-site sign-in, calls or downloads.')}}</p>
    <label class="trust"><input type="checkbox" v-model="consent">{{tr('已核對網域，信任這個網站','I checked and trust this domain')}}</label>
    <footer><button type="button" @click="addingSite=false">{{tr('取消','Cancel')}}</button><button class="primary add-confirm" :disabled="!consent||!siteHost||!newName.trim()">{{tr('加入側欄','Add to sidebar')}}</button></footer>
   </form>
   <section v-else-if="confirm" class="review-card">
    <h3>{{confirm.title}}</h3><p>{{confirm.detail}}</p>
    <footer><button @click="confirm=null">{{tr('取消','Cancel')}}</button><button class="primary" @click="approve">{{tr('確認','Confirm')}}</button></footer>
   </section>
   <section v-else-if="proposal" class="review-card proposal">
     <h3>{{tr('轉為通訊草稿','Use as a message draft')}}</h3>
     <p>{{proposal.author}} · {{tr('由你選擇收件人，Agent 不會收到聯絡人資料。','You choose the recipient. No contact details are passed to the agent.')}}</p>
     <pre>{{proposal.text}}</pre>
     <select v-model="recipient" :aria-label="tr('選擇對話','Choose a chat')">
      <option value="">{{tr('選擇平台與對象','Choose a destination')}}</option>
      <option v-for="c in connected.filter(c=>c.entry.send&&!c.entry.pending)" :key="c.id" :value="c.id" :disabled="occupied(c)">{{c.platform}} · {{c.entry.account.name}} → {{c.title}}{{occupied(c)?tr('（已有草稿）',' (has a draft)'):''}}</option>
     </select>
     <p>{{tr('只列出已開啟傳送的通訊擴充。既有草稿不會被覆寫。','Only send-enabled connectors are listed. Existing drafts are protected.')}}</p>
     <footer><button @click="proposal=null">{{tr('取消','Cancel')}}</button><button class="primary place" :disabled="!recipient" @click="place">{{tr('放入草稿','Use draft')}}</button></footer>
   </section>
   <section v-else-if="pendingSend" class="review-card">
    <h3>{{tr('核對傳送對象','Review recipient')}}</h3>
    <p>{{pendingSend.review.name}} · {{pendingSend.review.account.name}}</p>
    <strong>{{pendingSend.review.title}}</strong>
    <blockquote v-if="pendingSend.review.quote">{{pendingSend.review.quote.text||pendingSend.review.quote.file?.name||tr('圖片','Image')}}</blockquote>
    <p class="file-card" v-if="pendingSend.review.file"><FileText/>{{attachmentName(pendingSend.review.file)}}</p>
    <img class="shared-image" v-if="pendingSend.review.image" :src="pendingSend.review.image" :alt="tr('將傳送的圖片','Photo to send')">
    <pre v-if="pendingSend.review.text">{{pendingSend.review.text}}</pre>
    <p>{{current?.sample?tr('範例只在本機模擬。','Local simulation only.'):tr('這則內容將交給此擴充傳送，無法保證撤回。','This extension will send this text. You may not be able to recall it.')}}</p>
    <label v-if="pendingSend.review.duplicate" class="trust caution"><input v-model="repeat" type="checkbox">{{tr('五分鐘內已傳送相同內容，確定要再傳一次','Same message accepted within five minutes. Send again.')}}</label>
    <footer><button @click="leave">{{tr('返回編輯','Edit')}}</button><button class="primary commit" :disabled="pendingSend.review.duplicate&&!repeat" @click="commit">{{tr('確認傳送','Confirm send')}}</button></footer>
   </section>
   <section v-else-if="review?.review.kind==='web'" class="review-card inspect web-review">
    <PersonalMark :site="review.review.id.slice(4)"/>
    <h3>{{review.review.name}} · {{tr('個人帳號','Personal account')}}</h3>
    <span class="web-host"><ShieldCheck/>{{review.review.home}}</span>
    <p>{{tr('點開側欄圖示後才會連線。請直接在官方頁面登入、收訊與回覆。網站可能在開啟對話時標示已讀。','Only connects when opened. Sign in, read and reply on the official site. Opening a conversation may mark it read.')}}</p>
    <p>{{tr('每個服務使用獨立登入環境。Hub 不會自動擷取私訊或代發。匯入與交給 AI 需由你分別確認。停用或移除會保留登入，請在網站內登出。','Each site has a separate profile. Hub never scrapes or sends messages. Imports and AI sharing require separate confirmation. Sign out on the site before removing it if needed.')}}</p>
    <footer><button @click="review=null">{{tr('取消','Cancel')}}</button><button class="primary install" @click="install">{{tr('加入側欄','Add to sidebar')}}</button></footer>
   </section>
   <section v-else-if="review" class="review-card inspect">
    <h3>{{updating?tr('更新前檢查','Review before updating'):tr('安裝前檢查','Review before installing')}}</h3>
    <h4>{{review.review.name}} · {{updating&&updating.version!==review.review.version?updating.version+' → ':''}}{{review.review.version}}</h4>
    <p v-if="updating">{{tr('程式內容和已安裝的不同。更新後保留對話、帳號和聯絡人連結，傳送要重新允許。','The files differ from the installed ones. Chats, account and contact links stay. Allow sending again afterwards.')}}</p>
    <p>{{review.review.description}}</p>
    <dl>
      <dt>{{tr('來源','Source')}}</dt><dd>{{review.review.sample?tr('內建離線範例','Bundled offline sample'):review.review.location}}</dd>
      <dt>{{tr('執行環境','Runtime')}}</dt><dd>{{review.review.runtime==='node'?'Node.js · main.mjs':'Python · main.py'}}</dd>
      <dt>{{tr('要求能力','Capabilities')}}</dt><dd>{{review.review.capabilities.join(' · ')}}</dd>
      <dt>SHA-256</dt><dd class="hash">{{review.review.digest}}</dd>
    </dl>
    <p v-if="review.review.kind==='messaging'">{{tr('通訊擴充預設只同步，傳送需另外開啟及逐次確認。圖片可能含個資和拍攝位置。','Grant sending separately and confirm each message. Photos may contain personal or location metadata.')}}</p>
    <p v-else>{{tr('只會交給此 Agent 你在它的對話中送出的內容與最近 12 筆紀錄。','Hub passes only this agent’s prompt and its last 12 chat entries.')}}</p>
    <div class="caution"><TriangleAlert/>{{tr('只安裝信任的程式。它以你的 Windows 帳號執行，能讀寫檔案和連網。Hub 的權限設定只限制 Hub 呼叫它的方式，不提供系統沙箱。','Trust the author first. Code runs as your Windows user with file and network access. Hub controls its own calls and does not provide an OS sandbox.')}}</div>
    <label class="trust"><input type="checkbox" v-model="trusted">{{tr('我信任這份程式，了解它的存取範圍','I trust this code and understand its access')}}</label>
    <footer><button @click="review=null">{{tr('取消','Cancel')}}</button><button class="primary install" :disabled="!trusted" @click="install">{{updating?tr('更新擴充','Update'):tr('加入擴充','Install')}}</button></footer>
   </section>
   <section v-else-if="tab==='manage'" class="manage">
     <div class="section-title web-heading"><h3>{{tr('個人通訊','Personal messaging')}}</h3><small>{{tr('官方網頁','Official sites')}} · {{entries.length}} / 24</small></div>
     <p>{{webEnabled?tr('從側欄開啟官方頁面，直接登入個人帳號。兩個服務各自保留登入。','Open from the sidebar and sign in on the official site. Each service has a separate profile.'):tr('請在 Windows 桌面版使用個人通訊。','Personal messaging is available in the Windows desktop app.')}}</p>
     <button class="accent new-site" :disabled="!webEnabled" @click="addingSite=true;consent=false;error=''"><Plus/>{{tr('加入自訂網站','Add a website')}}</button>
     <div class="web-cards">
      <section v-for="s in personal" :key="s.site" class="web-card" :data-site="s.site">
       <div class="row"><span class="custom-badge" v-if="s.entry?.icon">{{s.entry.icon}}</span><PersonalMark v-else :site="s.site"/><div class="grow"><h4>{{s.name}}</h4><small>{{s.host}}</small></div>
        <small v-if="s.entry" class="state" :class="{available:s.available}">{{s.available?(s.open?tr('已開啟','Open'):tr('已加入','Added')):s.entry.enabled?tr('請重新加入','Reinstall'):tr('已停用','Disabled')}}</small>
       </div>
       <div class="web-actions">
        <button v-if="!s.entry" class="accent add-web" :disabled="!webEnabled" @click="inspect('web:'+s.site)"><Plus/>{{tr('加入側欄','Add to sidebar')}}</button>
        <template v-else>
         <button v-if="s.entry.enabled&&!s.available&&!s.entry.icon" class="accent readd-web" :disabled="!webEnabled" @click="inspect('web:'+s.site)"><RefreshCw/>{{tr('重新加入','Add again')}}</button>
         <button v-if="s.available" class="accent open-web" :disabled="!webEnabled" @click="launch(s.site)">{{s.open?tr('繼續使用','Resume'):tr('開啟','Open')}}<ChevronRight/></button>
         <button v-if="s.available&&!s.entry.icon" class="import-web" @click="archive(s.site)">{{tr('匯入','Import')}}</button>
         <button class="toggle-web" @click="manage(s.entry,'enable')">{{s.entry.enabled?tr('停用','Disable'):tr('啟用','Enable')}}</button>
         <button class="remove-web" :aria-label="tr('移除 ','Remove ')+s.name" @click="manage(s.entry,'remove')"><Trash2/></button>
        </template>
       </div>
      </section>
     </div>
     <div v-if="executables.length" class="section-title"><div><h3>{{tr('我的擴充','My extensions')}}</h3><p>{{tr('只在這台電腦使用。安裝後由你選擇何時同步或發問。','On this PC only. You choose when to sync or ask.')}}</p></div><small>{{entries.length}} / 24</small></div>
     <div v-for="e in executables" :key="e.instance" class="entry" :data-plugin="e.id">
       <div class="row"><span class="glyph" :class="e.kind"><Bot v-if="e.kind==='agent'"/><MessageCircle v-else/></span>
         <div class="grow"><h4>{{e.name}} <small>{{e.version}}</small></h4>
           <small>{{kindLabel(e)}} · {{e.enabled?tr('啟用中','Enabled'):tr('已停用','Disabled')}}{{e.sample?tr(' · 離線範例',' · Offline sample'):''}}</small></div>
          <button v-if="e.enabled" class="accent open-entry" @click="show(e.kind,e)">{{tr('開啟','Open')}}<ChevronRight/></button>
       </div>
       <div class="actions">
         <button v-if="e.enabled&&e.capabilities.includes('sendText')" :aria-pressed="e.send" class="grant" @click="manage(e,'grant')">{{e.send?tr('撤銷傳送','Revoke sending'):tr('允許傳送','Allow sending')}}</button>
         <button v-if="!e.pending" class="recheck" @click="inspect(null,e)">{{tr('檢查更新','Check for changes')}}</button>
         <button class="toggle" @click="manage(e,'enable')">{{e.enabled?tr('停用','Disable'):tr('啟用','Enable')}}</button>
         <button v-if="e.pending" class="danger" @click="manage(e,'resolve')">{{tr('核對未確認傳送','Check pending send')}}</button>
         <button v-else class="danger remove" @click="manage(e,'remove')"><Trash2/>{{tr('移除','Remove')}}</button>
       </div>
     </div>
     <form class="folder" @submit.prevent="inspect(path.trim())">
       <label for="ext-folder">{{tr('從本機資料夾加入','Add a local extension')}}</label>
       <div class="row"><input id="ext-folder" v-model="path" type="text" placeholder="D:\Projects\my-connector" maxlength="1024" autocomplete="off">
       <button class="accent" :disabled="!path.trim()"><FolderOpen/>{{tr('檢查','Inspect')}}</button></div>
       <small>{{tr('需要 manifest.json 和 main.py 或 main.mjs。檢查不會啟動程式。','Include manifest.json and main.py or main.mjs. Inspection does not run code.')}}</small>
     </form>
     <h3>{{tr('先試用離線範例','Try a local example')}}</h3>
     <p>{{tr('加入兩個通訊範例，再把兩邊的 Sam 連到同一張聯絡人卡。範例不會對外傳訊。','Install both inboxes and link the two fictional Sams under People. No external messages.')}}</p>
     <div class="samples">
       <button v-for="[id,title,icon,detail] in samples" :key="id" :data-sample="id" :disabled="entries.some(e=>e.id==='sample.'+id)" @click="inspect('sample:'+id)">
         <component :is="icon"/><span class="grow">{{title}}<small>{{detail}}</small></span><Check v-if="entries.some(e=>e.id==='sample.'+id)"/><Plus v-else/>
       </button>
     </div>
   </section>
   <section v-else-if="picker" class="review-card picker">
     <h3>{{person?tr('為 '+person.name+' 加入對話','Link a chat to '+person.name):tr('建立聯絡人卡','Create a contact')}}</h3>
     <label v-if="peopleStart?.id&&people.length">{{tr('連結對象','Contact')}}<select v-model="personKey"><option value="">{{tr('建立新聯絡人','New contact')}}</option><option v-for="p in people" :key="p.id" :value="p.id">{{p.name}} · {{p.links.length}}</option></select></label>
     <label v-if="!person">{{tr('顯示名稱','Display name')}}<input v-model="name" maxlength="48" type="text" :placeholder="tr('你怎麼稱呼這位朋友？','Name this contact')"></label>
     <p>{{tr('請自行核對同名對象。只在本機連結，不會分享給外掛或 Agent。','Verify people with matching names. Links stay local and are never passed to extensions or agents.')}}</p>
     <div class="row"><Search/><input type="text" v-model="query" @input="picked=null" :placeholder="tr('搜尋聯絡人或平台','Search names and apps')"></div>
     <div class="choices">
      <button v-for="c in options" :key="c.id" :aria-pressed="picked?.id===c.id" @click="picked=c">
       <span class="badge">{{c.platform}}</span><span class="grow">{{c.title}}<small>{{c.source?tr('本機預覽','Local preview'):c.entry.account.name}} · {{c.messages.length}}</small></span><Check v-if="picked?.id===c.id"/>
      </button>
      <p v-if="!options.length">{{tr('沒有可連結的私人對話。請先同步擴充，或檢查社群來源。','No eligible direct chats. Sync an extension or check your social sources.')}}</p>
     </div>
     <div v-if="picked" class="hint">{{picked.platform}} · {{picked.title}}<p>{{picked.messages.at(picked.source?0:-1)?.text?.slice(0,128)}}</p>
      <small v-if="picked.archive">{{tr('此連結包含這段對話日後匯入的新紀錄。','Future imports into this chat will appear here.')}}</small><small v-else-if="picked.source">{{picked.verified?tr('帳號和對話已核對，符合條件時可顯示新來訊。','Identity checked. New verified messages may appear.'):tr('只連結目前選定的本機紀錄。再次選擇同一對話可更新，不會依姓名合併。','Only currently selected receipts are linked. Select this chat again to refresh. No name matching.')}}</small></div>
     <footer><button @click="picker=false">{{tr('取消','Cancel')}}</button><button class="primary link-chat" :disabled="!picked||!person&&!name.trim()" @click="link">{{tr('確認連結','Link chat')}}</button></footer>
   </section>

   <div v-else class="workspace-ext">
    <aside>
     <template v-if="mode">
      <button class="accent new-person" @click="beginLink(true)"><Plus/>{{tr('新增聯絡人','New contact')}}</button>
      <input class="people-search" v-model="personSearch" type="search" :placeholder="tr('搜尋聯絡人','Search people')" :aria-label="tr('搜尋聯絡人','Search people')">
      <button v-for="p in filteredPeople" class="person-item" :key="p.id" :aria-pressed="p.id===personKey" @click="selectPerson(p)"><span class="monogram"><img v-if="faces.get(p.id)" :src="faces.get(p.id)" alt=""><template v-else>{{socialInitial(p.name)}}</template></span><span class="grow crop">{{p.name}}</span><small>{{p.links.length}}</small></button>
     </template>
     <template v-else>
      <template v-if="!agent&&webEnabled">
       <button v-for="s in shortcuts" class="open-site" :key="s.site" @click="launch(s.site)"><span class="custom-badge" v-if="s.entry?.icon">{{s.entry.icon}}</span><PersonalMark v-else :site="s.site"/>{{s.name}}<ArrowUpRight/></button>
      </template>
      <button v-for="e in active" :key="e.instance" :aria-pressed="selected===e.instance" @click="show(tab,e)">
        <Bot v-if="agent"/><MessageCircle v-else/><span class="grow">{{e.name}}</span>
      </button>
      <button class="add-connector" @click="show('manage')"><Plus/>{{tr('管理擴充','Manage')}}</button>
      <template v-if="current&&!agent">
       <h4>{{tr('私人對話','Direct chats')}}</h4>
       <button v-for="c in chats" :key="c.id" :aria-pressed="thread===c.id" class="direct-chat" @click="chooseThread(c)">{{c.title}}<small v-if="occupied(c)">{{tr('草稿','Draft')}}</small></button>
      </template>
     </template>
    </aside>
    <div class="conversation" v-if="mode?person:current">
     <div class="top row">
       <span v-if="mode" class="monogram main-face"><img v-if="faces.get(person.id)" :src="faces.get(person.id)" alt=""><template v-else>{{socialInitial(person.name)}}</template></span>
       <div class="grow"><h3>{{mode?person.name:agent?current.name:channel?.title||current.name}}</h3>
        <small v-if="mode">{{tr('合併檢視 · 各平台獨立回覆','Shared view · Reply within a source')}}</small>
        <small v-else-if="current.sample">{{current.name}} · {{tr('離線範例','Offline example')}}</small>
        <small v-else>{{agent?tr('獨立的 Agent 對話','Private agent session'):current.name+' · '+(current.account?.name||tr('尚未同步','Not synced'))}}</small></div>
       <template v-if="mode">
        <button class="rename-contact" @click="changeName=!changeName;alias=person.name">{{tr('改名','Rename')}}</button>
        <button class="accent more-links" @click="beginLink(false)"><Link2/>{{tr('加入對話','Link')}}</button>
        <button :aria-label="tr('刪除聯絡人卡','Delete contact')" @click="unlink(null)"><Trash2/></button>
       </template>
       <button v-else-if="!agent" class="accent sync" @click="sync(current)"><RefreshCw/>{{tr('同步','Sync')}}</button>
     </div>
     <form v-if="mode&&changeName" class="rename" @submit.prevent="rename">
       <input v-model="alias" maxlength="48" type="text" :aria-label="tr('顯示名稱','Name')"><button class="accent" :disabled="!alias.trim()">{{tr('儲存','Save')}}</button>
     </form>
     <div v-if="mode" class="links">
      <div class="link-row" v-for="{link,route} in routes" :key="link.id">
       <button v-if="route" @click="go(route)" :title="route.source?tr('在 Hub 收件匣查看','View in Hub'):tr('前往獨立對話','Open chat')">
         <span>{{route.platform}} · {{route.title}}</span><small v-if="route.source">{{route.follow?tr('已核對','Verified'):route.waiting?tr('連線中','Connecting'):tr('已選紀錄','Selected')}}</small><ChevronRight/>
       </button>
       <small v-else>{{brands[link.source]||tr('來源','Source')}} · {{tr('目前無法核對','Unavailable')}}</small>
       <button class="unlink" :aria-label="tr('解除連結','Unlink')" @click="unlink(link)"><Unlink/></button>
      </div>
     </div>
     <div class="history" ref="scroll">
      <article v-for="m in feed" :key="messageKey(m)" tabindex="-1" :data-line="messageKey(m)" :class="{me:m.mine,located:located===messageKey(m)}">
        <small v-if="mode" class="origin"><i></i>{{m.platform}}</small>
        <div><blockquote v-if="m.quote||m.replyTo"><button v-if="m.replyTo" class="jump-original" @click="reveal(linkedOriginal(m,feed))"><CornerUpLeft/>{{quoteText(m)}}</button><template v-else>{{m.quote}}</template></blockquote>
         <button v-if="m.image" class="show-image" @click="zoom=m.image"><img :src="m.image" class="shared-image" :alt="tr('訊息圖片','Photo')"></button>
         <button v-if="m.file" class="file-card" :title="tr('另存附件','Save attachment')" @click="download(m.file)"><FileText/>{{attachmentName(m.file)}}<Download/></button>{{m.text}}</div>
        <section class="meta-line"><small>{{stamp(m)}} <template v-if="m.delivery||m.accepted">{{m.sample||(!mode && current?.sample)?tr('本機模擬 · ','Simulated · '):''}}{{deliveryLabel(m.delivery||'accepted',english)}}</template></small>
        <div class="line-tools" v-if="!agent">
         <button v-if="mode" class="goto-line" @click="original(m)"><ArrowUpRight/>{{tr('原文','Original')}}</button>
         <button v-if="sourceOf(m)?.entry?.send&&sourceOf(m).entry.capabilities.includes('sendRich')" class="quote-line" @click="replyHere(m,true)"><CornerUpLeft/>{{tr('引用','Quote')}}</button>
         <button v-else-if="mode&&sourceOf(m)?.archive" class="reply-here" @click="useExcerpt(m)">Agent</button>
         <button v-else-if="mode" class="reply-here" @click="replyHere(m)"><CornerUpLeft/>{{tr('在這裡回覆','Reply here')}}</button>
        </div>
        </section>
        <button v-if="agent&&!m.mine&&connected.some(c=>c.entry.send)" class="propose" @click="propose(m)">{{tr('轉為草稿','Use as draft')}}<ChevronRight/></button>
      </article>
      <div v-if="!feed.length" class="empty">
       <component :is="mode?Users:agent?Bot:MessageCircle"/>
       <h4>{{mode?tr('暫無可顯示的來訊','No verified messages'):agent?tr('開始私人對話','Start a private chat'):tr('尚無來訊','No messages yet')}}</h4>
       <p v-if="agent">{{current.description}}</p>
       <p v-else-if="!mode">{{tr('按「同步」讓這個擴充取得對話。','Select Sync to ask this connector for chats.')}}</p>
      </div>
     </div>
     <div v-if="mode" class="route-choice">
       <span v-if="only" class="via-only">{{chosenRoute?tr('回覆到 ','Replies go to ')+chosenRoute.platform+' · '+chosenRoute.title:tr('這段對話目前無法核對','This chat cannot be verified now')}}</span>
       <select v-else v-model="preferred" :aria-label="tr('回覆管道','Reply via')">
        <option value="">{{person.preferred&&chosenRoute&&!preferred?tr('常用 · ','Preferred · ')+chosenRoute.platform+' · '+chosenRoute.title:tr('選擇回覆管道','Choose where to reply')}}</option>
        <option v-for="{link,route} in routes" :key="link.id" :value="link.id" :disabled="!route">{{route?route.platform+' · '+route.title:tr('無法核對','Unavailable')}}</option>
       </select>
       <button v-if="!only&&preferred&&preferred!==person.preferred" class="accent prefer" :disabled="!chosenRoute" @click="saveRoute">{{tr('設為常用','Set default')}}</button>
       <button class="primary via" :disabled="!chosenRoute" @click="go(chosenRoute)">{{chosenRoute?.archive?tr('查看匯入紀錄','View import'):tr('開啟原對話','Open chat')}}<ChevronRight/></button>
     </div>
     <ReplyComposer v-if="localComposer" :key="localComposer.item.replySlot" ref="localEditor" v-bind="localComposer" contact :excerpt="quotation?.text" @clear-excerpt="excerpt=null" @locate="reveal(quotation)" @held="focusHold"/>
     <div v-else-if="mode&&chosenRoute?.archive" class="row archive-reply"><small class="grow">{{tr('匯入紀錄 · 請在平台內核對對象後回覆','Imported · Verify the recipient on the site')}}</small><button class="accent" @click="launch(chosenRoute.source)">{{chosenRoute.platform}}<ArrowUpRight/></button></div>
     <div v-else-if="mode&&chosenRoute?.source" class="hint">{{tr('原始紀錄暫時無法核對，請重新選取對話。','Choose the chat again to verify the original.')}}</div>
     <div v-if="current?.pending" class="caution"><TriangleAlert/><span>{{tr('傳送結果待確認，已暫停再次傳送。','Delivery unknown. Sending paused.')}} {{current.pending.title}}</span><button @click="manage(current,'resolve')">{{tr('核對','Review')}}</button></div>
     <div v-else-if="agent||channel" class="compose">
      <div class="row" v-if="!agent&&!current.send"><LockKeyhole/><small>{{tr('目前只允許讀取','Read only')}}</small>
        <button v-if="current.capabilities.includes('sendText')" class="accent grant" @click="manage(current,'grant')">{{tr('允許傳送','Allow sending')}}</button></div>
      <template v-else>
       <div v-if="rich&&extras.replyTo" class="row"><blockquote class="grow">{{quoteOf(extras.replyTo)?.text||quoteOf(extras.replyTo)?.file?.name||tr('圖片','Photo')}}</blockquote><button @click="setExtra('replyTo',null)"><X/></button></div>
       <div v-if="rich&&extras.image" class="row"><img class="shared-image" :src="extras.image" alt=""><button @click="setExtra('image',null)"><X/></button></div>
       <div v-if="extras.file" class="row"><div class="file-card grow"><FileText/>{{attachmentName(extras.file)}}</div><button @click="setExtra('file',null)" :aria-label="tr('移除附件','Remove attachment')"><X/></button></div>
       <div class="row"><label v-if="rich" class="attach" :title="canFile?'PNG, JPEG, PDF, TXT, MD · 256 KiB':'PNG, JPEG · 256 KiB'"><Paperclip/>{{canFile?tr('附件','File'):tr('圖片','Photo')}}<input type="file" :accept="canFile?'image/png,image/jpeg,.pdf,.md,.txt':'image/png,image/jpeg'" @change="attach"></label><textarea ref="editor" v-model="draft" maxlength="4000" rows="2"
         :placeholder="agent?tr('只傳給這個 Agent','Ask this agent'):tr('撰寫回覆，送出前會核對對象','Write a reply. Review before sending')" @keydown.ctrl.enter.prevent="!$event.isComposing&&compose()"></textarea>
        <button class="primary send-ext" :disabled="!draft.trim()&&!(rich&&(extras.image||extras.file))" @click="compose">{{agent?tr('送出','Ask'):tr('核對','Review')}}<ArrowUp/></button>
       </div>
       <small>{{agent?tr('只包含這個 Agent 的最近 12 筆對話。','Only this agent’s last 12 entries are included.'):current.name+' · '+current.account.name+' → '+channel.title}}</small>
      </template>
     </div>
    </div>
    <div v-else-if="!mode&&!agent&&webEnabled&&shortcuts.length" class="empty web-launch">
     <h3>{{tr('開啟個人通訊','Open a personal account')}}</h3>
     <p>{{tr('直接在官方頁面收發訊息。切換或收合時，頁面會留在 NovaHub。','Read and reply on the official site. Switch or fold the panel without closing the page.')}}</p>
     <div class="web-launchers">
      <button v-for="s in shortcuts" :key="s.site" @click="launch(s.site)" :data-launch="s.site">
       <span class="custom-badge" v-if="s.entry?.icon">{{s.entry.icon}}</span><PersonalMark v-else :site="s.site"/><strong>{{s.name}}</strong><small>{{s.open?tr('繼續使用','Resume'):s.host}}</small>
      </button>
     </div>
     <small>{{tr('請在網站內登出。收合仍會保持連線，關閉所有頁面後可自動更新。','Sign out on the site. Folded pages stay open. Close all pages to allow automatic updates.')}}</small>
    </div>
    <div v-else class="empty">
     <component :is="mode?Users:agent?Bot:MessageCircle"/>
     <h3>{{mode?tr('把朋友的對話放在一起','Bring a friend’s chats together'):agent?tr('接上自己的 Agent','Connect your own agent'):tr('接上新的通訊平台','Connect an inbox')}}</h3>
     <p>{{mode?tr('手動選擇對話，原始紀錄和未讀狀態都保留。','Manually link chats. Originals and unread states stay intact.'):tr('在管理頁加入本機套件，或先用離線範例測試。','Add a local package or try an offline sample.')}}</p>
     <button class="primary" @click="mode?beginLink(true):show('manage')">{{mode?tr('新增聯絡人','New contact'):tr('探索擴充','Explore extensions')}}</button>
    </div>
   </div>
  </section>
 </dialog>
</template>

<style scoped>
.ext{position:fixed;inset:0;color:var(--ink);background:var(--paper);width:min(960px,96vw);height:min(790px,94dvh);max-width:none;max-height:none;overflow:hidden;box-shadow:0 20px 90px #0004;margin:auto;border:1px solid var(--line);border-radius:20px;padding:0;font:inherit;font-size:14px;line-height:1.5}
.ext[open]{display:flex;flex-direction:column}
.ext.page{position:relative;inset:auto;width:100%;height:100%;margin:0;border:0;border-radius:0;box-shadow:none}
.ext::backdrop{background:#080c1e73;backdrop-filter:blur(3px)}
header,nav,h2,.row,.actions,.ext button,.trust,.caution,.links,.link-row,footer,.section-title{display:flex;align-items:center;gap:10px}
header,nav,.top,.links,.notice,.problem,.compose,footer{flex:none}
header{padding:18px 25px 10px}h2,h3,h4,p,pre{margin:0}h2{font-size:19px;letter-spacing:.01em}h3{font-size:17px}h4{font-size:15px}
svg{height:17px;width:17px;flex:none}h2 svg,.glyph svg{height:21px;width:21px;color:var(--blue)}
.ext button{background:none;border-radius:9px;justify-content:center;color:var(--ink);padding:8px 11px;font:inherit;font-size:13px;text-align:left;line-height:1.45;gap:7px;overflow-wrap:anywhere}
.ext button:hover{background:var(--hover)}.ext button:disabled{opacity:.43;cursor:default}
.ext button:focus-visible,.ext input:focus-visible,.ext textarea:focus-visible{outline:2px solid var(--blue);outline-offset:2px}
.ext .close-ext,.section-title>small{margin-left:auto}.version{background:var(--input);padding:2px 8px;border-radius:6px}
nav{border-bottom:1px solid var(--line);padding:0 22px;gap:16px}
nav button{color:var(--muted);font-size:14px;padding:10px 5px 13px;border:0;border-radius:0;box-shadow:inset 0 -2px 0 transparent}
nav button[aria-pressed=true]{color:var(--blue);box-shadow:inset 0 -2px var(--blue);font-weight:650}
.stage,.workspace-ext,.conversation,.manage,.history,.grow{min-height:0;min-width:0}
.stage,.grow,.conversation,.history{flex:1}.stage,.conversation{display:flex;flex-direction:column}
.stage[inert]{opacity:.75}.manage,.review-card,.history,aside{overflow:auto;overscroll-behavior:contain;scrollbar-width:thin}
.manage,.review-card{margin:0 auto;width:100%;max-width:790px;padding:24px 32px 34px}
.review-card{max-width:640px}.review-card h3{margin:5px 0 17px}
.entry,.section-title{border-bottom:1px solid var(--line);padding-bottom:13px}.entry{padding-top:14px}
.actions{gap:3px;flex-wrap:wrap;padding-left:44px}.actions button,.ext .add-connector{color:var(--muted);padding:6px 9px}
.actions .danger{color:var(--alert,#c74757)}.actions .grant{color:var(--blue)}
.glyph{display:grid;width:40px;height:40px;place-content:center;flex:none;border-radius:13px;background:var(--light)}
.ext small,.ext p,.ext dt{color:var(--muted);font-size:12px;font-weight:400;line-height:1.65}
.ext p{margin:4px 0 10px;font-size:13px}.ext .notice,.ext .problem{padding:9px 24px;margin:0;color:var(--blue);background:var(--light)}
.ext .problem{color:var(--alert,#e66165)}.folder{margin:24px 0;display:grid;gap:7px}
.folder label{font-weight:600}.ext input[type=text],textarea{min-width:0;flex:1;border:1px solid var(--line);background:var(--input);font:inherit;font-size:14px;color:inherit;border-radius:10px;padding:10px 13px;outline:none}
.ext textarea{resize:vertical;min-height:62px;max-height:130px}
.ext .accent,.badge{color:var(--blue);background:var(--light)}.ext .primary{color:#fff;background:var(--action);font-weight:600}
.ext .primary:hover,.ext .accent:hover{filter:brightness(1.1)}
.samples{display:grid;grid-template-columns:1fr 1fr;gap:10px}
.samples button{border:1px solid var(--line);padding:14px 18px;font-size:14px}.samples button svg{color:var(--blue)}
.samples small,.choices small{display:block}
dl{display:grid;grid-template-columns:minmax(70px,auto) minmax(0,1fr);gap:12px;margin:20px 0}
dd{margin:0;overflow-wrap:anywhere;font-size:13px}.hash{font:12px/1.55 Consolas,monospace}
.caution,.hint,pre{padding:14px;line-height:1.65;background:var(--input);border-radius:12px;align-items:flex-start;margin:12px 0;overflow-wrap:anywhere}
.caution{color:var(--warning);font-size:13px}.trust{cursor:pointer;padding:7px 0}.trust input{height:18px;width:18px;accent-color:var(--blue)}
pre{white-space:pre-wrap;user-select:text;font:inherit;max-height:32vh;overflow:auto}
footer{justify-content:flex-end;position:sticky;bottom:0;background:var(--paper);padding:14px 0;margin-top:12px;border-top:1px solid var(--line)}
.workspace-ext{display:flex;height:100%}
aside{display:flex;position:static;flex-direction:column;min-width:0;width:24%;padding:15px 10px;border-right:1px solid var(--line)}
aside button{width:100%;justify-content:flex-start;margin-bottom:5px}
aside h4{color:var(--muted);font-size:12px;margin:20px 10px 8px}
aside button[aria-pressed=true],.choices button[aria-pressed=true]{background:var(--light);color:var(--blue);font-weight:600}
aside small{margin-left:auto}.choices{display:grid;gap:4px;max-height:28vh;overflow:auto;margin:10px 0}
.choices button{border:1px solid var(--line);padding:9px 12px}.badge{padding:4px 8px;border-radius:6px}
.picker label{display:grid;gap:6px;margin-bottom:10px}
.top,.links,.compose{padding:13px 18px;border-bottom:1px solid var(--line);overflow-wrap:anywhere}
.links{flex-wrap:wrap;max-height:130px;overflow:auto}
.link-row{border:1px solid var(--line);border-radius:9px;gap:0;padding:2px 5px}.link-row button{padding:5px}
.link-row svg{width:15px;height:15px;color:var(--muted)}
.history{background:color-mix(in srgb,var(--side) 68%,var(--paper));padding:20px;display:flex;flex-direction:column;gap:12px}
.history article{max-width:85%;align-self:flex-start;flex:none}
.history article.me{align-self:flex-end;text-align:right}
.history article>div:not(.line-tools){overflow-wrap:anywhere;background:var(--paper);border-radius:14px 14px 14px 4px;padding:10px 14px;white-space:pre-wrap;user-select:text;text-align:left}
.history article.me>div:not(.line-tools){background:var(--light);border-radius:14px 14px 4px 14px}
.history small{display:block;margin:3px}.history .origin{color:var(--blue);font-weight:600}
.compose{border-top:1px solid var(--line);border-bottom:0}.compose small{overflow-wrap:anywhere}.compose .accent{margin-left:auto}
.empty{display:flex;flex-direction:column;align-items:center;justify-content:center;gap:8px;text-align:center;padding:20px;max-width:410px;margin:auto}
.empty>svg{width:36px;height:36px;color:var(--blue)}.empty>h3{font-size:18px}
.ext .propose{font-size:12px;color:var(--blue);padding:4px 3px}
.proposal select{max-width:100%;width:100%;padding:12px;border-radius:10px;background:var(--input);color:var(--ink);border:1px solid var(--line)}
.ext h2{gap:9px}.ext .version{margin-left:7px}
.ext nav{overflow:visible;min-height:42px}.ext header{min-height:58px}
@media(max-width:735px){
 .ext{width:100vw;height:100dvh;border-radius:0;border:0}header{padding:11px 12px 5px}h2{font-size:17px}
 nav{gap:0;justify-content:space-around;padding:0 6px}nav button{padding:9px 2px;font-size:12px;gap:3px}
 .workspace-ext{flex-direction:column}aside{width:100%;border:0;display:flex;flex-direction:row;align-items:center;gap:5px;padding:6px 10px;flex:none;overflow-x:auto;border-bottom:1px solid var(--line)}
 aside h4{display:none}aside button{width:auto;flex:none;margin:0;max-width:160px}
 .manage,.review-card{padding:17px 15px 24px}.samples button{padding:10px}.samples{grid-template-columns:1fr}.actions{padding-left:0}
 .top,.links,.compose,.history{padding:10px}.top h3{font-size:15px}.top button{padding-inline:6px}.top{gap:5px}
 .links{max-height:105px}.caution{flex-wrap:wrap}.choices{max-height:34vh}
}
.people-search,.ext select{padding:9px 10px;border-radius:10px;min-width:0;max-width:100%;color:var(--ink);background:var(--input);border:1px solid var(--line);font:inherit}
.people-search{margin:6px 4px 12px;flex:none}
.route-choice,.rename{display:flex;align-items:center;gap:8px;padding:12px 16px;flex:none;border-top:1px solid var(--line)}
.route-choice select,.via-only{flex:1;min-width:0}.via-only{color:var(--muted);font-size:13px;overflow-wrap:anywhere}.route-choice button{flex:none}.ext blockquote{margin:0 0 6px;padding:3px 8px;max-height:55px;overflow:auto;overflow-wrap:anywhere;color:var(--muted);font-size:13px;border-left:3px solid var(--blue)}
.shared-image{display:block;max-width:min(270px,100%);max-height:200px;border-radius:10px;margin:6px 0;object-fit:contain}
.compose .shared-image{max-height:72px}.ext .quote-line,.attach{font-size:12px;color:var(--blue);padding:4px 6px;cursor:pointer}.attach{position:relative;overflow:hidden;flex:none}
.attach input{position:absolute;inset:0;opacity:0;cursor:pointer}.attach:focus-within{outline:2px solid var(--blue)}
@media(max-width:735px){.route-choice{padding:8px;gap:4px}.route-choice button{padding-inline:6px}.people-search{max-width:135px;margin:0}.top.row{flex-wrap:wrap}.top .grow{min-width:90px}}
.ext .monogram{flex:none;display:grid;place-items:center;width:33px;height:33px;border-radius:50%;font-size:15px;font-weight:650;background:color-mix(in srgb,var(--blue) 18%,var(--paper));color:var(--blue);overflow:hidden}
.ext .main-face{width:42px;height:42px}.ext .monogram img{width:100%;height:100%;object-fit:cover}
.ext .person-item{justify-content:flex-start;gap:10px;border-radius:12px;padding:9px 10px;text-align:left}
.ext .person-item small{background:var(--paper);padding:1px 7px;border-radius:8px}
.ext .history .origin{display:flex;align-items:center;gap:5px;font-weight:550}.origin i{width:6px;height:6px;border-radius:50%;background:var(--blue)}
.ext .history .me .origin{justify-content:flex-end}.me .origin i{background:var(--safe)}
.ext .history article>div:not(.line-tools){border-radius:18px 18px 18px 5px;line-height:1.6;font-size:15px}
.ext .history article.me>div:not(.line-tools){border-radius:18px 18px 5px 18px}
.ext .link-row:has(button:first-child:hover){border-color:var(--blue)}
@media(max-width:735px){.ext .person-item{padding:4px 7px;gap:6px}.ext .main-face{display:none}.ext .version{font-size:11px}}
.history article.located>div:first-of-type{outline:2px solid var(--blue);outline-offset:2px}
.meta-line{display:flex;align-items:center;flex-wrap:wrap;gap:3px 9px}
.me .meta-line{justify-content:flex-end}
.ext .meta-line small{margin:2px 0}
.ext .line-tools{display:flex;gap:4px;align-items:center}
.me .line-tools{justify-content:flex-end}
.ext .line-tools button,.ext .jump-original{font-size:12px;padding:2px 5px;color:var(--blue);gap:4px}
.line-tools svg,.jump-original svg{width:13px;height:13px}
.ext .jump-original{padding:0;display:inline-flex;color:var(--muted);max-width:100%}
.ext .show-image{padding:0;cursor:zoom-in;max-width:100%}
.ext .file-card{display:flex;align-items:center;gap:8px;min-width:0;margin:4px 0;padding:9px 12px;border-radius:9px;background:var(--input);color:var(--ink);overflow-wrap:anywhere}
.ext .file-card svg{color:var(--blue)}
.photo-preview{display:grid;place-items:center;position:absolute;inset:0;z-index:4;background:#10111be8}
.photo-preview img{max-width:90%;max-height:76dvh;border-radius:9px}
.ext .close-photo{position:absolute;top:15px;right:18px;background:var(--paper)}
.ext .reply-panel{--space:16px}
.ext .route-choice{padding-block:9px}
.ext .route-choice .via{background:var(--input);color:var(--muted)}
.ext .route-choice .via:hover{background:var(--light);color:var(--blue)}
.ext .route-choice+.compose,.ext .route-choice+.reply-panel{border-top:0;padding-top:0}
.ext .attach{display:flex;align-items:center;gap:4px}
@media(max-width:735px){.ext .links{flex-wrap:nowrap;overflow-x:auto;max-height:65px;padding:6px 10px}.link-row{flex:none}.ext .top{padding-block:6px}.ext .route-choice{flex-wrap:wrap}.route-choice select{flex-basis:110px}.ext .route-choice button{font-size:12px;padding:5px}.ext .attach{flex-direction:column}.history article{max-width:93%}}
.web-launchers{display:flex;width:100%;justify-content:center;gap:12px;margin-bottom:14px}
.ext .web-launchers button{flex-direction:column;flex:1;max-width:180px;min-width:0;border:1px solid var(--line);background:var(--input);border-radius:16px;padding:20px 8px 16px;gap:4px}
.ext .web-launchers button:hover{border-color:var(--blue);color:var(--blue)}
.web-launchers svg{width:46px;height:46px;margin:0 0 8px}
.web-launchers strong{font-size:16px}
.site-form{display:grid;gap:12px}
.site-form label:not(.trust){display:grid;gap:6px}
.site-form input:not([type=checkbox]){background:var(--input);color:var(--ink);border:1px solid var(--line);border-radius:10px;padding:12px;font:inherit;min-width:0;width:100%}
.custom-badge{display:grid;place-items:center;flex:none;width:38px;height:38px;background:#5849a0;color:white;border-radius:12px;overflow:hidden;font-size:18px}
.site-preview{overflow-wrap:anywhere}.site-preview small{display:block}
.web-card .grow{overflow-wrap:anywhere}
.web-actions{flex-wrap:wrap}.archive-reply{padding:10px 15px}
.web-heading{align-items:center;margin-bottom:5px}
.web-cards{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,285px),1fr));gap:12px;margin:14px 0 26px}
.web-card{padding:16px;border-radius:16px;background:var(--input);border:1px solid var(--line)}
.web-card .row>svg,.web-review>svg{width:42px;height:42px;flex:none}
.web-card h4{font-size:16px}
.web-card .state{align-self:start}
.web-card .available{color:var(--blue)}
.web-actions{display:flex;align-items:center;gap:6px;margin-top:15px}
.ext .web-actions .remove-web{margin-left:auto;color:var(--muted)}
.ext .web-actions .accent{background:var(--paper);font-weight:600}
.ext .open-site svg:first-child{width:22px;height:22px}
.ext .open-site svg:last-child{width:13px;height:13px;margin-left:auto;color:var(--muted)}
.ext .web-review{max-width:530px;margin:auto;padding:32px}
.web-review h3{margin:14px 0 4px;font-size:21px}
.web-host{display:flex;align-items:center;gap:6px;margin-bottom:22px;color:var(--blue)}
.ext .web-review p{line-height:1.8;font-size:14px}
</style>
