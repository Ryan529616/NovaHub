<script setup>
import {computed,nextTick,onMounted,onUnmounted,ref,watch} from 'vue'
import {english,tr} from './language'
import {searchMessages,readingOrder,unpackPhoto} from './inboxSearch'
import InboxMatch from './InboxMatch.vue'
import SyncDetails from './SyncDetails.vue'
import {ArrowDown,ArrowUp,ArrowDownToLine,Bookmark as DeskBookmark,Sunrise as DeskSunrise} from 'lucide-vue-next'
import {localThreads,combineHistory,deliveryLabel,originalKey} from './extensionInbox'
import DataManager from './DataManager.vue'
import SocialAssist from './SocialAssist.vue'
import ReplyComposer from './ReplyComposer.vue'
import {createReplyDrafts,reviewable,reviewBar} from './replyDrafts'
import {dueReminders,socialGroups,localDateInput,brief} from './socialWorkspace'
import {Pin,PinOff,BellOff,BellRing,AlarmClock,Ellipsis,Sparkles,CornerUpLeft,ShieldCheck} from 'lucide-vue-next'
import {CheckCheck,ChevronDown,ChevronLeft,ChevronRight,Instagram,MessageCircle,AtSign,MessagesSquare,Settings2,X,EyeOff,Undo2,Eye,Check,Search,ArrowUpRight,ListChecks,Inbox} from 'lucide-vue-next'
import {inboxId,conversationRows} from './socialDisplay'
import SocialAvatar from './SocialAvatar.vue'
import SocialText from './SocialText.vue'
import {createDemo,demoAction} from './demoInbox'
import {acceptPulse,sourceHealth} from './inboxHealth'
import {startInInbox,preferInbox} from './inboxStart'
import {notices,enNotices} from './setup'
import {socialTimeline,recentSenders,conversationId,socialTimeHint,linePreviewNote,instagramCount,visibleUpdates,notificationText} from './socialDisplay'
const socialNotice=computed(()=>(english.value?enNotices:notices).social)
const props=defineProps({deskPrefs:Object,starred:Array,archives:{type:Array,default:()=>[]},archiveSites:{type:Array,default:()=>[]},demo:Boolean,meta:Object,collapsed:Boolean,tasks:Number,api:Function,active:Boolean,destinations:{type:Array,default:()=>[]}})
const host=props.demo?null:window.chrome?.webview
const replies=createReplyDrafts(message=>host.postMessage(message),props.demo)
const composer=ref(null),replyKey=ref('')
const nativeApps={
  instagram:{name:'Instagram',icon:Instagram},line:{name:'LINE',icon:MessageCircle},
  messenger:{name:'Messenger',icon:MessagesSquare},threads:{name:'Threads',icon:AtSign}
}
const apps={...nativeApps,discord:{name:'Discord',icon:MessagesSquare},telegram:{name:'Telegram',icon:MessageCircle}}
const filters=computed(()=>Object.fromEntries(Object.entries(apps).filter(([id])=>nativeApps[id]||props.archiveSites.includes(id))))
watch(filters,list=>{if(selected.value&&!list[selected.value])selected.value=''})
const states=computed(()=>english.value?{starting:'Connecting to Windows notifications…',denied:'Notification access is off.',limited:'Not all sources could be identified.',error:'Notifications temporarily unavailable.',paused:'All sources are paused.'}:{starting:'正在連接 Windows 通知中心…',denied:'Windows 還沒允許 NovaHub 讀取通知。',
  limited:'目前無法核對瀏覽器的通知來源，僅顯示可辨識的應用程式。',error:'暫時讀不到通知，稍後會自動重試。',paused:'所有來源已暫停。'})
const packet=ref(props.demo?createDemo(english.value):null),panel=ref(null),dock=ref(null),settings=ref(false),selected=ref(''),alert=ref(null)
const managing=ref(false),manager=ref(null)
const rows=computed(()=>(packet.value?.items||[]).filter(x=>!x.ignored).concat(props.demo?[]:props.archives))
const ignored=computed(()=>(packet.value?.items||[]).filter(x=>x.ignored))
const now=ref(new Date())
const ordered=computed(()=>socialTimeline(rows.value,now.value))
const thread=ref('')
const listRows=computed(()=>conversationRows(ordered.value))
const recent=computed(()=>recentSenders(listRows.value.filter(r=>!r.item.archivedWeb),now.value))
const listCaption=computed(()=>listRows.value.find(x=>inboxId(x.item)===thread.value)?.item.listCaption)
const reasons=computed(()=>english.value?{manual:'Ignored',official:'Official',merchant:'Business',promotion:'Promotion'}:{manual:'手動忽略',official:'官方帳號',merchant:'商家',promotion:'宣傳通知'})
const actionTitle=item=>english.value?(item.ignored?'Keep':item.explicitKeep?'Restore automatic filtering':'Ignore'):(item.ignored?'保留':item.explicitKeep?'恢復自動判斷':'忽略')+
  (item.forThread?'這個對話':'這一則通知')
function setRule(item){
  command('rule:'+(item.ignored?'keep':item.explicitKeep?'auto':'ignore')+':'+item.key)
}
const emit=defineEmits(['save-card','daily','toggle','summary','tasks','feedback','show','close','due','prepare','demo','return-settings','people','archive','open-web','excerpt'])
const counts=computed(()=>Object.fromEntries(Object.keys(apps).map(id=>[id,rows.value.filter(x=>x.source===id&&x.unread).length])))
const online=ref(navigator.onLine!==false)
const health=computed(()=>Object.fromEntries(Object.keys(apps).map(id=>[id,
  sourceHealth(packet.value||{},id,+now.value,online.value,english.value)])))
const summaryState=computed(()=>{
  const ids=Object.keys(nativeApps).filter(id=>!off(id))
  const issues=ids.filter(id=>health.value[id].tone==='warn')
  const count=ids.filter(id=>health.value[id].tone==='ok').length
  if(props.archiveSites.includes(selected.value))return {tone:'ok',label:tr('本機匯入 · ','Local import · ')+selectedRows.value.length}
  if(selected.value)return health.value[selected.value]
  if(!ids.length)return {tone:'off',label:tr('選擇第一個通知來源','Choose your first source')}
  if(!online.value)return {tone:'warn',label:tr('已離線 · 顯示已保存的預覽','Offline · Showing saved previews')}
  if(issues.length===1)return {tone:'warn',label:apps[issues[0]].name+' · '+health.value[issues[0]].label}
  if(issues.length)return {tone:'warn',label:tr(issues.length+' 個來源需檢查',issues.length+' sources need attention')}
  return {tone:count===ids.length?'ok':'wait',label:count===ids.length?
    tr('已檢查 '+count+' 個收件列表',count+' inbox'+(count>1?'es':'')+' checked'):
    tr('正在檢查列表 · '+count+'/'+ids.length,'Checking inboxes · '+count+'/'+ids.length)}
})
function network(){online.value=navigator.onLine!==false;refreshClock()}
function checkedTime(at){
  return at?new Date(at).toLocaleString(english.value?'en-GB':'zh-TW',
    {month:'numeric',day:'numeric',hour:'2-digit',minute:'2-digit',second:'2-digit',hourCycle:'h23'}):'—'
}
function receiptKind(item){
  if(item.archivedWeb)return item.excerpt?tr('手動摘錄','Saved excerpt'):tr('匯入紀錄','Imported')
  if(item.individual||item.lineSync==='synced'||item.igBody)return tr('逐則訊息','Individual message')
  if(instagramCount(item))return tr('僅有數量','Count only')
  if(item.windowsAt)return tr('Windows 通知','Windows notification')
  return tr('收件列表預覽','Inbox preview')
}
const unread=computed(()=>rows.value.filter(x=>x.unread).length)
const tab=ref('all'),query=ref(''),editIdentity=ref(false),searchBox=ref(null),scrollList=ref(null)
const ignoredView=computed(()=>tab.value==='ignored')
const selectedRows=computed(()=>rows.value.filter(x=>!selected.value||x.source===selected.value))
const current=computed(()=>rows.value.filter(x=>inboxId(x)===thread.value))
const threadRows=computed(()=>socialTimeline(current.value,now.value))
const threadHead=computed(()=>threadRows.value[0]?.item)
const unreadCount=computed(()=>selectedRows.value.filter(x=>x.unread).length)
const replyingTo=computed(()=>current.value.find(i=>i.key===replyKey.value)||threadHead.value)
const canReview=computed(()=>!props.demo&&reviewable(replyingTo.value,packet.value,+now.value,online.value))
const replyBar=computed(()=>props.demo?'':reviewBar(replyingTo.value,packet.value,+now.value,online.value))
const sendHolds=computed(()=>new Set(rows.value.filter(x=>x.sendHeld).map(inboxId)))
const holdOf=item=>item?.exchanges?.find(m=>m.delivery==='submitted'||m.delivery==='unknown')
const heldItem=computed(()=>current.value.find(holdOf))
const pendingCount=computed(()=>new Set(selectedRows.value.filter(holdOf).map(inboxId)).size)
watch(pendingCount,n=>{if(!n&&tab.value==='held')tab.value='all'})
const drafted=computed(()=>new Set(rows.value.filter(replies.has).map(inboxId)))
function writeReply(item){
  replyKey.value=item.key
  nextTick(()=>composer.value?.focus())
}
const groups=computed(()=>searching.value?hits.value:socialGroups(ignoredView.value?socialTimeline(ignored.value,now.value):tab.value==='unread'?ordered.value:listRows.value,{
  source:selected.value,tab:tab.value,query:query.value,now:now.value
}).filter(g=>tab.value==='held'?sendHolds.value.has(g.id):tab.value!=='drafts'||drafted.value.has(g.id)))
const reader=ref(null),target=ref(''),scope=ref(''),days=ref(0),hitLimit=ref(50)
const scopeName=computed(()=>scope.value&&rows.value.find(i=>inboxId(i)===scope.value)?.title)
const searching=computed(()=>!!query.value.trim())
const captionHits=computed(()=>new Map(listRows.value.filter(r=>r.item.listCaption&&!r.item.listCaption.mine).map(r=>[r.item.key,r.item.listCaption])))
const direction=ref('')
const searchable=computed(()=>socialTimeline(combineHistory(rows.value),now.value))
const hits=computed(()=>searching.value?searchMessages(ignoredView.value?socialTimeline(ignored.value,now.value):searchable.value,{
  direction:direction.value,
  source:selected.value,tab:tab.value,query:query.value,days:days.value,now:now.value,captions:captionHits.value
}).filter(r=>(!scope.value||r.id===scope.value)&&(tab.value!=='held'||sendHolds.value.has(r.id))&&(tab.value!=='drafts'||drafted.value.has(r.id))):[])
const activeHit=computed(()=>target.value?hits.value.find(r=>r.hit===target.value):null)
const hitIndex=computed(()=>hits.value.indexOf(activeHit.value))
const shownGroups=computed(()=>searching.value?hits.value.slice(0,hitLimit.value):groups.value)
const away=ref(false),arrivals=ref(0)
const firstUnread=computed(()=>[...threadRows.value].reverse().find(r=>r.item.unread))
const unreadKey=computed(()=>firstUnread.value?.item.key)
const jumpPending=ref('')
function resultTime(hit){
  if(!hit.at)return tr('未知','Unknown')
  const dt=new Date(hit.at)
  const options={month:'numeric',day:'numeric',...(hit.dayOnly?{}:{hour:'2-digit',minute:'2-digit',hourCycle:'h23'})}
  if(dt.getFullYear()!==now.value.getFullYear())options.year='numeric'
  return (hit.item.estimated?'≈ ':'')+dt.toLocaleString(english.value?'en-GB':'zh-TW',options)
}
function scrollState(){
  const el=reader.value
  if(!el||!el.clientHeight)return
  away.value=el.scrollHeight-el.scrollTop-el.clientHeight>64
  if(!away.value)arrivals.value=0
}
function latest(){
  const el=reader.value
  if(el)el.scrollTop=el.scrollHeight
  away.value=false;arrivals.value=0;jumpPending.value=''
}
function reveal(key,caption=false){
  const row=threadRows.value.find(r=>r.item.key===key)
  if(row?.olderUpdate)expanded.value.add(row.olderUpdate.id)
  jumpPending.value=key
  nextTick(()=>{
    if(jumpPending.value!==key||!reader.value)return
    const el=caption?reader.value.querySelector('.current-line'):
      [...reader.value.querySelectorAll('[data-receipt]')].find(x=>x.dataset.receipt===key)
    if(el){
      const box=reader.value.getBoundingClientRect(),rect=el.getBoundingClientRect()
      reader.value.scrollTop+=rect.top-box.top-Math.max(40,(box.height-rect.height)/2)
      scrollState()
    }
    jumpPending.value=''
  })
}
function chooseHit(hit){
  if(!hit||ignoredView.value)return
  target.value=hit.hit
  hitLimit.value=Math.max(hitLimit.value,hits.value.indexOf(hit)+1)
  preview(hit.item,hit.hit,!!hit.caption)
  nextTick(()=>scrollList.value?.querySelector('.chosen')?.scrollIntoView({block:'nearest'}))
}
function shiftHit(delta){
  if(!hits.value.length)return
  const start=hitIndex.value<0?(delta<0?0:-1):hitIndex.value
  chooseHit(hits.value[(start+delta+hits.value.length)%hits.value.length])
}
function searchThread(){
  scope.value=thread.value;target.value='';days.value=0;query.value=''
  if(tab.value==='ignored')tab.value='all'
  if(window.matchMedia('(max-width:920px)').matches)back()
  nextTick(()=>searchBox.value?.focus())
}
function clearQuery(){
  target.value='';scope.value='';days.value=0;query.value=''
}
watch([query,days,selected,tab,scope,direction],()=>{
  hitLimit.value=50;target.value=''
  if(!query.value.trim()){days.value=0;direction.value=''}
  if(tab.value==='unread'||tab.value==='ignored')direction.value=''
  if(scrollList.value)scrollList.value.scrollTop=0
  if(assist.value==='list')endAssist()
  reportImages()
})
watch(reader,el=>{
  if(!el||jumpPending.value)return
  if(activeHit.value)reveal(target.value,activeHit.value.caption)
  else if(unreadKey.value)reveal(unreadKey.value)
  else nextTick(latest)
})
watch(()=>threadRows.value.map(r=>r.item.key),(keys,prior)=>{
  if(!thread.value||!reader.value||!prior.length||!keys.length||keys[0]===prior[0]||jumpPending.value)return
  const at=keys.indexOf(prior[0])
  if(at<1)return
  if(away.value||activeHit.value)arrivals.value+=at
  else nextTick(latest)
})
function locateUnread(){if(unreadKey.value)reveal(unreadKey.value)}
const laterCount=computed(()=>new Set(selectedRows.value.filter(i=>i.remindAt>0).map(inboxId)).size)
const due=computed(()=>dueReminders(ordered.value,now.value.getTime()))
const remindCard=ref(false),reminderTime=ref(''),reminderError=ref(''),extra=ref(false),dueToast=ref(false)
const assist=ref(''),proposed=ref(''),destination=ref(''),transferError=ref('')
const providers=ref([]),suggestion=ref(''),thinking=ref(false)
const provider=computed(()=>providers.value.find(p=>'provider/'+p.instance===destination.value))
// Editing the proposed message invalidates suggestions, but the provider
// directory is valid until this particular assistant view is closed.
let requestEpoch=0,assistEpoch=0
function origin(){
  const item=replyingTo.value
  return assist.value==='thread'&&item?.replySlot?{key:item.key,slot:item.replySlot,source:item.source,title:item.title}:null
}
function useAnswer(target,body){
  const item=rows.value.find(i=>i.key===target?.key&&i.source===target.source&&i.replySlot===target.slot&&i.title===target.title)
  if(!item||!replies.place(item,body))return false
  open('',inboxId(item),true)
  writeReply(item)
  return true
}
function placeSuggestion(){
  if(!useAnswer(origin(),suggestion.value))transferError.value=tr('請確認原對話仍有效、回覆框空白且不超過 2,000 字。','Check the original chat, empty draft and 2,000 character limit.')
}
async function suggest(){
  if(!provider.value||thinking.value||!proposed.value.trim())return
  const {id,instance}=provider.value,epoch=requestEpoch,prompt=proposed.value
  thinking.value=true;transferError.value=''
  try{
    const result=await props.api('extensions',{op:'suggest',id,instance,text:prompt,confirmed:true})
    if(epoch===requestEpoch&&provider.value?.instance===result.instance&&prompt===proposed.value)suggestion.value=result.suggestion
  }catch(e){if(epoch===requestEpoch)transferError.value=e.message}
  finally{if(epoch===requestEpoch)thinking.value=false}
}
const transferTarget=computed(()=>props.destinations.find(t=>t.room===destination.value))
const assistItems=computed(()=>{
  if(assist.value==='thread')return threadRows.value.map(r=>r.item)
  if(searching.value)return hits.value.filter(r=>!r.caption&&!r.item.localEvent).map(r=>r.item)
  const ids=new Set(groups.value.map(g=>g.id))
  return ordered.value.map(r=>r.item).filter(x=>ids.has(inboxId(x))&&(tab.value!=='unread'||x.unread))
})
function endAssist(){
  assistEpoch++;requestEpoch++;thinking.value=false;providers.value=[];suggestion.value=''
  assist.value='';proposed.value='';destination.value='';transferError.value=''
}
function startAssist(scope){
  clearPeek();extra.value=remindCard.value=editIdentity.value=false;endAssist();assist.value=scope
  if(!props.demo&&props.api&&scope==='thread'){
    const epoch=assistEpoch
    props.api('extensions',{op:'providers'}).then(r=>{if(epoch===assistEpoch)providers.value=r.providers||[]}).catch(()=>{})
  }
}
watch([destination,proposed],()=>{suggestion.value='';transferError.value='';thinking.value=false;requestEpoch++})
function confirmDraft(text){proposed.value=text;destination.value='';transferError.value=''}
function placeDraft(){
  const t=transferTarget.value
  if(t&&proposed.value)emit('prepare',{id:t.room,agent:t.agent,text:proposed.value,origin:origin()})
}
function refreshClock(){now.value=new Date()}
let ticker,toastTimer
const announced=new Set()
function announceDue(){
  if(props.deskPrefs?.focus||document.hidden||!document.hasFocus()||!agreed.value)return
  const fresh=due.value.filter(i=>!announced.has(i.source+'/'+i.remindAt+'/'+inboxId(i)))
  if(!fresh.length)return
  for(const i of fresh)announced.add(i.source+'/'+i.remindAt+'/'+inboxId(i))
  if(!props.active){
    dueToast.value=true
    clearTimeout(toastTimer)
    toastTimer=setTimeout(()=>{dueToast.value=false},12000)
  }
}
watch(due,list=>{
  emit('due',list.length)
  if(!list.length)dueToast.value=false
  announceDue()
})
function setTab(value){
  scope.value=''
  endAssist();settings.value=false;thread.value='';clearPeek()
  tab.value=value
}
function changeSource(){
  setTab(tab.value)
}
function openReminders(){
  open('', '',true);tab.value='later';dueToast.value=false
}
function editReminder(){
  extra.value=editIdentity.value=false
  reminderError.value=''
  reminderTime.value=localDateInput(new Date(threadHead.value.remindAt>Date.now()?threadHead.value.remindAt:Date.now()+3600000))
  remindCard.value=!remindCard.value
}
function remind(at){
  if(!threadHead.value)return
  if(at!==0&&(!Number.isSafeInteger(at)||at<=Date.now())){
    reminderError.value=tr('請選未來的時間。','Choose a future time.');return
  }
  command('remind:'+threadHead.value.key+':'+at)
  remindCard.value=false;reminderError.value=''
}
const labels=computed(()=>({all:tr('全部','All'),unread:tr('未讀','Unread'),later:tr('稍後','Later'),ignored:tr('已忽略','Ignored')}))
const readLabel=computed(()=>selected.value?tr('將 '+apps[selected.value].name+' 全部標為已讀','Mark all '+apps[selected.value].name+' as read'):tr('全部標為已讀','Mark all as read'))
const localizedStamp=value=>english.value?value.replace('昨天','Yesterday').replace('今天','Today').replace('時間不詳','Unknown').replace('匯入','Imported').replace('約 ','~'):value
const stamp=ts=>new Date(ts).toLocaleString(english.value?'en-GB':'zh-TW',{month:'numeric',day:'numeric',hour:'2-digit',minute:'2-digit',hourCycle:'h23'})
const localHeading=row=>english.value?(row.day?new Date(row.day).toLocaleDateString('en-GB',{weekday:'short',month:'short',day:'numeric'}):'No date'):row.heading
const summary=item=>item.listCaption?(item.listCaption.mine?tr('我：','Me: '):'')+item.listCaption.text:item.lineBody||item.messengerBody||item.igBody||brief(item,english.value)||tr('未提供內文','No preview')
const hintFor=item=>item.listCaption?.mine?tr('LINE 列表上最後一則是你送出的','The last message in the LINE list is yours'):item.listCaption?tr('LINE 最新列表預覽，未確認發話者','LINE list preview, sender unconfirmed'):english.value?(item.estimated?'Approximate · ':'')+(item.sourceAt||item.at?stamp(item.sourceAt||item.at):'Unknown'):socialTimeHint(item)

watch(()=>!proposed.value?null:assistItems.value.map(i=>[i.key,i.title,summary(i)]), (items,before)=>{
  if(proposed.value&&before&&JSON.stringify(items)!==JSON.stringify(before)){proposed.value='';destination.value=''}
})
watch(()=>props.active,on=>{
  if(!on){managing.value=false;endAssist();clearPeek();extra.value=remindCard.value=editIdentity.value=false;settings.value=false}
  else {hide();dueToast.value=false;refreshClock()}
  reportImages()
})
watch(()=>[packet.value?.agreed,packet.value?.off?.join(','),packet.value?.sources?.instagram==='account',packet.value?.sources?.messenger==='account'],(v,p)=>{
  if(p&&p.some((x,i)=>x!==v[i])){endAssist();thread.value='';query.value='';clearPeek()}
})
const lineKey=computed(()=>!props.demo&&props.active&&!assist.value&&!settings.value&&threadHead.value?.direct&&threadHead.value.source==='line'?threadHead.value.key:'')
const autoIG=computed(()=>packet.value.instagramSync)
const igStatus=computed(()=>{
  const s=autoIG.value
  if(english.value)return !s?.enabled?'Paused':packet.value.historyError?'Storage error':s.atCapacity?'At capacity':packet.value.sources?.instagram!=='ready'?'Waiting for the Instagram inbox':s.watching?s.watching+' chats verified · '+s.retained+' previews':'Waiting for verified chats'
  if(!s?.enabled)return '已暫停，仍保留既有紀錄和一般通知。'
  if(packet.value.historyError)return '本機加密紀錄無法讀寫，已暫停同步。'
  if(s.atCapacity)return '通知紀錄已滿，已停止補入舊訊息。'
  if(packet.value.sources?.instagram!=='ready')return '等待 IG 收件匣連線。'
  if(!s.watching)return '等待可核對的個人對話。'
  return '已核對 '+s.watching+' 個對話 · 已保留 '+s.retained+' 則來訊'
})
const autoLine=computed(()=>packet.value.lineSync)
const lineStatus=computed(()=>{
  const s=autoLine.value
  if(english.value)return !s?.enabled?'Paused':s.state==='login'?'Not paired. Notification previews only.':s.state==='storage'?'Storage error':s.state==='helper-changed'?'Reinstall NovaHub to restore LINE sync. Previews only.':s.pending?'Checking messages…':'Message sync enabled'
  if(!s?.enabled)return '已暫停逐則同步，仍會收到 LINE 通知。'
  if(s.state==='storage')return '加密紀錄無法讀寫，已暫停同步。'
  if(s.state==='login')return '還沒和 LINE 配對，目前只有 LINE 的通知預覽。'
  if(s.state==='helper-changed')return 'LINE 讀取程式不完整，請重新安裝 NovaHub。目前只有通知預覽。'
  if(s.pending)return '正在核對 '+s.pending+' 批新來訊，先顯示 LINE 預覽。'
  return '自動同步新收到的私訊文字，不開聊天室、不送已讀。群組維持原通知。'
})
const peek=ref(null)
let peekTimeout
const precise=ts=>new Date(ts).toLocaleString('zh-TW',{month:'numeric',day:'numeric',hour:'2-digit',minute:'2-digit',second:'2-digit',hourCycle:'h23'})
function clearPeek(){
  clearTimeout(peekTimeout)
  if(peek.value?.pending)command('line-close:'+peek.value.request)
  peek.value=null
}
watch(lineKey,clearPeek)
function recentLine(event,both=false){
  if(!event.isTrusted||!lineKey.value||!props.active||document.hidden||!document.hasFocus())return
  clearPeek()
  const key=lineKey.value,request=crypto.randomUUID().replaceAll('-','').slice(0,16)
  peek.value={key,request,pending:true,both}
  command((both?'line-dialog:':'line-recent:')+request+':'+key)
  peekTimeout=setTimeout(()=>{
    if(peek.value?.request!==request)return
    clearPeek();peek.value={error:tr('連線逾時，未更新來訊。','Connection timed out. No new messages were loaded.')}
  },40000)
}
function receivedLine(data){
  if(!peek.value?.pending||data.request!==peek.value.request||data.key!==lineKey.value||!props.active||
     document.hidden||!document.hasFocus())return
  clearTimeout(peekTimeout)
  const both=peek.value.both
  if(data.state==='ok'&&!!data.both===both&&Array.isArray(data.messages)&&data.messages.length<=(both?50:5)&&data.messages.every(
    m=>(m?.Who==='other'||both&&m?.Who==='me')&&typeof m.Text==='string'&&Number.isSafeInteger(m.At)&&m.At>0)){
    peek.value={messages:data.messages,partial:data.partial,both}
    if(both)nextTick(()=>{const el=reader.value?.querySelector('.line-dialog');if(el)el.scrollTop=el.scrollHeight})
  }else{
    const reasons={'no-match':'這一頁沒有符合通知時間與內容的來訊，未顯示對話。',identity:'無法唯一確認 LINE 聯絡人或通知。',login:'LINE 需要重新配對。',changed:'對話狀態已改變，請重新查看。',busy:'正在處理上一筆查詢，請稍後再試。'}
    const en={'no-match':'No matching message on this page.',identity:'Could not verify the LINE contact or notification.',login:'Pair LINE again.',changed:'Conversation changed. Check again.',busy:'Still checking. Please try again shortly.'}
    peek.value={error:tr(reasons[data.state]||'目前無法讀取近期來訊。',en[data.state]||'Recent messages are unavailable.')}
  }
}
const nickname=ref(''),asGroup=ref(false)
const edited=computed(()=>nickname.value.trim()!==(threadHead.value?.igName||'')||asGroup.value!==!!threadHead.value?.igGroup)
function saveIdentity(){
  const item=threadHead.value
  if(item?.igLabel&&edited.value)command('ig:'+(asGroup.value?'1':'0')+':'+item.key+':'+nickname.value.trim())
}
const expanded=ref(new Set())
const photoViewer=ref(null),photoKey=ref('')
const photoSource=computed(()=>props.active&&photoKey.value&&richRows.value.find(r=>r.item.key===photoKey.value)?.item.image)
function showPhoto(item){
  photoKey.value=item.key
  nextTick(()=>{if(photoSource.value)photoViewer.value?.showModal()})
}
watch(photoSource,value=>{if(!value)photoViewer.value?.close()})
const richRows=computed(()=>socialTimeline(combineHistory(current.value),now.value))
function jumpToQuote(item){
  const key=originalKey(item,richRows.value)
  if(!key){opened.value=tr('原訊息尚未保存。','Original has not been saved.');return}
  target.value=key;reveal(key)
}
const timeline=computed(()=>readingOrder(visibleUpdates(richRows.value,expanded.value)))
// Your own message from the original app lands at the end too. Follow it only when already there.
watch(()=>[thread.value,richRows.value[0]?.item.mine?richRows.value[0].item.key:''],([id,key],[before])=>{
  if(id&&id===before&&key&&reader.value&&!away.value&&!jumpPending.value&&!activeHit.value)nextTick(latest)
})
function toggleUpdates(id){
  if(expanded.value.has(id))expanded.value.delete(id)
  else expanded.value.add(id)
  reportImages()
}
const off=k=>packet.value?.off.includes(k)
function toggleSource(id,event){
  if(!off(id)&&!window.confirm(tr('關閉將清除這個平台的 Hub 通知、回覆草稿、提醒和快取。確定關閉？','Turn off this source and clear its Hub previews, reply drafts, reminders and cache?'))){event.target.checked=true;return}
  command('toggle:'+id)
}
function disconnectSource(id){
  if(!window.confirm(tr('解除連接會清除這個平台的 Hub 紀錄與回覆草稿。確認繼續？','Disconnect this source and clear its saved Hub history and reply drafts?')))return
  command('logout:'+id)
}
function command(cmd){
  if(props.demo)return demoAction(packet.value.items,cmd)
  host?.postMessage('social:'+cmd)
}
// Off until the owner has read what this does. The service keeps the answer, the desktop program acts on it.
const agreed=computed(()=>packet.value?.agreed!==false),deciding=ref(false),refusal=ref('')
async function agree(){
  if(props.demo)return
  if(deciding.value)return
  deciding.value=true;refusal.value=''
  try{await props.api('setup',{op:'settings',agree:'social'});command('consent');settings.value=true}
  catch(e){refusal.value=e.message}finally{deciding.value=false}
}
// A cancelled WebView sign-in also creates a browser folder. Only a
// verified inbox may hide the retry button. Disconnect is always explicit.
const hasProfile=id=>!!packet.value?.login?.[id]
const signed=id=>id==='line'?hasProfile(id):['ready','review','paused'].includes(packet.value?.sources?.[id])
const signing=id=>packet.value?.signing===(id==='line'?'line':'site')
// Opening the list or preview is local. Only explicit platform actions leave it.
const opens=computed(()=>!!packet.value?.opens),opened=ref('')
function visit(item){
  if(item.archivedWeb)return emit('open-web',item.source)
  opened.value=''
  if(opens.value){hide();command('open:'+item.key)}
  else if(!props.active)open(item.source,conversationId(item))
  else if(item.unread)command('read:'+item.key)
}
function arrived({source,result}){
  if(!Object.hasOwn(apps,source)||result==='opened')return
  const name=apps[source].name
  const text=english.value?(result==='failed'?'Could not open '+name:'Opened '+name+' instead of an exact thread.'):result==='failed'?'打不開 '+name+'。':source==='line'?'找不到唯一符合的聊天室，已切到 LINE。':'找不到這個對話的網址，已改開 '+name+' 收件匣。'
  if(props.active)opened.value=text
  else emit('feedback',text)
}
const label=item=>apps[item.source].name.toLowerCase()===item.title.toLowerCase()?apps[item.source].name:apps[item.source].name+' · '+item.title
// Only totals leave the widget. Decode success is distinct from an item
// having an image string, and a hidden dialog has no painted rows.
let lastReport='',scheduled=false
function reportImages(){
  if(props.demo||scheduled)return
  scheduled=true
  nextTick(()=>{
    scheduled=false
    if(!panel.value||!dock.value||!Number.isInteger(packet.value?.revision))return
    const decoded=img=>img?.complete&&img.naturalWidth>0&&img.naturalHeight>0
    const list=panel.value.querySelectorAll('.social-row')
    const ready=[...panel.value.querySelectorAll('.social-row img')].filter(decoded)
    const rendered=ready.filter(x=>x.getClientRects().length&&x.clientWidth&&x.clientHeight).length
    const errors=panel.value.querySelectorAll('.social-row .photo-error').length
    const dockReady=[...panel.value.querySelectorAll('.recent-pictures img')].filter(decoded).length
    const chats=dock.value.querySelectorAll('.social-chat')
    const recentReady=[...chats].filter(el=>decoded(el.querySelector('img'))).length
    const sources=recent.value.map(r=>({line:'L',instagram:'I',messenger:'M',threads:'T'})[r.item.source]).join('')
    const info=[packet.value.revision,list.length,ready.length,dockReady,rendered,errors,chats.length,recentReady,sources].join(':')
    if(info!==lastReport){lastReport=info;command('images:'+info)}
  })
}
let timer,pendingKey=''
function hide(){clearTimeout(timer);alert.value=null}
const repeats=ref(1)
watch(()=>props.deskPrefs?.focus,()=>{hide();pendingKey=''})
function surface(nativeForeground=false){
  if(!pendingKey||document.hidden||(!nativeForeground&&!document.hasFocus())||props.active)return
  const item=rows.value.find(x=>x.key===pendingKey&&x.unread&&!x.muted&&!x.imported&&!x.listOnly)
  pendingKey=''
  if(!item)return
  if(props.deskPrefs?.focus&&(props.deskPrefs.focus==='quiet'||!props.deskPrefs.stars?.includes(inboxId(item))))return
  const count=rows.value.filter(r=>r.unread&&!r.muted&&inboxId(r)===inboxId(item)).length
  hide();repeats.value=Math.max(1,count);alert.value=item;timer=setTimeout(hide,6500)
}
function blur(){hide();clearPeek()}
function visibleAgain(){if(document.hidden)blur();else {refreshClock();surface();announceDue()}}
function preview(item,hitKey=null,caption=false){
  if(!item||item.ignored)return
  endAssist();clearPeek();settings.value=false;opened.value=''
  extra.value=editIdentity.value=remindCard.value=false
  if(!hitKey)target.value=''
  if(thread.value!==inboxId(item)){arrivals.value=0;away.value=false}
  thread.value=inboxId(item)
  replyKey.value=(heldItem.value||current.value.find(i=>i.key===item.anchorKey)||threadRows.value.find(r=>replies.has(r.item))?.item||threadHead.value)?.key||''
  expanded.value.clear()
  if(hitKey)reveal(hitKey,caption)
  else if(unreadKey.value)reveal(unreadKey.value)
  else nextTick(latest)
  nickname.value=threadHead.value?.igName||''
  asGroup.value=!!threadHead.value?.igGroup
  nextTick(()=>panel.value?.querySelector('.reader-heading')?.focus({preventScroll:true}))
  reportImages()
}
function back(){
  const id=thread.value
  clearPeek();endAssist();thread.value='';opened.value='';settings.value=false
  extra.value=editIdentity.value=remindCard.value=false
  nextTick(()=>{
    const i=searching.value?hitIndex.value:groups.value.findIndex(g=>g.id===id)
    const target=scrollList.value?.querySelectorAll('.conversation-row')[i]||searchBox.value
    target?.focus({preventScroll:true})
  })
  reportImages()
}
watch(threadHead,item=>{if(thread.value&&!item)back()})
function open(source='',id='',reset=false,original=''){
  if(!packet.value)return
  emit('show')
  pendingKey='';hide();refreshClock()
  if(source||id||reset){
    setTab('all');query.value='';selected.value=id?'':source
    if(id){
      const row=ordered.value.find(r=>inboxId(r.item)===id)?.item
      if(original&&row){
        const exact=combineHistory(rows.value.filter(i=>inboxId(i)===id)).find(i=>i.key===original)
        if(!exact){opened.value=tr('這則原文已無法定位。','Original no longer available.');return}
        preview(exact,original)
        // Resetting the old search clears its highlight in a watcher. Mark
        // the requested original only after that reset has finished.
        nextTick(()=>{
          if(thread.value===id&&!query.value)target.value=original
        })
      }else preview(row)
    }
  }
  reportImages()
}
function search(){
  if(!agreed.value&&!props.archives.length||managing.value)return
  scope.value='';back();nextTick(()=>searchBox.value?.focus())
}
function escape(){
  if(photoViewer.value?.open){photoViewer.value.close();return}
  if(managing.value){manager.value?.back();return}
  if(proposed.value){proposed.value='';return}
  if(assist.value){endAssist();return}
  if(extra.value||editIdentity.value||remindCard.value){extra.value=editIdentity.value=remindCard.value=false;return}
  if(settings.value){settings.value=false;return}
  if(thread.value){back();return}
  if(query.value||scope.value){clearQuery();return}
  emit('close')
}
function showSettings(){
  endAssist();clearPeek();settings.value=true;opened.value='';extra.value=remindCard.value=editIdentity.value=false
}
function updateIdle(){
  return !thinking.value&&!managing.value&&!assist.value&&!proposed.value&&!remindCard.value&&!editIdentity.value&&
    !deciding.value&&!peek.value?.pending&&!packet.value?.signing
}
function openData(){
  if(!host||!packet.value||props.demo)return
  open();showSettings();managing.value=true
}
const extensionInbox=computed(()=>props.demo?[]:[
 ...localThreads(packet.value,+now.value),
 ...localThreads({agreed:true,items:props.archives},+now.value)
])
// People uses the very same per-receipt draft store as the inbox. No
// native slots, draft text or WebView commands go through the connector API.
function extensionReply(route,key){
  if(!route?.source||!route.messages.some(m=>m.id===key))return
  const item=rows.value.find(i=>i.key===key&&inboxId(i)===route.id&&i.source===route.source)
  if(!item?.replySlot||!item.direct||item.ignored||packet.value?.sources?.[item.source]==='account')return
  return {book:replies,item,canReview:reviewable(item,packet.value,+now.value,online.value),bar:reviewBar(item,packet.value,+now.value,online.value),
    quote:summary(item),held:holdOf(item),app:apps[item.source].name}
}
const deskRows=computed(()=>props.demo?[]:combineHistory(rows.value.filter(m=>packet.value?.sources?.[m.source]!=='account'&&!packet.value?.off?.includes(m.source))))
const deskSources=computed(()=>packet.value?.sources||{})
const activeItem=computed(()=>props.active&&(deskRows.value.find(m=>m.key===target.value)||threadHead.value)||undefined)
async function placeDesk(target,text){
  const verified=()=>deskRows.value.find(i=>i.key===target.key&&i.source===target.source&&i.replySlot===target.slot&&
    i.title===target.title&&i.direct&&!i.igPending&&!i.igGroup&&!i.hasReply)
  const item=verified()
  if(!item?.replySlot||!text?.trim()||text.length>2000||props.demo)return false
  const d=replies.select(item)
  for(let i=0;i<80&&!d.loaded&&!d.error;i++)await new Promise(resolve=>setTimeout(resolve,80))
  return !!verified()&&useAnswer(target,text)
}
const sampleRows=computed(()=>props.demo?rows.value:[])
defineExpose({sampleRows,deskRows,deskSources,activeItem,placeDesk,open,escape,search,updateIdle,useAnswer,extensionReply,repliesIdle:replies.idle,extensionInbox,openData,openSources:()=>{open();showSettings()},problem:text=>{transferError.value=text}})
function markThread(){
  const item=threadHead.value
  if(!item)return
  const latest=current.value.reduce((a,b)=>a.at>=b.at?a:b)
  command((conversationId(item)?'read-thread:':'read:')+latest.key)
}
function markList(){
  if(query.value.trim()||!['all','unread'].includes(tab.value))return
  command(selected.value?'read-source:'+selected.value:'read')
}
function receive({data}){
  if(data?.type==='hub-reply-v1'){replies.receive(data);return}
  if(data?.type==='hub-clean-result'){manager.value?.done(data);return}
  if(data?.type==='hub-inbox-checks-v1'){
    if(acceptPulse(packet.value,data))refreshClock()
    return
  }
  if(data?.type==='hub-line-recent'){receivedLine(data);return}
  if(data?.type==='hub-social-opened'){arrived(data);return}
  if(data?.type!=='hub-social-v1'||!Array.isArray(data.items)||!Array.isArray(data.off)||
     !data.items.every(v=>v&&Object.hasOwn(apps,v.source)&&typeof v.key==='string'))return
  const previous=packet.value
  const anchor=threadHead.value?.key
  packet.value={...data,items:data.items.map(raw=>{
    const x=unpackPhoto(raw,data.photos)
    return x.igLabel?{...x,title:x.igLabel}:x
  })}
  replies.reconcile(packet.value)
  // A retained receipt can acquire a better thread alias after a backfill.
  const same=anchor&&rows.value.find(i=>i.key===anchor)
  if(same&&thread.value!==inboxId(same)){
    if(scope.value===thread.value)scope.value=inboxId(same)
    thread.value=inboxId(same)
  }
  emit('summary',{total:unread.value,line:counts.value.line,messenger:counts.value.messenger,instagram:counts.value.instagram})
  now.value=new Date()
  reportImages()
  nextTick(()=>command('displayed:'+data.items.length))
  if(alert.value){
    const live=rows.value.find(x=>x.key===alert.value.key&&x.unread&&!x.muted&&!x.ignored)
    if(live)alert.value=live
    else hide()
  }
  if(pendingKey&&!rows.value.some(x=>x.key===pendingKey&&x.unread))pendingKey=''
  if(props.active||(!data.arrival&&!data.pop))return
  // New hosts identify the new item. An older WebView packet can be matched
  // against its preceding snapshot, never against arbitrary old unread rows.
  const known=new Set(previous?.items.map(x=>x.key))
  const next=rows.value.find(x=>x.unread&&!x.muted&&!x.imported&&!x.listOnly&&
    (data.arrival?x.key===data.arrival:previous&&!known.has(x.key)))
  if(!next||previous?.items.some(x=>x.key===next.key&&x.unread&&!x.muted&&!x.ignored))return
  const mode=props.deskPrefs?.focus
  if(mode){
    if(mode==='quiet'||!props.deskPrefs.stars?.includes(inboxId(next)))return
    host?.postMessage('hub-daily:priority:'+next.key)
  }
  pendingKey=next.key
  if(data.pop)surface(true)
}
onMounted(()=>{
  if(props.demo){
    ticker=setInterval(refreshClock,15000)
    if(window.matchMedia('(min-width:921px)').matches)preview(packet.value.items[0])
    return
  }
  if(!host?.addEventListener)return
  host.addEventListener('message',receive)
  window.addEventListener('online',network)
  window.addEventListener('offline',network)
  window.addEventListener('blur',blur)
  window.addEventListener('focus',visibleAgain)
  document.addEventListener('visibilitychange',visibleAgain)
  ticker=setInterval(refreshClock,5000)
  command('hello')
})
onUnmounted(()=>{
  replies.dispose()
  clearInterval(ticker);clearTimeout(toastTimer)
  blur();host?.removeEventListener?.('message',receive)
  window.removeEventListener('online',network)
  window.removeEventListener('offline',network)
  window.removeEventListener('blur',blur);window.removeEventListener('focus',visibleAgain)
  document.removeEventListener('visibilitychange',visibleAgain)
})
</script>
<template>
  <section v-if="packet&&!demo" ref="dock" data-section="social" class="social-dock">
    <div class="label">
      <button class="fold" :aria-expanded="!collapsed" aria-controls="recent-senders" @click="$emit('toggle')">
        <ChevronRight/><span class="crop">{{tr('最近來訊','Recent messages')}}</span>
      </button>
      <button v-if="agreed" class="social-open" @click="open()" :title="tr('社群收件匣 · '+unread+' 則未讀','Social inbox · '+unread+' unread')">
        {{tr('收件匣','Inbox')}}
      </button>
    </div>
    <button v-if="!agreed" v-show="!collapsed" id="recent-senders" class="social-offer" @click="open()">{{tr('收 LINE、IG、Messenger、Threads 的來訊','Connect LINE, Instagram, Messenger and Threads')}}</button>
    <div v-else v-show="!collapsed" id="recent-senders">
      <p v-if="!recent.length" class="recent-empty">{{tr('尚無個人來訊','No direct messages yet')}}</p>
      <div v-for="r in recent" :key="r.id" class="social-person">
      <button class="social-chat" :class="{unread:r.unread}"
        :aria-label="apps[r.item.source].name+'，'+r.item.title+(r.item.igPending?tr('，待確認',', Unverified'):'')+'，'+r.unread+tr(' 則未讀，',' unread, ')+summary(r.item)"
        :title="[label(r.item)+' · '+localizedStamp(r.stamp),r.item.listCaption?hintFor(r.item):linePreviewNote(r.item),summary(r.item),r.unreadItem?tr('另有未讀 · ','Older unread · ')+notificationText(r.unreadItem):''].filter(Boolean).join('\n')" @click="open(r.item.source,r.id)">
        <SocialAvatar :item="r.item" :app="apps[r.item.source]" @settled="reportImages"/>
        <span class="social-lines">
          <span><strong class="crop"><SocialText :text="r.item.title"/></strong><time :title="hintFor(r.item)">{{localizedStamp(r.stamp)}}</time></span>
          <span><small class="crop"><span v-if="r.item.igPending" class="ig-pending">{{tr('待確認 · ','Unverified · ')}}</span><SocialText :text="summary(r.item)"/></small><b v-if="r.unread&&(!r.unreadItem||r.item.listCaption)" :class="{earlier:!!r.item.listCaption}" :title="tr('Hub 累計 '+r.unread+' 筆未讀通知',r.unread+' unread in Hub')">{{r.item.listCaption?tr('先前 ','Older '):''}}{{r.unread>99?'99+':r.unread}}</b></span>
          <span v-if="!r.item.listCaption&&r.item.nativeCount>1&&linePreviewNote(r.item)" class="line-batch">{{tr(linePreviewNote(r.item),'LINE preview · '+r.item.nativeCount+' unread on receipt')}}</span>
          <span v-if="r.unreadItem&&!r.item.listCaption" class="older-unread" :title="socialTimeHint(r.unreadItem)">
            <small class="crop">{{tr('未讀 · ','Unread · ')}}<SocialText :text="notificationText(r.unreadItem)||apps[r.item.source].name"/></small><b>{{r.unread>99?'99+':r.unread}}</b>
          </span>
        </span>
      </button>
      <button v-if="opens" class="social-peek" :title="tr('開啟原平台，對方可能看到已讀','Open in app. May mark as read.')" :aria-label="tr('開啟原平台 ','Open in app ')+r.item.title" @click="visit(r.item)"><ArrowUpRight/></button>
      </div>
    </div>
  </section>
  <Teleport to="body" v-if="packet&&!demo">
    <div v-if="alert" class="social-pop" role="status">
      <button class="social-jump" @click="open(alert.source,inboxId(alert))">
        <SocialAvatar :item="alert" :app="apps[alert.source]"/>
        <span class="social-copy"><strong><SocialText :text="label(alert)"/> <small v-if="repeats>1">× {{repeats}}</small></strong><span><SocialText :text="notificationText(alert)||''"/></span>
          <small v-if="alert.nativeCount>1&&linePreviewNote(alert)">{{linePreviewNote(alert)}}</small>
        </span>
      </button>
      <button class="icon" aria-label="關閉提示" @click="hide"><X/></button>
    </div>
    <div v-if="dueToast&&!active&&due.length" class="due-toast" role="status">
      <button @click="openReminders"><AlarmClock/>{{tr('有 '+due.length+' 段對話待回顧',due.length+' reminders due')}}<ChevronRight/></button>
      <button class="icon" :aria-label="tr('關閉提醒','Dismiss')" @click="dueToast=false"><X/></button>
    </div>
  </Teleport>
  <Teleport v-if="packet" to="#owner-social" :disabled="demo">
    <section ref="panel" class="mail-desk" :class="{'has-reader':!!threadHead||!!assist}" :aria-label="tr('社群收件匣','Social inbox')">
      <dialog class="saved-photo" ref="photoViewer" @close="photoKey=''" @click.self="photoViewer.close()">
        <button @click="photoViewer.close()"><X/>{{tr('關閉圖片','Close photo')}}</button>
        <img v-if="photoSource" :src="photoSource" :alt="tr('已保存的縮圖','Saved thumbnail')">
      </dialog>
      <DataManager v-if="managing&&!demo" ref="manager" :packet="packet" :meta="meta" :apps="nativeApps" @command="command" @back="emit('return-settings')"/>
      <div v-else-if="(!agreed&&!archives.length)||settings" class="desk-settings">
        <div class="desk-head">
          <button class="icon" :aria-label="tr('返回','Back')" @click="agreed?settings=false:emit('close')"><ChevronLeft/></button>
          <h2>{{agreed?tr('通知來源與狀態','Sources & status'):tr('社群收件匣','Social inbox')}}</h2>
          <button v-if="agreed" class="try-demo" @click="emit('demo')">{{tr('試用範例','Try demo')}}</button>
        </div>
        <div v-if="!agreed" class="social-consent">
          <h3>{{tr('把四個平台的來訊放在一起','Read four inboxes in one place')}}</h3>
          <p>{{socialNotice.does}}</p><p class="risk">{{socialNotice.risk}}</p><p>{{socialNotice.keeps}}</p>
          <p v-if="refusal" role="alert">{{refusal}}</p>
          <div><button class="agree" :disabled="deciding" @click="agree">{{tr('我了解風險，開啟','I understand, enable')}}</button><button class="try-demo" :disabled="deciding" @click="emit('demo')">{{tr('先用範例試試','Try demo')}}</button><button :disabled="deciding" @click="preferInbox(false);emit('close')">{{tr('先不要','Not now')}}</button></div>
        </div>
        <div v-else class="social-settings">
          <p v-if="packet.off.length===4" class="start-tip">{{tr('先開一個來源就好。啟動 LINE 桌面版並允許通知，即可先看預覽。其他三個平台請在官方視窗登入。','Start with one app. Run LINE on Windows and allow notifications for previews. Sign in through the official window for the other apps.')}}</p>
          <p v-else>{{tr('列表檢查成功表示 Hub 讀到了目前載入的清單，不保證訊息完整。關閉來源會清除該平台的 Hub 紀錄、提醒和頭像快取。','Checks cover the loaded inbox list. Previews can be incomplete. Turning off a source clears its Hub history, reminders and avatar cache.')}}</p>
          <SyncDetails v-if="!demo" :apps="nativeApps" :packet="packet" :online="online" :now="now"/>
          <label v-for="(app,id) in nativeApps" :key="id" class="source-row" :data-source="id">
            <span :class="['social-icon',id]"><component :is="app.icon"/></span>
            <span class="source-copy"><strong>{{app.name}}</strong>
              <small class="health-tag" :data-tone="health[id].tone">{{health[id].label}}</small>
              <small v-if="health[id].help&&!off(id)">{{health[id].help}}</small>
              <small v-if="!off(id)" class="source-times" :title="tr('最近一次嘗試 ','Last attempt ')+checkedTime(health[id].attempt)">
                <span>{{tr('列表成功 ','Last check ')}}{{checkedTime(health[id].success)}}</span>
                <span>{{tr('最近收件 ','Last received ')}}{{checkedTime(health[id].received)}}</span>
              </small>
            </span>
            <button v-if="health[id].code==='account'&&['instagram','messenger'].includes(id)" class="sign check-source" :disabled="!!packet.signing" @click.prevent="command(id==='instagram'?'recheck-ig':'recheck-messenger')">{{tr('重新核對','Recheck')}}</button>
            <button v-if="health[id].retry" class="sign check-source" :disabled="!!packet.signing" @click.prevent="command('retry:'+id)">{{tr('重試','Retry')}}</button>
            <span v-if="id!=='line'&&!off(id)" class="connection-actions">
              <button v-if="!signed(id)" type="button" class="sign resume-login" :disabled="!!packet.signing" @click.prevent="command('login:'+id)">{{packet.sources?.[id]==='signingIn'?tr('登入中…','Signing in…'):hasProfile(id)?tr('繼續登入','Resume sign-in'):tr('登入','Sign in')}}</button>
              <button v-if="hasProfile(id)" type="button" class="sign disconnect" :disabled="!!packet.signing" @click.prevent="disconnectSource(id)">{{tr('解除連接','Disconnect')}}</button>
            </span>
            <input type="checkbox" :aria-label="app.name" :checked="!off(id)" :disabled="!!packet.signing" @change="toggleSource(id,$event)">
          </label>
          <p v-if="!off('messenger')&&packet.messengerSync">{{tr('Messenger 背景同步使用列表預覽，內容可能不完整。在 Hub 開啟官方對話後，可另存本頁可核對的訊息。','Messenger syncs inbox previews, which may be incomplete. Open the official chat in Hub to save verifiable messages.')}}</p>
          <label v-if="autoIG&&!off('instagram')">
            <span class="social-icon instagram"><Instagram/></span>
            <span>{{tr('IG 私訊逐則同步','Individual Instagram messages')}}<small>{{igStatus}}</small>
              <small>{{tr('只讀收件匣已載入的來訊，近 24 小時的漏訊可補回部分內容。','Only messages already loaded in the inbox are used. Some missed messages from the last 24 hours may be recovered.')}}</small></span>
            <input type="checkbox" :aria-label="tr('IG 私訊逐則同步','Individual Instagram messages')" :checked="autoIG.enabled" @change="command(autoIG.enabled?'ig-sync-pause':'ig-sync-resume')">
          </label>
          <label v-if="autoLine&&!off('line')">
            <span class="social-icon line"><component :is="apps.line.icon"/></span>
            <span>{{tr('LINE 私訊逐則同步','Individual LINE messages')}}<small>{{lineStatus}}</small><small>{{signed('line')?tr('暫停會保留原紀錄。','Pausing keeps saved history.'):tr('非官方配對會占用一台裝置，也可能讓其他裝置登出。','Unofficial pairing uses a device slot and may sign out other devices.')}}</small></span>
            <button type="button" class="sign" :disabled="!!packet.signing" @click.prevent="command((signed('line')&&autoLine.state!=='login'?'logout:':'login:')+'line')">{{signing('line')?tr('配對中…','Pairing…'):signed('line')&&autoLine.state!=='login'?tr('解除配對','Unpair'):tr('配對','Pair')}}</button>
            <input type="checkbox" :aria-label="tr('LINE 私訊逐則同步','Individual LINE messages')" :checked="autoLine.enabled" @change="command(autoLine.enabled?'line-sync-pause':'line-sync-resume')">
          </label>
          <p>{{tr('「約」為推估時間。官方、商家和明確促銷通知會移到「已忽略」，可手動保留。靜音只關閉 Hub 的提示，不影響原平台和未讀數。','~ marks estimated times. Official, business and promotional alerts can be restored from Ignored. Muting silences Hub alerts without changing unread counts or platform settings.')}}</p>
          <label class="inbox-start"><Inbox/><span>{{tr('啟動時先打開社群收件匣','Start in the social inbox')}}</span><input type="checkbox" :checked="startInInbox" @change="preferInbox($event.target.checked)"></label>
        </div>
      </div>
      <div v-show="(agreed||archives.length)&&!settings&&!managing" class="mail-columns">
        <section class="inbox-column" :aria-label="tr('對話清單','Conversations')">
          <div class="desk-head">
            <button class="icon leave-inbox" :title="tr('回到原本的工作','Return to workspace')" :aria-label="tr('返回工作區','Back to workspace')" @click="emit('close')"><ChevronLeft/></button>
            <h2 class="inbox-brand"><span>NovaHub</span><small>{{tab==='drafts'?tr('回覆草稿','Reply drafts'):tr('社群收件匣','Social inbox')}}</small></h2>
            <button class="icon desk-catch" :title="tr('離開期間','Catch up')" @click="emit('daily','catch')"><DeskSunrise/></button>
            <button class="icon assist-list" :title="tr('選取通知，準備 AI 草稿','Select messages for an AI draft')" :aria-label="tr('整理來訊','Prepare a digest')" :disabled="ignoredView||!groups.length||searching&&!hits.some(h=>!h.caption&&!h.item.localEvent)" @click="startAssist('list')"><Sparkles/></button>
            <button v-if="!demo" class="icon" :aria-label="tr('通知來源','Sources')" :title="tr('通知來源','Sources')" @click="showSettings"><Settings2/></button>
          </div>
          <div v-if="starred?.length&&!query" class="d-favorites">
           <button v-for="m in starred" :key="inboxId(m)" @click="open('',inboxId(m),true,m.key)">{{m.title}} · {{apps[m.source]?.name}}</button>
          </div>
          <div class="source-search">
            <label class="inbox-search"><Search/><input ref="searchBox" v-model="query" type="search" :placeholder="tr('搜尋姓名或訊息','Search inbox')" :aria-label="tr('搜尋姓名或訊息','Search name or message')" autocomplete="off" maxlength="160" @keydown.enter="!$event.isComposing&&shiftHit($event.shiftKey?-1:1)" @keydown.esc="(query||scope)&&($event.preventDefault(),$event.stopPropagation(),clearQuery())"></label>
            <label class="platform-select">
              <select :aria-label="tr('篩選平台','Platform')" v-model="selected" @change="changeSource">
                <option value="">{{tr('所有平台','All apps')}}</option>
                <option v-for="(app,id) in filters" :key="id" :value="id">{{app.name}}{{counts[id]?' · '+counts[id]:''}}</option>
              </select><ChevronDown/>
            </label>
          </div>
          <div v-if="searching||scope" class="search-options">
            <button v-if="scope" class="scope-tag" :title="tr('取消對話篩選','Clear chat filter')" @click="scope=''"><span class="crop">{{scopeName||tr('這段對話','This chat')}}</span><X/></button>
            <small role="status" v-if="searching">{{hits.length}} {{tr('筆符合',hits.length===1?'match':'matches')}}</small>
            <select v-if="searching&&!ignoredView&&tab!=='unread'" v-model="direction" :aria-label="tr('訊息方向','Message direction')">
              <option value="">{{tr('全部訊息','All messages')}}</option><option value="sent">{{tr('我傳的','Sent')}}</option>
              <option value="received">{{tr('收到的','Received')}}</option>
            </select>
            <select v-if="searching" v-model="days" :aria-label="tr('搜尋日期','Search dates')">
              <option :value="0">{{tr('不限日期','Any date')}}</option><option :value="1">{{tr('今天','Today')}}</option>
              <option :value="7">{{tr('近 7 天','Last 7 days')}}</option><option :value="30">{{tr('近 30 天','Last 30 days')}}</option>
            </select>
          </div>
          <div class="inbox-tools">
            <nav :aria-label="tr('收件匣分類','Filters')">
              <button v-for="(label,key) in labels" :key="key" :aria-pressed="tab===key" @click="setTab(key)">{{label}}<b v-if="key==='unread'&&unreadCount">{{unreadCount>99?'99+':unreadCount}}</b><b v-if="key==='later'&&laterCount" :class="{due:due.length}">{{laterCount}}</b></button>
            </nav>
          </div>
          <div v-if="pendingCount||tab==='held'" class="social-state ig-recheck" role="status">
            <span>{{tr(pendingCount+' 段對話待核對傳送結果',pendingCount+' chats with unconfirmed sends')}}</span>
            <button :aria-pressed="tab==='held'" @click="clearQuery();setTab(tab==='held'?'all':'held')">{{tab==='held'?tr('顯示全部','Show all'):tr('查看待核對','Review')}}</button>
          </div>
          <div v-if="!off('messenger')&&packet.sources?.messenger==='account'&&(selected==='messenger'||!selected)" class="social-state ig-recheck" role="status">
            <span>{{tr('Messenger 帳號不符，已暫停同步。','Messenger account mismatch. Sync paused.')}}</span>
            <button :disabled="!!packet.signing" @click="command('recheck-messenger')">{{tr('重新核對','Recheck')}}</button>
          </div>
          <div v-if="opened" class="social-state" role="status">{{opened}}</div>
          <div v-if="states[packet.state]" class="social-state ig-recheck" role="status"><span>{{states[packet.state]}}</span>
            <button v-if="packet.state==='denied'" @click="command('windows')">{{tr('允許讀取通知','Enable access')}}</button></div>
          <div v-if="packet.historyError" class="social-state" role="alert">{{tr('加密紀錄讀寫失敗，重開後部分通知可能無法還原。','Encrypted history failed. Some previews may not survive restart.')}}</div>
          <div v-if="!off('instagram')&&packet.sources?.instagram==='account'&&(selected==='instagram'||!selected)" class="social-state ig-recheck" role="status">
            <span>{{tr('IG 帳號不符，已暫停同步。','Instagram account mismatch. Sync paused.')}}</span>
            <button @click="command('recheck-ig')">{{tr('重新核對','Recheck')}}</button>
          </div>
          <button v-if="!demo" class="sync-strip" @click="showSettings">
            <span class="health-tag" :data-tone="summaryState.tone">{{summaryState.label}}</span>
            <span class="sync-go">{{tr('來源狀態','Sources')}}<ChevronRight/></span>
          </button>
          <div v-else class="demo-tip">{{tr('試著幫咖啡邀約設提醒，或挑兩則訊息整理行程。','Remind yourself about coffee or select two messages to plan the ride.')}}</div>
          <button class="due-block" v-if="due.length&&tab!=='later'" @click="openReminders"><AlarmClock/>{{tr(due.length+' 段對話到了提醒時間',due.length+' due for review')}}<ChevronRight/></button>
          <div ref="scrollList" class="inbox-list" :aria-label="tr('通知對話','Inbox threads')">
            <div v-if="!groups.length" class="inbox-empty" role="status"><Inbox/>
              <strong>{{query.trim()?tr('找不到符合的通知','No matches'):off(selected)?tr('此平台已暫停','Source paused'):ignoredView?tr('沒有已忽略的通知','No ignored alerts'):tab==='unread'?tr('未讀都看完了','All caught up'):tab==='later'?tr('尚未設定提醒','No reminders set'):tab==='drafts'?tr('沒有回覆草稿','No reply drafts'):tr('還沒有收到通知','No notifications yet')}}</strong>
              <button v-if="query.trim()" @click="query='';searchBox?.focus()">{{tr('清除搜尋','Clear search')}}</button>
              <button v-else-if="tab!=='all'" @click="setTab('all')">{{tr('查看全部','View all')}}</button>
            </div>
            <div v-for="g in shownGroups" :key="g.hit||g.id" class="inbox-entry" :class="{unseen:g.unread>0,chosen:(g.hit?target===g.hit:thread===g.id)&&!assist}">
              <button class="conversation-row social-row" :disabled="ignoredView" :aria-current="(g.hit?target===g.hit:thread===g.id)&&!assist?'true':null"
                :aria-label="apps[g.item.source].name+'，'+g.item.title+'，'+(drafted.has(g.id)?tr('有草稿，','Draft, '):'')+g.unread+tr(' 則未讀，',' unread, ')+summary(g.item)"
                @click="g.hit?chooseHit(g):preview(g.item)">
                <SocialAvatar :item="g.item" :app="apps[g.item.source]" @settled="reportImages"/>
                <span class="conversation-copy">
                  <span class="conversation-heading"><strong class="crop"><InboxMatch :text="g.item.title||apps[g.item.source].name" :query="query"/></strong>
                    <span v-if="!ignoredView&&sendHolds.has(g.id)" class="draft-flag pending">{{tr('待核對','Check send')}}</span>
                    <span v-else-if="!ignoredView&&drafted.has(g.id)" class="draft-flag">{{tr('草稿','Draft')}}</span>
                    <Pin v-if="g.item.pinned"/><BellOff v-if="g.item.muted"/><AlarmClock v-if="g.item.remindAt" :class="{due:g.item.remindAt<=now.getTime()}"/>
                    <time :title="hintFor(g.item)">{{g.hit?resultTime(g):tab==='later'?stamp(g.item.remindAt):localizedStamp(g.stamp)}}</time></span>
                  <span class="conversation-snippet">
                    <span class="crop"><span v-if="ignoredView" class="reason">{{reasons[g.item.ignored]}} · </span><span v-if="g.item.igPending">{{tr('待確認','Unverified')}} · </span><span v-if="g.caption" class="caption-note">{{tr('列表 · ','List · ')}}</span><span v-if="g.item.mine" class="caption-note">{{tr('我','Me')}} · </span><span v-if="g.quoteHit">{{tr('引用','Quote')}} · </span><InboxMatch :text="g.quoteHit?g.item.quote:summary(g.item)" :query="query" snippet/></span>
                    <b v-if="g.unread" :class="{earlier:!g.item.unread||!!g.item.listCaption}" :title="tr(g.unread+' 則 Hub 未讀',g.unread+' unread in Hub')">{{g.item.unread&&!g.item.listCaption?'':tr('先前 ','Older ')}}{{g.unread>99?'99+':g.unread}}</b>
                  </span>
                </span>
              </button>
              <button v-if="ignoredView" class="social-rule" :title="actionTitle(g.item)" :aria-label="actionTitle(g.item)" @click="setRule(g.item)"><Undo2/>{{tr("保留","Keep")}}</button>
            </div>
            <button class="more-hits" v-if="searching&&hitLimit<hits.length" @click="hitLimit+=50">{{tr('顯示更多結果','Show more results')}}</button>
          </div>
          <div class="inbox-bottom">
            <button :disabled="!['all','unread'].includes(tab)||!unreadCount||!!query.trim()" :title="readLabel" @click="markList"><CheckCheck/>{{tr('全部標為已讀','Mark all read')}}</button>
            <button v-if="drafted.size||tab==='drafts'" class="draft-filter" :aria-pressed="tab==='drafts'" @click="setTab(tab==='drafts'?'all':'drafts')"><CornerUpLeft/>{{tr('草稿','Drafts')}} {{drafted.size}}</button>
            <button v-if="archiveSites.length" class="import-history" @click="emit('archive',archiveSites.includes(selected)?selected:'')">{{tr('匯入','Import')}}</button>
            <button v-if="!demo" @click="emit('tasks')"><ListChecks/>{{tr('待處理','Tasks')}} <b v-if="tasks">{{tasks}}</b><ChevronRight/></button>
            <button v-else class="demo-assist" :disabled="ignoredView||!groups.length||searching&&!hits.some(h=>!h.caption&&!h.item.localEvent)" @click="startAssist('list')"><Sparkles/>{{tr('挑選來訊','Select messages')}}</button>
          </div>
        </section>
        <section class="reader-column" :aria-label="tr('來訊預覽','Message preview')">
          <template v-if="assist&&active">
            <SocialAssist v-show="!proposed" :key="assist" :demo="demo" :items="assistItems" :thread="assist==='thread'" :english="english" :can-prepare="!demo&&!!(destinations.length||providers.length)" @close="endAssist" @prepare="confirmDraft"/>
            <form v-if="proposed" class="transfer" @submit.prevent="placeDraft">
              <h2>{{tr('選擇 AI','Choose an agent')}}</h2>
              <p v-if="!provider">{{tr('只會填入指定的空白輸入框。送出後，AI 服務會收到草稿，Hub 也會留下聊天紀錄。','Only an empty composer can receive a draft. Sending it later shares it with that AI provider and adds it to Hub history.')}}</p>
              <label>{{tr('選擇目的地','Choose a destination')}}<select required v-model="destination" :disabled="thinking" @change="transferError=''">
                <option disabled value="">{{tr('選擇未分享且未開工具的單一 AI 對話','Private chat with one agent and no Hub tools')}}</option>
                <option v-for="p in providers" :key="p.instance" :value="'provider/'+p.instance">{{p.name}} · {{p.sample?tr('離線範例','Offline sample'):tr('已安裝的擴充','Installed extension')}}</option>
                <option v-for="t in destinations" :key="t.room" :value="t.room">{{t.name}} · {{t.agent}}</option>
              </select></label>
              <pre>{{proposed}}</pre>
              <template v-if="provider">
                <p>{{tr('下方按鈕會把以上完整提問交給選定的擴充。擴充可連網，不會收到其他對話或聯絡人清單。','The selected extension can use the network. It receives the prompt above without other chats or contacts.')}}</p>
                <button v-if="!suggestion" type="button" class="primary ask-provider" :disabled="thinking||proposed.length>4000" @click="suggest">{{thinking?tr('等待回覆…','Waiting…'):tr('確認交給 ','Share with ')+provider.name}}</button>
                <label v-else>{{tr('回覆建議 · 請自行檢查','Suggested reply · Review before use')}}<textarea v-model="suggestion" class="suggestion" rows="5"></textarea></label>
              </template>
              <p role="alert" v-if="transferError">{{transferError}}</p>
              <div><button type="button" @click="proposed=''">{{tr('返回編輯','Back to draft')}}</button>
                <button v-if="provider" type="button" class="primary use-suggestion" :disabled="!suggestion.trim()||suggestion.length>2000" @click="placeSuggestion">{{tr('放回原對話草稿','Use in original draft')}}</button>
                <button v-else type="submit" class="primary" :disabled="!transferTarget">{{tr('只填入草稿','Fill draft only')}}</button></div>
            </form>
          </template>
          <template v-else-if="threadHead">
            <div class="reader-heading" tabindex="-1">
              <button class="icon return-list" :aria-label="tr('返回收件匣','Back to inbox')" @click="back"><ChevronLeft/></button>
              <SocialAvatar :item="threadHead" :app="apps[threadHead.source]"/>
              <div class="heading-text">
                <h2 class="crop"><SocialText :text="threadHead.title||apps[threadHead.source].name"/></h2>
                <small>{{apps[threadHead.source].name}} · {{current.length}} {{threadHead.archivedWeb?tr('則訊息','messages'):tr('則通知',current.length===1?'notification':'notifications')}}<template v-if="!demo"> · {{receiptKind(threadHead)}}</template></small>
              </div>
              <button v-if="threadHead.archivedWeb" class="external-link" @click="visit(threadHead)">{{tr('開啟網站','Open site')}}<ArrowUpRight/></button>
              <button v-else-if="opens" class="external-link" :aria-label="tr('開啟 ','Open ')+apps[threadHead.source].name+tr('，對方可能看到已讀','. May mark as read.')" :title="tr('開啟原平台，對方可能看到已讀','Open in the app. May mark as read.')" @click="visit(threadHead)">{{threadHead.source==='instagram'?tr('用瀏覽器開啟','Open in browser'):tr('開啟','Open')}}<span v-if="threadHead.source!=='instagram'">{{apps[threadHead.source].name}}</span><ArrowUpRight/></button>
              <button class="icon search-chat" :aria-label="tr('搜尋這段對話','Search this chat')" :title="tr('搜尋這段對話','Search this chat')" @click="searchThread"><Search/></button>
              <button v-if="!threadHead.archivedWeb" class="icon more-actions" :aria-expanded="extra" :aria-label="tr('更多動作','More actions')" @click="extra=!extra;remindCard=editIdentity=false"><Ellipsis/></button>
            </div>
            <div v-if="searching&&activeHit&&thread===activeHit.id" class="hit-nav">
              <span class="crop">{{query}}</span><small aria-live="polite">{{hitIndex+1}} / {{hits.length}}</small>
              <button class="icon" :aria-label="tr('上一筆','Previous match')" @click="shiftHit(-1)"><ArrowUp/></button>
              <button class="icon" :aria-label="tr('下一筆','Next match')" @click="shiftHit(1)"><ArrowDown/></button>
              <button class="icon" :aria-label="tr('結束搜尋','Close search')" @click="clearQuery"><X/></button>
            </div>
            <button v-if="!demo&&!threadHead.archivedWeb&&health[threadHead.source].tone==='warn'" class="stale-preview" @click="showSettings">{{health[threadHead.source].label}} · {{tr('先前的預覽可能已過期','Saved previews may be out of date')}}<ChevronRight/></button>
            <div v-if="threadHead.archivedWeb" class="thread-tools">
              <button class="card-link" @click="emit('people',thread)">{{tr('連結到聯絡人','Link to a contact')}}</button>
              <button @click="emit('archive',threadHead.source)">{{tr('管理匯入紀錄','Manage imports')}}</button>
            </div>
            <div v-else class="thread-tools">
              <button :disabled="!current.some(x=>x.unread)" @click="markThread"><CheckCheck/>{{tr('標為已讀','Mark read')}}</button>
              <button :class="{on:threadHead.pinned}" :aria-pressed="!!threadHead.pinned" @click="command('pin:'+threadHead.key)"><PinOff v-if="threadHead.pinned"/><Pin v-else/>{{threadHead.pinned?tr('取消釘選','Unpin'):tr('釘選','Pin')}}</button>
              <button :class="{on:!!threadHead.remindAt}" :aria-expanded="remindCard" @click="editReminder"><AlarmClock/>{{tr('提醒','Remind')}}</button>
              <button :class="{on:threadHead.muted}" :aria-pressed="!!threadHead.muted" @click="command('mute:'+threadHead.key)"><BellRing v-if="threadHead.muted"/><BellOff v-else/>{{threadHead.muted?tr('取消靜音','Unmute'):tr('靜音','Mute')}}</button>
            </div>
            <div v-if="extra" class="secondary-tools">
              <button v-if="!demo&&threadHead.direct&&threadHead.conversation" class="card-link" @click="emit('people',thread)">{{tr('連結到聯絡人','Link to a contact')}}</button>
              <button v-if="threadHead.igLabel" @click="editIdentity=true;extra=false">{{tr('編輯 IG 名稱或群組','Edit Instagram label or group')}}</button>
              <button v-if="!threadHead.archivedWeb" :title="actionTitle(threadHead)" @click="setRule(threadHead);extra=false"><Undo2 v-if="threadHead.explicitKeep"/><EyeOff v-else/>{{threadHead.explicitKeep?tr('恢復自動','Restore automatic filtering'):threadHead.forThread?tr('忽略對話','Ignore thread'):tr('忽略通知','Ignore notification')}}</button>
            </div>
            <div v-if="threadHead.remindAt&&!remindCard" class="reminder-banner" :class="{due:threadHead.remindAt<=now.getTime()}">
              <AlarmClock/>{{threadHead.remindAt<=now.getTime()?tr('提醒時間已到','Reminder due'):tr('提醒我','Remind me')}} · {{stamp(threadHead.remindAt)}}
              <button @click="remind(0)">{{tr('完成','Done')}}</button>
            </div>
            <form v-if="remindCard" class="reminder-form" @submit.prevent="remind(Date.parse(reminderTime))">
              <div><button type="button" @click="remind(Date.now()+15*60000)">{{tr('15 分鐘後','In 15 min')}}</button>
                <button type="button" @click="remind(Date.now()+3600000)">{{tr('1 小時後','In 1 hour')}}</button>
                <button type="button" @click="remind(new Date().setHours(33,0,0,0))">{{tr('明早 9 點','Tomorrow 9 am')}}</button></div>
              <div><input type="datetime-local" v-model="reminderTime" required :aria-label="tr('本機時間','Local time')"><button type="submit" class="primary">{{tr('設定提醒','Set reminder')}}</button>
                <button type="button" v-if="threadHead.remindAt" @click="remind(0)">{{tr('移除','Remove')}}</button></div>
              <small>{{tr('在 Hub 內提醒。逾時未開啟時，下次回來仍可查看。','Reminders appear in Hub. Overdue items stay in Later until dismissed.')}}</small>
              <p v-if="reminderError" role="alert">{{reminderError}}</p>
            </form>
            <form v-if="editIdentity&&threadHead.igLabel" class="ig-identity" @submit.prevent="saveIdentity();editIdentity=false">
              <label>{{tr('本機暱稱','Local nickname')}}<input v-model="nickname" maxlength="24" autocomplete="off" :placeholder="tr('留空使用自動名稱','Blank uses original name')"></label>
              <div><button type="submit" :disabled="!edited">{{tr('儲存','Save')}}</button><button type="button" @click="editIdentity=false">{{tr('取消','Cancel')}}</button></div>
              <label><input type="checkbox" v-model="asGroup">{{tr('群組，不列入最近來訊','Group, hide from recent senders')}}</label>
            </form>
          <div class="social-list" ref="reader" :key="thread" tabindex="0" :aria-label="tr('已保留的來訊','Saved messages')" @scroll.passive="scrollState">
            <div v-if="listCaption&&!listCaption.mine" class="current-line" :class="{located:activeHit?.caption&&activeHit.id===thread}"><small>{{tr('LINE 最新列表預覽 · 發話者未確認','Latest LINE preview · Sender unconfirmed')}}</small><InboxMatch :text="listCaption.text" :query="query"/></div>
            <div v-if="lineKey" class="line-peek">
              <div class="peek-head">
                <strong>{{autoLine?.enabled?tr('LINE 私訊 · 自動同步','LINE · Auto sync'):tr('LINE 近期來訊','Recent LINE messages')}}</strong>
                <button v-if="peek" @click="clearPeek">{{peek.pending?tr('取消','Cancel'):tr('收起','Hide')}}</button>
                <template v-else>
                  <button @click="recentLine($event)">{{tr('查看來訊','Check messages')}}</button>
                  <button class="two-sided" :title="tr('最近一頁雙向文字，離開即清除','One page of both sides, cleared on exit')" @click="recentLine($event,true)">{{tr('雙向對話','Both sides')}}</button>
                </template>
              </div>
              <small v-if="!peek&&autoLine?.enabled">{{english?'Automatic previews without read receipts.':linePreviewNote(threadHead)||'新來訊和你在 LINE 的回覆會自動列在下方，不送已讀。'}}</small>
              <small v-else-if="!peek">{{tr('只查看最近一頁的 5 則來訊，離開即清除，不送已讀。','Check up to five recent messages without a read receipt. Cleared on leaving.')}}</small>
              <small v-else-if="peek.pending" role="status">{{tr('正在核對聯絡人與近期來訊…','Checking the contact and recent previews…')}}</small>
              <small v-else-if="peek.error" role="alert">{{peek.error}}</small>
              <template v-else>
                <small v-if="!peek.messages.length">{{tr('最近一頁沒有可讀取的對方文字訊息。','No incoming text was found.')}}</small>
                <small v-if="peek.partial">{{tr('部分訊息非文字或無法讀取，以下內容可能不完整。','Some messages could not be shown.')}}</small>
                <small v-if="peek.both">{{tr('最近一頁 · 離開或切換視窗就清除','Latest page · Cleared on leaving or switching windows')}}</small>
                <div :class="{'line-dialog':peek.both}">
                  <div v-for="(message,i) in peek.messages" :key="i" class="peek-entry" :class="{mine:message.Who==='me'}">
                    <time>{{peek.both?(message.Who==='me'?tr('我','Me'):threadHead.title)+' · ':''}}{{precise(message.At)}}</time><SocialText :text="message.Text"/>
                  </div>
                </div>
              </template>
            </div>
            <template v-for="row in timeline" :key="row.item.key">
            <div v-if="row.heading" class="social-day" role="heading" aria-level="3">{{localHeading(row)}}</div>
            <div v-if="row.item.key===unreadKey" class="unread-divider">{{tr('以下有未讀來訊','Unread messages below')}}</div>
            <article class="inbox-message" :data-receipt="row.item.key" :class="{outgoing:row.item.mine,fresh:row.item.unread,located:!activeHit?.caption&&target===row.item.key}">
              <time :title="hintFor(row.item)">{{localizedStamp(row.clock)}}</time>
              <div>
                <blockquote v-if="row.item.quote||row.item.replyTo"><button v-if="row.item.replyTo" class="jump-quote" @click="jumpToQuote(row.item)"><InboxMatch :text="row.item.quote||tr('查看引用原文','Original message')" :query="query"/><ArrowUp/></button><InboxMatch v-else :text="row.item.quote" :query="query"/></blockquote>
                <button class="show-photo" v-if="row.item.image" @click="showPhoto(row.item)"><img :src="row.item.image" :alt="tr('訊息圖片','Message photo')"></button>
                <InboxMatch v-if="!row.item.image||row.item.preview" :text="summary(row.item)" :query="query"/>
                <small v-if="row.item.excerpt">{{tr('摘錄時間','Time saved')}}</small>
                <small v-if="row.item.delivery">{{deliveryLabel(row.item.delivery,english)}}</small>
                <small v-if="linePreviewNote(row.item)">{{english?'LINE preview':linePreviewNote(row.item)}}</small>
                <small v-else-if="!instagramCount(row.item)&&row.item.listOnly">{{tr('收件列表預覽 · 原平台已讀','Inbox preview · Read on platform')}}</small>
                <small v-else-if="!instagramCount(row.item)&&row.item.nativeCount>1&&!row.item.lineSync">{{tr('收件時有 '+row.item.nativeCount+' 則未讀',row.item.nativeCount+' unread on receipt')}}</small>
              </div>
              <button class="icon desk-bookmark" :title="tr('收藏、分享或稍後處理','Save, share or follow up')" @click="emit('save-card',row.item)"><DeskBookmark/></button>
              <button v-if="row.item.archivedWeb" class="icon use-excerpt" :aria-label="tr('交給 Agent','Review with agent')" @click="emit('excerpt',{site:row.item.source,title:label(row.item),selection:row.item.preview,mine:row.item.mine,thread:row.item.conversation})"><Sparkles/></button>
              <button v-if="!row.item.localEvent&&(demo||row.item.replySlot)" class="icon reply-to" :class="{written:replies.has(row.item)}" :title="replies.has(row.item)?tr('繼續寫草稿','Resume draft'):tr('回覆這則來訊','Draft a reply to this message')" :aria-label="replies.has(row.item)?tr('繼續寫草稿','Resume draft'):tr('回覆這則來訊','Draft a reply to this message')" @click="writeReply(row.item)"><CornerUpLeft/></button>
              <button v-if="row.item.unread" class="icon" :aria-label="tr('只在 Hub 將這一則標為已讀','Mark this message read in Hub')" :title="tr('只在 Hub 標為已讀','Mark read in Hub')" @click="command('read:'+row.item.key)"><Check/></button>
            </article>
            <button v-if="row.updates" class="ig-updates" type="button" :aria-expanded="expanded.has(row.updates.id)"
                    @click="toggleUpdates(row.updates.id)">
              <ChevronRight/>{{expanded.has(row.updates.id)?tr('收合','Hide'):tr('展開','Show')}} {{row.updates.older}} {{tr('次數量更新','previous updates')}}
              <small v-if="row.updates.unread">· {{row.updates.unread}} {{tr('筆未讀','unread')}}</small>
            </button>
            </template>
          </div>
            <div v-if="away||arrivals" class="reader-jumps">
              <button v-if="unreadKey" @click="locateUnread">{{tr('第一則未讀','First unread')}}</button>
              <button class="jump-recent" @click="latest"><ArrowDownToLine/>{{arrivals?tr(arrivals+' 則新來訊',arrivals+' new'):tr('回到最新','Latest')}}</button>
            </div>
            <ReplyComposer v-if="active&&!settings&&!managing&&(demo||replyingTo?.replySlot)"
              :key="replyingTo.replySlot||replyingTo.key" ref="composer" :book="replies" :demo="demo"
              :item="replyingTo" :held="holdOf(replyingTo)" @held="heldItem&&writeReply(heldItem)" :app="apps[replyingTo.source].name" :quote="summary(replyingTo)"
              :older="replyingTo.key!==threadHead.key" :can-review="canReview" :bar="replyBar"
              @assist="startAssist('thread')" @locate="reveal(replyingTo.key)" @latest="writeReply(threadHead)"/>
            <div v-else class="reader-bottom">
              <span><ShieldCheck/>{{tr('只在 Hub 預覽，不會傳送已讀','Local preview · No read receipt')}}</span>
              <button @click="startAssist('thread')"><Sparkles/>{{tr('整理或擬回覆','Summarize or draft')}}</button>
            </div>
          </template>
          <div class="quiet-start" v-else>
            <div>
              <div class="stack-mark"><MessagesSquare/><span v-if="unreadCount">{{unreadCount}}</span></div>
              <h2>{{tab==='drafts'?tr('回覆草稿','Reply drafts'):ignoredView?tr('已忽略的來訊','Ignored notifications'):tab==='later'?tr('留給稍後的對話','Follow up later'):unreadCount?tr('有 '+unreadCount+' 則未讀訊息',unreadCount+' unread messages'):tr('沒有未讀訊息','All caught up')}}</h2>
              <p v-if="demo&&!ignoredView">{{tr('試著替咖啡邀約設提醒，再從「挑選來訊」選兩則整理週末行程。','Try setting a reminder for the café invite, then select two messages to plan the ride.')}}</p>
              <p v-else>{{ignoredView?tr('按下保留，將通知移回收件匣。','Select Keep to return a notification to the inbox.'):tr('選一段對話，在這裡看來訊。只有開啟原平台時，對方才可能看到已讀。','Select a conversation to read it here. Opening the original app may send a read receipt.')}}</p>
              <button v-if="groups.length&&!ignoredView" class="first-thread" @click="preview((groups.find(g=>g.unread)||groups[0]).item)">{{groups.some(g=>g.unread)?tr('查看未讀','Preview first unread'):tr('查看來訊','View messages')}}<ChevronRight/></button>
            </div>
          </div>
        </section>
      </div>
    </section>
  </Teleport>
</template>
<style>
#owner-social{position:fixed;inset:0 0 0 var(--rail-width,60px);z-index:8;background:var(--paper);color:var(--ink)}
.owner-rail .rail-social .rail-dot{top:auto;bottom:3px;right:3px}
.jump-quote{display:flex;align-items:center;gap:6px;max-width:100%;color:inherit;text-align:left;overflow-wrap:anywhere}
.jump-quote svg{height:14px;width:14px;flex:none}
.reader-column .use-excerpt{color:var(--muted);align-self:center;flex:none;width:30px;height:30px}
.inbox-bottom{flex-wrap:wrap}
.social-draft-note{padding:7px 12px;color:var(--muted);font-size:12px}
.social-draft-note button{color:var(--blue)}
</style>
<style scoped>
.inbox-tools,.inbox-tools nav,.inbox-entry,.social-row,.social-pop,.social-jump,.social-settings label,.thread-tools,.inbox-bottom{display:flex;align-items:center}
.social-list,.social-settings{display:block}
.social-state{padding:10px 15px;font-size:13px}
.mail-desk,.mail-columns{width:100%;height:100%;overflow:hidden}
.mail-desk{--shade:color-mix(in srgb,var(--side) 72%,var(--paper));--space:clamp(14px,2.4vw,32px);background:var(--paper)}
.demo-screen .mail-desk :deep(.sender.instagram){background:#fce1be;color:#743006}
.demo-screen .mail-desk :deep(.sender.line){background:#d9f4e7;color:#165544}
.demo-screen .mail-desk :deep(.sender.messenger){background:#d9ebff;color:#304579}
.demo-screen .mail-desk :deep(.sender.threads){background:#e5d8ff;color:#3b3476}
.mail-columns{display:grid;grid-template-columns:clamp(346px,33vw,448px) minmax(0,1fr)}
.inbox-column,.reader-column,.desk-settings{display:flex;flex-direction:column;min-width:0;min-height:0;height:100%;overflow:hidden}
.desk-settings{max-width:730px;margin:auto;padding:10px 0 18px}
.inbox-column{border-right:1px solid var(--line)}
.desk-head,.reader-heading,.source-search,.reader-bottom,.secondary-tools,.reminder-banner,.reminder-form div,.transfer>div,.due-block{display:flex;align-items:center;gap:9px;flex:none}
.desk-head{padding:16px 16px 11px}
.desk-head h2{font-size:19px;font-weight:680;flex:1;letter-spacing:.01em}
.desk-head .icon,.reader-heading .icon,.inbox-message .icon,.due-toast .icon{flex:none;width:31px;height:31px;display:inline-grid;place-items:center;color:var(--muted);background:none}
.desk-head .icon:hover,.reader-heading .icon:hover,.inbox-message .icon:hover,.due-toast .icon:hover{background:var(--hover);color:var(--ink)}
.desk-head .inbox-brand{display:flex;align-items:center;gap:11px}
.inbox-brand span{font:730 21px/1.2 "Segoe UI Variable Display","Segoe UI",sans-serif;letter-spacing:-.85px}
.inbox-brand small{font-size:12px;font-weight:550;border-left:1px solid var(--line);color:var(--muted);padding-left:10px;letter-spacing:.02em}
.inbox-column .desk-head{padding-block:18px 14px}
.inbox-column .conversation-row .sender{box-shadow:0 1px 4px #18204212}
.inbox-column .inbox-entry.chosen{box-shadow:inset 3px 0 var(--blue)}
.desk-head .assist-list,.thread-tools .on{color:var(--blue)}
.current-line{display:grid;gap:4px;border-left:3px solid var(--desk-ink);padding:8px 13px;margin:5px 0 14px;background:var(--input);border-radius:0 11px 11px 0;overflow-wrap:anywhere}
.current-line small{font-size:12px;color:var(--muted)}
.reader-heading{padding:17px var(--space) 10px;gap:13px;outline:none}
.reader-heading h2{font-size:17px}
.reader-column{background:var(--shade)}
.reader-heading,.thread-tools,.reader-bottom{background:var(--paper)}
.reader-bottom{justify-content:space-between;gap:10px;flex-wrap:wrap;min-height:56px;border-top:1px solid var(--line);padding:10px var(--space)}
.reader-bottom span{display:flex;align-items:center;gap:6px;font-size:12px;color:var(--muted)}
.reader-bottom button,.first-thread,.reminder-form button,.secondary-tools button,.transfer button,.language-switch,.reminder-banner button{padding:7px 12px;border-radius:9px;font-weight:600;color:var(--blue);background:var(--light);font-size:13px}
.reader-bottom button:hover,.first-thread:hover,.secondary-tools button:hover,.reminder-form button:hover{filter:brightness(.96)}
.reader-bottom svg,.first-thread svg,.secondary-tools svg,.reminder-banner svg,.due-block svg{width:16px;height:16px}
.reader-column .thread-tools{padding:0 var(--space) 10px;gap:10px;flex-wrap:wrap}
.reader-column .thread-tools button:last-child{margin-left:0}
.source-search{padding:0 16px 6px}
.source-search .inbox-search{flex:1;width:auto;min-width:0}
.source-search .platform-select select{max-width:122px;background:var(--input);padding:8px 23px 8px 10px;border-radius:10px}
.inbox-column .inbox-tools{padding:0 17px}
.inbox-column .inbox-tools nav{width:100%;gap:10px;justify-content:space-between}
.inbox-column .inbox-tools nav button{font-size:13px;white-space:nowrap}
.inbox-column .inbox-entry.chosen{background:var(--light)}
.inbox-column .conversation-row{gap:13px;padding:12px 11px}
.inbox-column .conversation-heading{gap:6px}
.conversation-heading svg{width:13px;height:13px;color:var(--muted)}
.inbox-column .inbox-entry+.inbox-entry::before{left:68px}
.inbox-column .inbox-entry.chosen::before,.inbox-column .inbox-entry.chosen+.inbox-entry::before{display:none}
.inbox-column .inbox-bottom{min-height:57px;padding:8px 12px}
.inbox-column .inbox-bottom button:first-child{color:var(--muted)}
.inbox-column .inbox-list{padding:8px}
.inbox-column .due,.reader-column .due{color:var(--warning)}
.due-block,.reminder-banner{padding:9px 16px;font-size:13px;color:var(--blue);background:var(--light);border-radius:0}
.due-block{justify-content:flex-start}.due-block svg:last-child,.reminder-banner button{margin-left:auto}
.reminder-form,.secondary-tools{flex:none;padding:11px var(--space);background:var(--paper);border-bottom:1px solid var(--line);font-size:13px;flex-wrap:wrap}
.reminder-form div{flex-wrap:wrap;margin-bottom:9px;gap:6px}
.reminder-form input,.transfer select{font:inherit;max-width:100%;color:var(--ink);background:var(--input);border:1px solid var(--border);padding:7px 10px;border-radius:8px}
.reminder-form small{color:var(--muted);font-size:12px}
.reminder-form .primary,.transfer .primary,.quiet-start .first-thread{background:var(--action);color:white}
.transfer{padding:var(--space);max-width:740px;margin:0 auto;min-width:0;width:100%;overflow:auto}
.transfer h2{font-size:18px}.transfer p{margin:14px 0;color:var(--muted);font-size:14px}.transfer [role=alert],.reminder-form [role=alert]{color:var(--alert)}
.transfer select{display:block;width:100%;margin-top:8px}
.transfer pre{white-space:pre-wrap;overflow-wrap:anywhere;max-height:45vh;overflow:auto;background:var(--paper);font:inherit;font-size:14px;padding:18px;border:1px solid var(--line);border-radius:12px}
.transfer>div{justify-content:flex-end}
.quiet-start{display:grid;place-items:center;text-align:center;height:100%;overflow:auto;padding:var(--space)}
.quiet-start>div{max-width:350px}.quiet-start h2{font-size:21px;margin:18px 0 9px}
.quiet-start p{font-size:14px;line-height:1.7;color:var(--muted);margin:0 auto 18px}
.stack-mark{margin:auto;width:68px;height:68px;position:relative;display:grid;place-items:center;color:var(--blue);border-radius:22px;background:var(--light)}
.stack-mark svg{width:34px;height:34px;stroke-width:1.55}
.stack-mark span{position:absolute;top:-5px;right:-7px;padding:0 6px;min-width:23px;border-radius:12px;font:600 12px/23px "Segoe UI",sans-serif;background:var(--action);color:white;box-shadow:0 0 0 3px var(--shade)}
.reader-column .social-list{padding:6px var(--space) 22px}
.reader-column .social-day{background:var(--shade);top:-7px;max-width:820px;margin:auto}
.reader-column .inbox-message{max-width:820px;margin:4px auto;padding:12px 14px;border-radius:11px;background:var(--paper)}
.reader-column .inbox-message.fresh{background:var(--paper);box-shadow:inset 3px 0 var(--blue)}
.reader-column .line-peek,.reader-column .ig-identity{max-width:820px;margin:10px auto;width:100%}
.reader-column .ig-identity{width:calc(100% - 32px)}
.due-toast{position:fixed;z-index:11;right:18px;bottom:18px;display:flex;padding:7px 10px;gap:12px;align-items:center;max-width:calc(100vw - 36px);box-shadow:0 10px 55px #0003;border:1px solid var(--border);background:var(--paper);border-radius:15px;color:var(--blue);font-size:14px}
.desk-settings .social-settings{padding:3px 15px}.desk-settings .social-settings label{border-bottom:1px solid var(--line);border-radius:0}
.social-settings label>span:nth-child(2){min-width:0;flex:1;font-size:14px}
.desk-settings .social-settings p{line-height:1.7}
.social-consent h3{font-size:18px;margin:18px 0}
@media(max-width:920px){
 .mail-columns{display:flex}.inbox-column,.reader-column{width:100%;border:0}
 .mail-desk:not(.has-reader) .reader-column,.mail-desk.has-reader .inbox-column{display:none}
 .reader-column .thread-tools{gap:3px;justify-content:space-between}
 .reader-bottom{gap:8px}.reader-bottom button{margin-left:auto}
}
@media(max-width:510px){
 .desk-head{padding:12px 11px}.desk-head h2{font-size:17px}
 .reader-heading{padding:12px 10px;gap:8px}
 .reader-heading .sender{width:32px;height:32px;margin-right:4px}
 .reader-heading .heading-text small{display:block;overflow:hidden;white-space:nowrap;text-overflow:ellipsis}
 .reader-heading .external-link{font-size:12px;padding:6px}
 .desk-settings .social-settings label{padding:10px 1px;gap:8px}
 .reader-column .thread-tools{padding-inline:7px}
 .reader-column .thread-tools button{font-size:12px;padding:6px;gap:3px}
 .source-search{padding-inline:12px}
 .inbox-column .inbox-tools nav{gap:7px}
 .inbox-column .inbox-tools{padding:0 12px}
 .reader-bottom{padding:8px 12px}
 .reader-bottom span{font-size:11px}
 .reader-bottom button{font-size:12px;padding:7px}
 .reader-column .social-list{padding:5px 10px}
 .reader-column .inbox-message{padding:9px;gap:6px}
 .reader-column .inbox-message time{width:55px}
}
@media(max-width:380px){.reader-heading .sender,.thread-tools svg,.reader-bottom span svg{display:none}.reader-bottom span{max-width:48%}.inbox-column .inbox-tools nav button{font-size:12px;gap:3px}}
.social-offer{display:block;width:calc(100% - 16px);margin:2px 8px 6px;padding:9px 11px;border-radius:10px;text-align:left;font-size:13px;line-height:1.5;color:var(--muted);background:var(--input)}
.social-offer:hover{color:var(--blue)}
.social-consent{padding:2px 20px 20px}.social-consent p{margin:0 0 11px;font-size:14px;line-height:1.7;color:var(--muted)}.social-consent .risk{color:var(--ink)}
.social-consent div{display:flex;gap:9px;margin-top:16px}.social-consent button{padding:9px 16px;border-radius:10px;font-size:14px;font-weight:550;color:var(--blue);background:var(--light)}
.social-consent .agree{background:var(--action);color:#fff}
.social-settings .sign{flex:none;margin-left:auto;padding:6px 11px;border-radius:9px;font-size:13px;font-weight:550;color:var(--blue);background:var(--light)}.social-settings .sign:disabled{opacity:.6}.social-settings .sign+input{margin-left:6px}
.connection-actions{display:flex;gap:5px;flex-wrap:wrap;justify-content:flex-end;max-width:46%}
.connection-actions .sign{margin:0}
.connection-actions .resume-login+.disconnect{background:transparent;color:var(--muted)}
@media(max-width:580px){.connection-actions{flex-direction:column;align-items:flex-end}.connection-actions .sign{padding:6px 7px}}
.heading-text{min-width:0;flex:1}
.heading-text h2{font-size:20px;font-weight:680;line-height:1.45;letter-spacing:.02em}
.heading-text small{display:block;color:var(--muted);font-size:12px}
.inbox-search{display:flex;align-items:center;gap:8px;background:var(--input);border-radius:10px;padding:7px 11px;width:min(43%,228px);color:var(--muted)}
.inbox-search svg{width:16px;height:16px}
.inbox-search input{min-width:0;flex:1;border:none;background:none;color:var(--ink);outline:none;padding:0;font-size:13px}
.inbox-search input::placeholder{color:var(--muted)}
.inbox-search:focus-within{box-shadow:0 0 0 2px var(--focus)}
.inbox-tools,.thread-tools{flex:none;padding:0 20px;gap:10px;border-bottom:1px solid var(--line)}
.inbox-tools nav{gap:21px;flex:none;padding:0;overflow:visible}
.inbox-tools nav button{height:43px;gap:6px;font-size:14px;font-weight:550;color:var(--muted);border-bottom:2px solid transparent;border-radius:0}
.inbox-tools nav button[aria-pressed=true]{color:var(--blue);border-color:currentColor;font-weight:650}
.inbox-tools nav button:hover{color:var(--ink)}
.inbox-tools b,.conversation-snippet b,.inbox-bottom b{font:600 11px/18px "Segoe UI",sans-serif;text-align:center;border-radius:10px;min-width:18px;padding:0 5px;font-variant-numeric:tabular-nums}
.inbox-tools b,.inbox-bottom b{background:var(--light);color:var(--blue)}
.platform-select{position:relative;display:flex;align-items:center;margin-left:auto}
.platform-select select{cursor:pointer;appearance:none;font:inherit;font-size:13px;color:var(--muted);background:var(--paper);border:0;border-radius:7px;padding:6px 22px 6px 8px}
.platform-select select:hover{background:var(--input)}
.platform-select svg{position:absolute;right:5px;width:14px;pointer-events:none;color:var(--muted)}
.inbox-tools .mark-hub:disabled{opacity:.35}
.inbox-list,.social-list,.social-settings{min-height:0;overflow:auto;overscroll-behavior:contain;padding:6px 10px;scrollbar-width:thin}
.inbox-list,.social-list{flex:1}
.inbox-entry{position:relative;border-radius:12px}
.inbox-entry:hover,.social-jump:hover,.social-settings label:hover{background:var(--input)}
.inbox-entry+.inbox-entry:before{content:"";position:absolute;height:1px;top:0;left:73px;right:15px;background:color-mix(in srgb,var(--line) 67%,transparent);pointer-events:none}
.social-row,.social-jump{gap:15px;text-align:left;min-width:0;flex:1;padding:13px 14px;border-radius:12px}
.conversation-row:disabled{opacity:1}
.conversation-row:focus-visible{outline-offset:-2px}
.conversation-row .sender{width:44px;height:44px}
.conversation-copy{display:grid;min-width:0;flex:1;gap:3px}
.conversation-heading,.conversation-snippet{display:flex;align-items:center;gap:10px;min-width:0}
.conversation-heading strong{font-size:15px;font-weight:550;line-height:22px}
.conversation-heading time,.conversation-heading small{flex:none;font-size:12px;color:var(--muted);font-variant-numeric:tabular-nums}
.conversation-heading time{margin-left:auto}
.conversation-snippet{color:var(--muted);font-size:13.5px;line-height:21px}
.conversation-snippet b{margin-left:auto;flex:none;background:var(--action);color:white}
.conversation-snippet b.earlier{background:var(--light);color:var(--blue);font-family:inherit}
.unseen .conversation-heading strong{font-weight:720}
.unseen .conversation-heading time{color:var(--blue)}
.unseen .conversation-snippet{color:var(--ink)}
.inbox-bottom{justify-content:space-between;flex:none;font-size:12px;color:var(--muted);padding:8px 19px;border-top:1px solid var(--line)}
.inbox-bottom button,.thread-tools button,.external-link,.inbox-empty button{padding:6px 8px;gap:5px;font-size:13px;color:var(--blue);white-space:nowrap}
.inbox-bottom button:hover,.thread-tools button:not(:disabled):hover,.external-link:hover,.inbox-empty button:hover{background:var(--light)}
.inbox-bottom svg,.thread-tools svg,.external-link svg{width:15px;height:15px}
.inbox-empty{height:100%;display:grid;place-content:center;justify-items:center;color:var(--muted);gap:12px}
.inbox-empty svg{width:34px;height:34px;stroke-width:1.4}
.inbox-empty strong{font-size:15px;font-weight:500}
.thread-tools{padding:0 15px 10px;gap:4px}
.thread-tools button{color:var(--muted)}
.thread-tools button:last-child{margin-left:auto}
.external-link{padding-inline:10px;color:var(--muted)}
.inbox-message{display:flex;gap:13px;align-items:baseline;padding:10px;border-radius:9px;font-size:14px;line-height:1.65}
.inbox-message.fresh{background:var(--halo);margin-block:3px}
.inbox-message time{width:67px;flex:none;font-size:12px;color:var(--muted);font-variant-numeric:tabular-nums}
.inbox-message.fresh time{color:var(--blue);font-weight:600}
.inbox-message div{white-space:pre-wrap;overflow-wrap:anywhere;min-width:0;flex:1}
.inbox-message small{display:block;color:var(--muted);font-size:11px;margin-top:3px}
.inbox-message .icon{align-self:center;width:24px;height:24px;color:var(--blue)}
.inbox-message .icon svg{width:16px}
.ig-identity{flex:none}
.social-day{display:flex;align-items:center;gap:10px;position:sticky;top:-6px;z-index:1;padding:11px 10px 8px;background:var(--paper);color:var(--muted);font-size:12px;font-weight:600}
.social-day::after{content:"";height:1px;flex:1;background:var(--line)}
.ig-updates{display:flex;align-items:center;gap:5px;margin:-2px 0 7px 60px;padding:5px 9px;border-radius:7px;font-size:12px;color:var(--blue)}
.ig-updates:hover{background:var(--hover)}
.ig-updates svg{width:14px;height:14px}
.ig-updates[aria-expanded=true] svg{transform:rotate(90deg)}
.ig-updates small{font-size:inherit;font-weight:650}
.social-rule{flex:none;gap:4px;padding:8px 6px;font-size:12px;color:var(--muted)}
.social-rule svg{width:14px;height:14px}
.social-rule:hover{color:var(--blue);background:var(--hover)}
.social-copy .reason{color:var(--blue)}
.social-icon{width:35px;height:35px;border-radius:12px;flex:none;display:grid;place-items:center;color:white}
.social-icon svg{width:20px;height:20px}
.social-icon.instagram{background:linear-gradient(40deg,#dc6731,#cf2669,#8146ce)}.social-icon.line{background:#068644}
.social-icon.messenger{background:linear-gradient(45deg,#0572e8,#8252e5)}.social-icon.threads{background:#202124;border:1px solid #ffffff45}
.social-copy{min-width:0;flex:1;display:grid;gap:1px}
.social-copy>*{white-space:nowrap;overflow:hidden;text-overflow:ellipsis}
.social-copy strong{font-weight:600;font-size:14px}
.social-copy span,.social-settings p{color:var(--muted);font-size:13px}
.social-copy small,.social-settings small{display:flex;justify-content:space-between;color:var(--muted);font-size:12px}
.social-state{color:var(--warning)}.social-list p{padding:42px 8px;text-align:center;color:var(--muted)}
.social-settings label{gap:13px;padding:12px;cursor:pointer;border-radius:10px}
.social-settings input{margin-left:auto;accent-color:var(--action);width:18px;height:18px}
.social-settings p{margin:10px 13px 18px}
.social-pop{z-index:100;position:fixed;top:76px;right:15px;padding:4px 9px 4px 4px;width:min(370px,92vw)}
.social-open{gap:4px;height:28px;padding:0 4px 0 7px;color:var(--blue);font-size:12px;border-radius:8px;white-space:nowrap}
.recent-empty{padding:6px 10px;margin:0;color:var(--muted);font-size:13px}
.social-chat{display:flex;align-items:center;justify-content:flex-start;gap:11px;width:100%;min-width:0;padding:8px 10px;text-align:left;border-radius:12px}
.social-chat:hover{background:var(--hover)}
.social-person{position:relative}
.social-peek{position:absolute;right:6px;bottom:5px;display:grid;place-items:center;width:26px;height:24px;padding:0;border-radius:7px;background:var(--paper);color:var(--muted);box-shadow:0 0 0 1px var(--line);opacity:0;pointer-events:none}
.social-peek svg{width:15px;height:15px}
.social-person:hover .social-peek,.social-peek:focus-visible{opacity:1;pointer-events:auto}
.social-person:is(:hover,:focus-within) .social-lines>span:nth-child(2){padding-right:27px}
.social-peek:hover{color:var(--ink)}
.social-lines{flex:1;min-width:0;display:grid;gap:2px;grid-template-columns:minmax(0,1fr)}
.social-lines>span{display:flex;align-items:center;gap:6px}
.social-lines strong,.social-lines small{flex:1;min-width:0}
.social-lines strong{font-size:14.5px;line-height:21px;font-weight:600;color:var(--ink)}
.social-chat.unread strong{font-weight:700}
.social-lines time{flex:none;font-size:11.5px;color:var(--muted);font-variant-numeric:tabular-nums}
.social-lines small{font-size:12.5px;line-height:19px;color:var(--muted)}
.social-lines .older-unread small{font-weight:600;color:var(--blue)}
.social-lines .line-batch{font-size:11px;color:var(--muted);line-height:16px;overflow-wrap:anywhere}
.line-peek{padding:12px 14px;margin:7px 3px 10px;border:1px solid var(--line);background:var(--side);border-radius:13px}
.line-dialog{max-height:min(44vh,420px);overflow:auto;display:flex;flex-direction:column;padding-right:4px;overscroll-behavior:contain}
.line-dialog .peek-entry{flex:none;align-self:flex-start;border:0;border-radius:14px 14px 14px 4px;background:var(--input);max-width:85%;padding:9px 12px}
.line-dialog .peek-entry.mine{align-self:flex-end;background:var(--light);border-radius:14px 14px 4px 14px}
.peek-head .two-sided{margin-left:0}.peek-head{display:flex;align-items:center;flex-wrap:wrap;gap:8px;font-size:14px;margin-bottom:6px}
.peek-head button{margin-left:auto;color:var(--blue);font-size:13px;padding:7px 10px;border-radius:9px;background:var(--light)}
.line-peek small,.peek-entry time{display:block;color:var(--muted);font-size:12px;line-height:1.6}
.peek-entry{font-size:14px;white-space:pre-wrap;overflow-wrap:anywhere;line-height:1.6;margin-top:9px;border-top:1px solid var(--line);padding:9px 0 1px}
.peek-entry time{font-variant-numeric:tabular-nums;margin-bottom:3px}
.social-lines b{min-width:18px;padding:0 5px;border-radius:9px;background:var(--action);color:#fff;font:600 11px/18px "Segoe UI",sans-serif;text-align:center}
.social-lines b.earlier{flex:none;color:var(--blue);background:var(--halo);white-space:nowrap}
.sync-strip,.demo-tip{flex:none;margin:2px 13px 5px;padding:7px 9px;color:var(--muted);font-size:12px;line-height:1.45;background:var(--input);border-radius:9px}
.sync-strip{display:flex;justify-content:space-between;text-align:left}
.sync-strip:hover,.desk-head .try-demo:hover{background:var(--light)}
.sync-go,.health-tag,.social-settings .health-tag{display:inline-flex;align-items:center;justify-content:flex-start;gap:6px}
.sync-go{flex:none;gap:1px;color:var(--blue)}
.sync-go svg,.stale-preview svg{width:14px;height:14px}
.health-tag:before{content:"";width:7px;height:7px;border-radius:50%;background:currentColor;flex:none}
.health-tag[data-tone=ok]:before{background:#269c74}
.health-tag[data-tone=warn]:before{background:#ea9135}
.health-tag[data-tone=wait]:before{background:#8a83ea}
.stale-preview{font-size:12px;text-align:left;align-self:flex-start;padding:7px 11px;color:var(--ink);background:var(--input);margin:0 var(--space) 10px}
.desk-head .try-demo{flex:none;font-size:13px;font-weight:600;color:var(--blue);padding:7px 10px}
.social-consent{overflow:auto}
.social-consent>div{flex-wrap:wrap}
.social-settings .source-copy{display:flex;flex-direction:column;align-items:flex-start;gap:4px;overflow-wrap:anywhere}
.social-settings .source-times{justify-content:flex-start;gap:2px 14px;flex-wrap:wrap;font-variant-numeric:tabular-nums}
.social-settings .source-row input{flex:none;cursor:pointer}
.social-settings .start-tip{margin:4px 0 12px;padding:13px 16px;background:var(--desk-tint);color:var(--ink);border-radius:12px}
.social-settings .inbox-start svg{width:22px;color:var(--desk-ink)}
@media(max-width:630px){
 .desk-settings .social-settings .source-row{display:grid;grid-template-columns:34px minmax(0,1fr) 30px;align-items:start;gap:8px}
 .source-row .source-copy{grid-column:2;grid-row:1}
 .source-row input{grid-column:3;grid-row:1}
 .source-row .check-source,.source-row .connection-actions{grid-column:2/-1;flex-direction:row;max-width:100%;margin:0;justify-self:start}
 .source-row .connection-actions:empty{display:none}
 .source-row .source-times{flex-direction:column}
}
.ig-pending,.ig-manage{color:var(--blue)}
.ig-recheck{display:flex;align-items:center;gap:10px;text-align:left}
.ig-recheck button{flex:none;color:var(--blue);padding:7px 9px;background:var(--halo);border-radius:8px}
.ig-identity{display:grid;grid-template-columns:minmax(0,1fr) auto;align-items:center;gap:9px;margin:10px 16px;padding:12px;border-radius:12px;background:var(--halo);font-size:13px}
.ig-identity span,.ig-identity label:last-child{grid-column:1/-1}
.ig-identity span{color:var(--muted)}
.ig-identity label{display:flex;gap:8px;align-items:center;white-space:nowrap}
.ig-identity input:not([type]){min-width:0;flex:1;padding:6px 9px;border:1px solid var(--line);border-radius:7px;color:var(--ink);background:var(--hover)}
.ig-identity input[type=checkbox]{accent-color:var(--action);width:16px;height:16px;margin:0}
.ig-identity button{padding:7px 13px;background:var(--action);color:white;border-radius:8px}
.ig-identity button:disabled{opacity:.5}
.social-copy .source-count{font-size:11px}
.social-open:hover{background:var(--hover)}
@media(max-width:510px){
  .inbox-header{padding:13px 10px 7px;gap:5px}
  .inbox-header:has(.return-list){gap:6px}
  .inbox-search{width:45%;gap:5px;padding-inline:7px}
  .inbox-tools{padding-inline:12px;gap:4px}
  .inbox-tools nav{gap:13px}
  .inbox-tools nav button{font-size:13px;gap:3px;white-space:nowrap}
  .platform-select select{width:95px;font-size:12px}
  .social-row{gap:12px;padding:12px 7px}
  .inbox-entry+.inbox-entry:before{left:63px}
  .inbox-bottom{padding-inline:13px}
  .inbox-message{gap:9px;padding:9px 3px}
  .inbox-message time{width:56px}
  .thread-tools{padding-inline:6px}
  .thread-tools button,.external-link{font-size:12px;gap:3px;padding-inline:5px}
  .inbox-header .sender{width:32px;height:32px;margin-right:4px}
  .heading-text small{white-space:nowrap;overflow:hidden;text-overflow:ellipsis}
}
@media(max-width:370px){
  .inbox-search input::placeholder{font-size:11px}
  .inbox-search{width:46%;padding-inline:4px;gap:3px}
  .inbox-search svg{width:13px}
  .inbox-tools nav{gap:8px}
  .inbox-tools{padding-inline:8px}
  .inbox-header .sender,.thread-tools svg{display:none}
  .platform-select select{width:82px}
  .inbox-bottom{padding-inline:8px}
  .inbox-bottom button{padding-inline:2px}
}
.social-jump{flex:1;min-width:0}
@media(max-width:500px){
  .social-rule{padding:10px 8px}
  .social-rule span{display:none}
}

.search-options,.hit-nav,.reader-jumps,.scope-tag,.unread-divider,.reader-jumps button{display:flex;align-items:center;gap:8px}
.search-options,.hit-nav,.reader-jumps{flex:none;color:var(--muted);font-size:13px}
.search-options{padding:1px 14px 7px;flex-wrap:wrap;min-width:0}
.search-options small,.hit-nav small{font-size:12px;white-space:nowrap}
.search-options select,.scope-tag,.more-hits,.reader-jumps button{padding:6px 9px;font-size:12px;border-radius:9px;color:var(--blue);background:var(--light);border:none}
.search-options select{margin-left:auto;color:var(--ink);background:var(--input);height:30px}
.search-options select option{background:var(--paper)}
.scope-tag{max-width:42%}.scope-tag svg{width:13px;height:13px;flex:none}
.more-hits{display:block;margin:10px auto}
.hit-nav{padding:5px var(--space);background:var(--input);border-block:1px solid var(--line)}
.hit-nav .crop{flex:1;min-width:0;color:var(--ink)}
.hit-nav button{display:grid;place-items:center;height:30px;width:30px;flex:none;color:var(--blue)}
.hit-nav svg,.reader-jumps svg{width:16px;height:16px}
.reader-jumps{justify-content:center;padding:7px;background:var(--shade)}
.reader-jumps button{font-weight:600;border:1px solid var(--line);background:var(--paper)}
.unread-divider{max-width:820px;margin:16px auto 10px;color:var(--blue);font-size:12px;font-weight:600;justify-content:center}
.unread-divider::before,.unread-divider::after{content:'';flex:1;height:1px;background:currentColor;opacity:.35}
.reader-column .inbox-message{flex-direction:row;align-items:flex-end;gap:8px;background:transparent;padding:3px 0;font-size:15px;line-height:1.6}
.reader-column .inbox-message.fresh{background:transparent;box-shadow:none}
.reader-column .inbox-message .reply-to{color:var(--muted);opacity:.25}
.reader-column .inbox-message:hover .reply-to,.reader-column .inbox-message .reply-to:focus-visible,.reader-column .inbox-message .reply-to.written{opacity:1;color:var(--blue)}
.reader-column .reply-to.written,.inbox-bottom .draft-filter[aria-pressed=true]{background:var(--light);border-radius:9px}
.draft-flag,.inbox-bottom .draft-filter[aria-pressed=true]{color:var(--blue);font-weight:650}
.draft-flag.pending{color:var(--warning);border-color:currentColor}
.draft-flag{flex:none;font-size:11px;line-height:18px;border:1px solid color-mix(in srgb,var(--blue) 32%,transparent);padding:0 6px;border-radius:7px}
.inbox-column .inbox-bottom:has(.draft-filter){gap:4px;flex-wrap:wrap}
.inbox-column .inbox-bottom:has(.draft-filter) button{padding-inline:5px}
@media(any-hover:none){.reader-column .inbox-message .reply-to{opacity:.8}}
.reader-column .inbox-message>div{order:-1;background:var(--paper);padding:10px 15px;border-radius:17px 17px 17px 5px;flex:0 1 auto;min-width:0;white-space:pre-wrap;user-select:text;line-height:1.65;border:1px solid var(--line)}
.reader-column .inbox-message.outgoing{flex-direction:row-reverse}
.reader-column .inbox-message.outgoing>div{order:-1;background:var(--light);border-color:transparent;border-radius:17px 17px 5px 17px}
.inbox-message blockquote{margin:0 0 6px;border-left:3px solid var(--blue);padding:3px 9px;color:var(--muted);font-size:13px}
.saved-photo{position:fixed;max-width:94vw;max-height:90dvh;margin:auto;padding:12px;border:1px solid var(--line);border-radius:16px;background:var(--paper);color:var(--ink)}
.saved-photo::backdrop{background:#090b17bb}
.saved-photo button{display:flex;align-items:center;margin-left:auto;gap:6px;padding:6px 10px;font-size:14px}
.saved-photo img{display:block;max-height:72dvh;max-width:82vw;min-width:min(350px,72vw);object-fit:contain;border-radius:10px}
.inbox-message .show-photo{padding:0;max-width:100%;cursor:zoom-in}
.inbox-message img{display:block;max-width:min(280px,100%);max-height:260px;border-radius:10px;margin-bottom:4px}
.transfer .suggestion{display:block;width:100%;max-height:30vh;resize:vertical;color:var(--ink);background:var(--input);border:1px solid var(--line);border-radius:12px;padding:12px}
.reader-column .inbox-message.fresh>div{border-color:color-mix(in srgb,var(--blue) 38%,var(--line))}
.reader-column .inbox-message time{font-size:11px;width:auto;max-width:85px;line-height:1.35;margin-bottom:4px}
.reader-column .inbox-message .icon{align-self:flex-end;flex:none}
.reader-column .inbox-message.located>div,.reader-column .current-line.located{outline:2px solid var(--blue);outline-offset:2px}
.reader-column .social-day{font-weight:500;letter-spacing:.02em;background:var(--shade);padding-block:10px}
.inbox-column .caption-note{color:var(--muted)}
@media(max-width:525px){
  .reader-column .inbox-message>div{padding:8px 12px}
  .reader-column .inbox-message time{font-size:10px;max-width:54px}
  .reader-column .reader-heading{gap:5px}
  .reader-column .reader-heading .external-link{flex:none;white-space:nowrap}
  .reader-column .reader-heading .external-link span{display:none}
  .reader-column .reader-heading .icon{flex:none}
}

</style>
