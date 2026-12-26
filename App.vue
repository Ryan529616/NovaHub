<script setup>
import {ref,computed,watch,nextTick,onMounted,onUnmounted,defineAsyncComponent} from 'vue'
import OwnerCanvas from './OwnerCanvas.vue'
import RoomDetails from './RoomDetails.vue'
import CommunitySurface from './CommunitySurface.vue'
import AgentShortcuts from './AgentShortcuts.vue'
import {agentEntries,directorySections} from './agentSlots'
import {orderRows} from './organize'
import {MessagesSquare,PanelRight,Users} from 'lucide-vue-next'
import {appearance,editing,communityOpen,fullChat,palette,editLayout,cancel as cancelLayout,isLocal} from './desktopLayout'
import {useReplyEdit} from '@advanced-chat/components'
import {Check,ChevronDown,ChevronRight,Plus,Search,Settings2,Ellipsis,Menu,X,Reply,LockKeyhole,Pin,Bell,Bookmark,
 Copy,UserPlus,GitBranch,SquarePen,Trash2,RotateCcw,TriangleAlert} from 'lucide-vue-next'
import Face from './Face.vue'
import {faces} from './faces'
import RoomActivity from './RoomActivity.vue'
import CapabilityCenter from './CapabilityCenter.vue'
import TurnTools from './TurnTools.vue'
import ResearchLinks from './ResearchLinks.vue'
import Readers from './Readers.vue'
import {usePresence} from './presence'
import RoomOrganizer from './RoomOrganizer.vue'
import RoomTrash from './RoomTrash.vue'
import {useLayout,assign,useRowDrag} from './organize'
import {lineFor,groupLine,receipts,arrange,shortTime,unsent,retryable,putBackText,joinDraft,directBlock} from './daily'
import {agentStatus} from './status'
import {channelModes,channelHint,discussionLabel} from './daily'
import ChannelMode from './ChannelMode.vue'
import ChatRow from './ChatRow.vue'
import RoomIcon from './RoomIcon.vue'
import AgentConnection from './AgentConnection.vue'
import Welcome from './Welcome.vue'
import AgentSessions from './AgentSessions.vue'
import SocialInbox from './SocialInbox.vue'
import ThemeSwitch from './ThemeSwitch.vue'
import {useFiles} from './files'
import WorkspacePanel from './WorkspacePanel.vue'
import {useOutgoing,nextRoom} from './compose'
import './workspace.css'
import './chat.css'
import UploadProgress from './UploadProgress.vue'
import MessageBox from './MessageBox.vue'
import SharedFile from './SharedFile.vue'
import RoomEditor from './RoomEditor.vue'
import ColumnSplit from './ColumnSplit.vue'
import {fitColumns,folds,limits,readColumns,saveColumns} from './columns'
import Visitors from './Visitors.vue'
import MentionSettings from './MentionSettings.vue'
import {recipients,omitMember,mentions} from './mentions'
import RichMessage from './RichMessage.vue'
import Sources from './Sources.vue'
const claudeSession=ref(null),neonSession=ref(null)
const friends=ref([]),guestOrigin=ref(''),catalog=ref({}),toolTitles=ref({}),labels=ref({}),busy=ref(false),links=ref({}),codexSession=ref(null)
const joined=computed(()=>room.value?.visitors?.filter(p=>p.phase==='joined')||[])
const isGroup=computed(()=>room.value?.kind==='group')
const capNames=a=>(room.value?.policy?.[a]||[]).map(k=>toolTitles.value[k]).join('、')||'只有提問文字'
function describe(r){
  const guests=r.visitors?.filter(x=>x.phase==='joined')||[]
  const agentsInRoom=r.members.map(a=>catalog.value[a]?.name||a)
  if(guests.length)agentsInRoom.unshift(guests.length+' 位朋友')
  const invited=r.visitors?.filter(v=>v.phase==='invited').length
  if(invited)agentsInRoom.push(invited+' 人待加入')
  return agentsInRoom.join('、')
}
const capabilities=ref({}),toolQueue=ref([])
const center=()=>dialog('capabilities')
async function changeCapability(data){
  if(busy.value)return
  busy.value=true;error.value=''
  try{await api('class',{action:'capability',...data});await refresh()}
  catch(e){report(e.message);await refresh()}finally{busy.value=false}
}
function decideTool(req,decision){
  return operate('toolDecision',{ticket:req.ticket,id:req.mid,agent:req.agent,decision})
}
const permissionGuest=ref(''),savedAccess=ref('')
function permissions(id=''){
  permissionGuest.value=id
  savedAccess.value=''
  dialog('permissions')
}
function cacheLink(v){links.value[v.id]=v.link}
async function operate(action,extra={}){
  if(busy.value||!isGroup.value)return
  busy.value=true;error.value=''
  const rid=current.value
  try{
    const data=await api('class',{action,room:rid,rev:room.value.rev,...extra})
    if(action==='invite')cacheLink(data)
    if(action==='remove'||action==='revokeLink')delete links.value[extra.id]
    if(current.value===rid){
      await refresh()
      if(action==='visitorSettings')savedAccess.value=extra.id
    }
  }catch(e){report(e.message)}finally{busy.value=false}
}
// Empty until the service has answered, so a slow start never shows the first-run page by mistake.
const settings=ref({name:'',ready:true,agreed:{}}),beat=ref(0)
async function welcomed(coders){
  await refresh(true)
  // The first room starts with whoever can answer on this computer.
  const first=rooms.value.find(r=>r.id==='lounge'&&!r.archived&&!r.messageCount)
  if(first&&coders.length)try{
    await api('class',{action:'edit',room:first.id,rev:first.rev,name:first.name,preset:first.preset,policy:Object.fromEntries(coders.map(a=>[a,[]]))})
  }catch(e){report(e.message)}
  await go(first?.id||fallback(rooms.value))
  focus()
}
const rooms=ref([]), agents=ref({}), items=ref([]), current=ref('lounge'), status=ref('loading')
let opening=true,initialized=false
const modal=ref(''), menu=ref(false), form=ref({}), mode=ref("group"), history=ref([]), more=ref(false)
const loadingOld=ref(false), draft=ref(''), composer=ref(null), article=ref(null)
const error=ref(''), selected=ref('dot'), nameBox=ref(null)
const {sending,upload,controls,submit,resumeHint,checkPending,busyRooms,failed,pendingByRoom,read,forget,save:storeDraft}=useOutgoing(current,draft,mode)
const {files,paste,pick,drop,remove,add}=useFiles(error,sending)
const getFile=id=>api('file',{room:current.value,id})
const showArchive=ref(false), flash=ref(''), jump=ref(''), unreadBelow=ref(false)
const room=computed(()=>rooms.value.find(r=>r.id===current.value))
const communityView=ref(null),communityDirectory=ref(null)
const CommunityDirectory=defineAsyncComponent(()=>import('./CommunityDirectory.vue'))
const socialView=ref(null),socialCounts=ref(null)
function notifications(source=''){
  if(!socialView.value)return
  socialView.value.open(source)
}
const directoryHidden=ref(false)
// The information column opens only when asked for, then stays as the owner left it.
const detailsOpen=ref(false)
try{
  directoryHidden.value=localStorage.getItem('hub.directory.hidden')==='1'
  detailsOpen.value=localStorage.getItem('hub.details.open')==='1'
}catch{}
watch(directoryHidden,x=>{try{localStorage.setItem('hub.directory.hidden',x?'1':'0')}catch{}})
watch(detailsOpen,x=>{try{localStorage.setItem('hub.details.open',x?'1':'0')}catch{}})
const allowDetails=computed(()=>!communityOpen.value&&!editing.value&&!appearance.value.grid.length&&!!room.value)
// The frame carries the widths as CSS variables, so a drag moves the columns without redrawing the page.
const frame=ref(null),columns=ref(readColumns()),inner=ref(window.innerWidth)
let dragged=null,wasHidden=false
const listFolds=computed(()=>inner.value>=1031&&!communityOpen.value&&!editing.value)
const listFolded=computed(()=>directoryHidden.value&&listFolds.value)
const infoShown=computed(()=>communityOpen.value?!!communityView.value?.panels:inner.value>=1160&&allowDetails.value&&detailsOpen.value)
const fitted=(value=columns.value)=>fitColumns(value,inner.value,{list:!listFolded.value,info:infoShown.value})
const widths=computed(()=>fitted())
function paint(){
  const {directory,details}=dragged?fitted(dragged):widths.value,style=frame.value?.style
  style?.setProperty('--directory',directory+'px')
  style?.setProperty('--details',details+'px')
}
watch([widths,frame],paint,{flush:'post'})
const measure=()=>{inner.value=window.innerWidth}
function sizeColumn(side,width){
  if(!dragged)wasHidden=directoryHidden.value
  dragged={...columns.value,[side]:width}
  if(side==='directory'&&listFolds.value)directoryHidden.value=folds(width)
  paint()
}
function keepColumn(side,width){
  if(dragged)sizeColumn(side,width)
  const hidden=side==='directory'&&listFolded.value
  const next=fitted({...columns.value,[side]:width})[side]
  dragged=null
  if(!hidden)saveColumns(columns.value={...columns.value,[side]:next})
  paint()
}
function dropColumn(){
  dragged=null;directoryHidden.value=wasHidden;paint()
}
function resetColumn(side){
  const {[side]:_,...rest}=columns.value
  saveColumns(columns.value=rest)
}
const agentRail=ref(null)
const agentRoomKey='agent-hub.quick-rooms.v1'
const agentRooms=ref({})
try{
  const map=JSON.parse(localStorage.getItem(agentRoomKey)||'{}')
  if(map&&typeof map==='object'&&!Array.isArray(map))agentRooms.value=map
}catch{}
const quickAgents=computed(()=>agentEntries(rooms.value,catalog.value,agentRooms.value))
function chooseAgent(agent){
  if(editing.value||sending.value||modal.value)return
  menu.value=false
  if(agent.room)return shortcut(agent.room.id)
  if(!['codex','claude','neon'].includes(agent.id)||!catalog.value[agent.id])return
  // A native coding agent needs a room with explicit tool permissions.
  // Open the normal editor. Nothing is created or sent until the user saves.
  edit(true,'direct')
  form.value.name=agent.name
  form.value.shortcutKey=agent.id
  form.value.policy={[agent.id]:[]}
}
const deskMarks=computed(()=>allMessages.value.filter(m=>m.pinned&&m.body!=null))
function showCommunity(panel='',target=''){
  if(panel==='fold'){fold('community');return}
  if(!isLocal||editing.value||modal.value||sending.value)return
  menu.value=false
  if(current.value)storeDraft(current.value,draft.value,mode.value)
  if(layout.value.collapsed.includes('community'))fold('community')
  communityView.value?.show(panel,target)
}
function backToChat(){
  communityOpen.value=false
  nextTick(()=>{see();focus()})
}
// The chat icon always leads back to the list, also when the list was folded away.
function goHome(){
  if(!communityOpen.value)directoryHidden.value=false
  backToChat()
}
function shortcut(id){
  if(editing.value||modal.value)return
  communityOpen.value=false
  if(id===current.value){menu.value=false;focus();return}
  go(id)
}
function deskMention(a){
  if(isGroup.value&&!room.value.archived)toggle(a)
  else if(isChannel.value&&available.value.some(x=>x.id===a)&&['free','mention'].includes(room.value.participation))toggle(a)
  else if(agents.value[a])connect(a)
}
function beginDesign(){
  if(!editing.value&&!modal.value){
    menu.value=false
    editLayout()
  }
}
const isDM=computed(()=>room.value?.kind==='dm'), demo=computed(()=>room.value?.kind==='demo')
const {layout,all,sections,toggle:fold,move}=useLayout(rooms)
const directoryRows=computed(()=>directorySections(sections.value,quickAgents.value))
const rowDrag=useRowDrag(layout),dragging=rowDrag.drag
const channels=computed(()=>{
  const list=rooms.value.filter(r=>r.kind==='channel'&&!r.archived),order=layout.value.orders?.['shared-channels']
  return order?orderRows(list,[],order):list
})
const channelSection=computed(()=>({id:'shared-channels',list:channels.value}))
const isChannel=computed(()=>room.value?.kind==='channel')
const archived=computed(()=>rooms.value.filter(r=>r.archived))
const trash=ref([]),removal=ref(null),trashEntry=ref({}),trashNotice=ref(null)
let trashTimer
function openTrash(bin=false,target=null){
  if(busy.value)return
  trashEntry.value={bin,room:target}
  dialog('trash')
}
function toast(text,undo=[]){
  clearTimeout(trashTimer)
  trashNotice.value={text,undo}
  trashTimer=setTimeout(()=>trashNotice.value=null,9000)
}
function fallback(list,except=[]){
  return nextRoom(list,except)
}
async function manageTrash(action,targets){
  if(busy.value||!targets.length)return
  const ids=targets.map(r=>r.id)
  const currentDeleted=action==='trashRooms'&&ids.includes(current.value)
  const data={action,rooms:targets.map(({id,rev,lastSeq,messageCount,fileCount})=>action==='trashRooms'?{id,rev,lastSeq,messageCount,fileCount}:{id,rev})}
  if(action==='purgeRoom'){
    const {id,name,deletedAt,lastSeq}=targets[0]
    data.confirm={id,name,deletedAt,lastSeq}
  }
  busy.value=true;error.value=''
  try{
    await api('class',data)
    const label=targets.length===1?'「'+targets[0].name+'」':targets.length+' 間聊天室'
    if(action==='purgeRoom'){
      for(const id of ids){drafted.delete(id);forget(id);delete failed.value[id];delete layout.value.map[id]}
      layout.value.pins=layout.value.pins.filter(id=>!ids.includes(id))
    }
    if(currentDeleted&&ids.includes(current.value))await go(fallback(rooms.value,ids))
    else await refresh()
    if(action==='trashRooms'){
      close()
      toast('已把'+label+'移到垃圾桶',targets.map(r=>({id:r.id,rev:r.rev+1,name:r.name,wasArchived:r.archived})))
    }else if(action==='restoreRooms'){
      close()
      if(targets.some(r=>r.wasArchived))showArchive.value=true
      if(targets.length===1)await go(targets[0].id)
      else if(!room.value)await go(fallback(rooms.value))
      toast('已還原'+label+(targets.length===1&&targets[0].wasArchived?'，仍在已封存裡':''))
    }else{
      if(trash.value.length){
        trashEntry.value={bin:true,room:null,after:ids[0]}
      }else close()
      toast('已永久刪除'+label)
    }
  }catch(e){
    await refresh()
    if(modal.value==='trash')report(e.message)
    else toast(e.message)
  }finally{busy.value=false}
}
const available=computed(()=>isDM.value?[]:people.value.map(a=>({id:a,name:a==='claude'?'Claude':names(a),note:a==='claude'?'Claude Code':''})))
function organize(data){layout.value=data;close()}
const names=a=>labels.value[a]||agents.value[a]?.name||catalog.value[a]?.name||(a==='me'?settings.value.name||'我':'成員')
const people=computed(()=>room.value?.members||[])
const activity=ref({})
const presence=usePresence(article,()=>isGroup.value&&!room.value.archived&&joined.value.length?current.value:'',
  ()=>!opening&&!modal.value&&!menu.value&&!sending.value&&!communityOpen.value&&!editing.value&&mode.value!=='blind',
  (rid,d)=>api('class',{action:'presence',room:rid,...d}))
const dotBridge=computed(()=>agents.value.dot?.direct||{state:'offline',enabled:false})
const dotOnline=computed(()=>!['offline','wrong'].includes(dotBridge.value.state))
async function dotAction(data){
  if(busy.value)return
  busy.value=true;error.value=''
  try{
    await api('dot-native',data)
    await refresh()
  }catch(e){report(e.message)}finally{busy.value=false}
}
const nativeOf=a=>agents.value[a]?.native||{}
async function nativeAction(agent,data){
  if(busy.value)return
  busy.value=true;error.value=''
  try{await api('native',{agent,...data});await refresh(true)}
  catch(e){report(e.message)}finally{busy.value=false}
}
const agentState=a=>agentStatus(a,{ready:status.value==='ready',agent:agents.value[a]})||{text:'',tone:'',detail:''}
const readers=r=>r.members.map(names).join('、')||'只有你'
const roomState=computed(()=>isDM.value?agentState(current.value):{text:'',tone:'',detail:''})
const channelMode=computed(()=>channelModes[room.value?.participation]||channelModes.passive)
const subtitle=computed(()=>demo.value?'模擬':isDM.value?roomState.value.text:isChannel.value?
  channelMode.value.title+(room.value.roundLimit>1?' · 交叉討論最多 '+room.value.roundLimit+' 輪':'')+' · '+readers(room.value):describe(room.value)||'只有你')
const notice=computed(()=>{
  if(demo.value)return {text:'回答由本機產生，不會傳給任何 Agent。'}
  if(room.value.archived)return {text:isChannel.value?'頻道已封存':'聊天室已封存',acts:[['還原',()=>changing(room.value)]]}
  const a=current.value
  if(isDM.value&&status.value==='ready'&&!linked(a))return {text:'還沒連接 '+names(a)+'。',acts:[['連接',()=>connect(a)]]}
  if(roomState.value.tone!=='warn')return null
  return {text:roomState.value.detail,acts:[['重新連線',()=>rejoin(a)],['連線設定',()=>connect(a)]]}
})
const trouble=computed(()=>{
  if(status.value!=='ready')return status.value==='down'?'連線中斷':''
  const a=['dot','duet','muse'].find(a=>a!==current.value&&agents.value[a]&&agentState(a).tone==='warn')
  return a?names(a)+' '+agentState(a).text:''
})
const hint=computed(()=>{
  if(isChannel.value)return channelHint(room.value,draft.value,names)
  if(!isGroup.value)return ''
  if(mode.value==='blind')return targets.value.length<2?'獨立回答至少要 @ 兩位':''
  if(!draft.value.trim()&&!files.value.length)return ''
  if(!targets.value.length)return joined.value.length?'沒有 @ Agent，只傳給朋友':people.value.length?'沒有 @ Agent，只有你看得到':''
  const off=targets.value.filter(a=>agentState(a).text&&(!linked(a)||agentState(a).tone==='warn'))
  if(off.length)return off.map(a=>names(a)+' '+agentState(a).text).join('，')
  return mentions(draft.value).has('all')?'全體 Agent · '+targets.value.length+' 位':''
})
const fileNotice=computed(()=>blocked.value?'':isDM.value?room.value.name+' 只會收到文字摘錄':joined.value.length&&mode.value!=='blind'?'朋友可以下載原檔':'')
const allMessages=computed(()=>[...history.value,...items.value])
const formatTime=ts=>new Date(ts).toLocaleTimeString('zh-TW',{hour:'2-digit',minute:'2-digit',hour12:false})
const dateName=ts=>new Date(ts).toLocaleDateString("zh-TW",{month:"long",day:"numeric",weekday:"short"})
const flow=computed(()=>arrange(allMessages.value))
const marks=computed(()=>allMessages.value.map(m=>receipts(m.status,{dm:isDM.value,names,channel:isChannel.value})))
const onlyMe=m=>m.author==='me'&&isGroup.value&&!m.shared&&!Object.keys(m.status).length&&!!(people.value.length||joined.value.length)
const showFoot=(m,i)=>flow.value[i].last||marks.value[i].length||m.edited||m.pinned||m.folder||onlyMe(m)||acts(m).length
const picked=ref('')
// 觸控時沒有滑鼠停留，點一下訊息就顯示動作。
function tap(m,e){if(!e.target.closest('button,a,summary,input'))picked.value=picked.value===m.id?'':m.id}
const {replyMessage:quote,resetReply,dispatch}=useReplyEdit({resetKey:current})
const targets=computed(()=>isDM.value?people.value:recipients(draft.value,available.value).map(m=>m.id))
const requests=ref({})
const capabilityMembers=computed(()=>available.value.map(v=>({...v,allowed:(catalog.value[v.id]?.allowed||[]).filter(k=>!room.value?.blocked?.[v.id]?.includes(k)),granted:room.value?.policy?.[v.id]||[]})))
function decide(m,agent,decision){
  return operate('approve',{id:m.id,agent,decision,request:m.requests?.[agent]||{}})
}
const directAgents=computed(()=>demo.value||isChannel.value?[]:['dot','duet','muse'])
const blocked=computed(()=>directBlock({targets:targets.value,direct:directAgents.value,mode:mode.value,files:files.value.length,quote:quote.value}))
function dropFiles(){if(!sending.value)files.value=[];focus()}
function dropQuote(){resetReply();focus()}
const canSend=computed(()=>!sending.value && !blocked.value && status.value==='ready' && (files.value.length||draft.value.trim()) &&
   (files.value.length||isDM.value||isChannel.value || draft.value.replace(/(?<![a-z0-9_.+@＠-])[@＠](all|dot|duet|muse|codex|claude|neon)(?![a-z0-9_-])/ig,'').trim()) &&
   (mode.value!=='blind'||targets.value.length>=2))
const drafted=new Map()
const panel=ref(''),source=ref(null),panelRun=ref(0)
const meta=ref({health:{},inbox:[],outbox:[],storage:0})
const templates=ref([]),sound=ref(false)
try{templates.value=JSON.parse(localStorage.getItem('hub.templates')||'[]');sound.value=localStorage.getItem('hub.sound')==='yes'}catch{}
const todo=computed(()=>meta.value.inbox.length+Object.keys(failed.value).length)
function openPanel(v='home',m=null){panelRun.value++;source.value=m;panel.value=v;dialog('workspace')}
function storeTemplates(){try{localStorage.setItem('hub.templates',JSON.stringify(templates.value))}catch{report('瀏覽器無法儲存範本')}}
function template(t){
  if(!t){
    const r=room.value
    const name=window.prompt('範本名稱',r.name)
    if(!name?.trim())return
    const policy=Object.fromEntries(Object.entries(r.policy).map(([a,keys])=>[a,keys.filter(k=>!r.blocked?.[a]?.includes(k))]))
    templates.value.push({name:name.trim().slice(0,36),policy,blocked:r.blocked,preset:r.preset,model:r.model,effort:r.effort,
      claudeModel:r.claudeModel,claudeEffort:r.claudeEffort,neonEffort:r.neonEffort});storeTemplates()
  }else{
    edit(true)
    const copy=JSON.parse(JSON.stringify(t))
    Object.assign(form.value,copy)
  }
}
function removeTemplate(i){templates.value.splice(i,1);storeTemplates()}
function fork(origin){
  const title=room.value.name
  edit(true);form.value.name=title.slice(0,32)+'（分支）';form.value.fork=origin
}
async function prepare(data){
  const before=current.value,other=data.room
  const prior=other===before?draft.value:drafted.get(other)?.draft||read(other).draft
  const attachments=other===before?files.value:drafted.get(other)?.files
  if(busyRooms.value[other])return report('那個聊天室正在上傳檔案，請稍後再試')
  if((prior||attachments?.length)&&!window.confirm('那個聊天室有還沒送出的草稿，要換成這次轉傳的內容嗎？'))return
  await go(other)
  if(current.value!==other||!room.value||room.value.archived)return report('聊天室已變更，沒有轉傳')
  draft.value=data.body;mode.value=data.mode;files.value=[];add(data.files)
  toast('已放進輸入框，確認後再送出');focus()
}
function setting(key){
 if(key==='social'){close();return notifications()}
 if(key==='friends'||key==='providers'){close();return nextTick(()=>showCommunity(key))}
 if(key==='layout'||key==='shortcuts'){
   close()
   if(key==='shortcuts')return nextTick(()=>agentRail.value?.manage())
   return communityOpen.value?showCommunity('design'):beginDesign()
 }
 if(key==='center')return center()
 if(key==='trash')return openTrash()
 if(key==='bin')return openTrash(true)
 if(key==='edit')return edit(false)
 if(key==='permissions')return permissions()
 if(agents.value[key])return connect(key)
 dialog(key)
}
async function panelGo(id,mid='',action=''){await go(id,mid);if(action&&current.value===id)dialog(action)}
function beep(){
 try{
   const ctx=new AudioContext(),osc=ctx.createOscillator(),volume=ctx.createGain()
   volume.gain.value=.044;volume.gain.exponentialRampToValueAtTime(.0001,ctx.currentTime+.21)
   osc.frequency.value=740;osc.connect(volume);volume.connect(ctx.destination);osc.onended=()=>ctx.close()
   osc.start();osc.stop(ctx.currentTime+.22)
 }catch{}
}
function toggleSound(){
 sound.value=!sound.value
 try{localStorage.setItem('hub.sound',sound.value?'yes':'no')}catch{}
 if(sound.value)beep()
}
function changing(r){
 if(r.kind==='channel')openPanel('channel')
 else if(r.kind==='dm')connect(r.id)
 else if(r.kind!=='demo')edit(false)
}
const lines=computed(()=>Object.fromEntries(rooms.value.map(r=>{
 const time=r.latest?shortTime(r.latest):''
 if(failed.value[r.id])return [r.id,{text:'傳送失敗',time,tone:'bad'}]
 if(busyRooms.value[r.id])return [r.id,{text:'傳送中',time,tone:'wait'}]
 if(r.kind!=='dm')return [r.id,groupLine({id:r.id,latest:r.latest,inbox:meta.value.inbox,members:r.kind==='channel'?readers(r):describe(r)})]
 const state=agentState(r.id)
 return [r.id,lineFor({id:r.id,last:r.last,inbox:meta.value.inbox,outbox:meta.value.outbox,offline:state.tone==='warn'?state.text:''})]
})))
const warned=r=>r.kind==='dm'?agentState(r.id).tone:''
async function rejoin(a){
 if(busy.value)return
 busy.value=true;error.value=''
 try{await api('setup',{op:'reconnect',agent:a});await refresh();toast('正在重新連線')}
 catch(e){report(e.message)}finally{busy.value=false}
}
function actionSource(m){openPanel('actions',m)}
async function compare(m){
 if(current.value!==m.room)return
 openPanel('compare',{...m,shown:true})
 if(!m.shown){
   const originalRun=panelRun.value
   try{await api('reveal',{id:m.id});await refresh(true);if(originalRun===panelRun.value)panelRun.value++}
   catch(e){report(e.message)}
 }
}
function isMuted(r){return r.mute===-1||r.mute===-2||r.mute>Date.now()}
function restoreInitial(){
 const params=new URLSearchParams(location.hash.slice(1))
 let id=params.get('room')||''
 if(!id)try{id=localStorage.getItem('hub.lastRoom')||''}catch{}
 return {id,mid:params.get('mid')||''}
}
async function deepLink(){
 communityOpen.value=false
 if(editing.value)cancelLayout()
 const {id,mid}=restoreInitial()
 if(rooms.value.some(r=>r.id===id&&r.kind!=='demo'))await go(id,mid)
}

let stream,refreshId=0,timeout,revamp
function report(text){error.value=text}
async function api(path,data){
  const r=await fetch("/hub/"+path,{method:data?'POST':'GET',headers:{'X-Agent-Hub':'1','Content-Type':'application/json'},
     body:data?JSON.stringify(data):undefined,signal:AbortSignal.timeout(data?.upload?115000:data?.files?.length?70000:25000)})
  if(path==='file'&&r.ok)return r.blob()
  const json=await r.json().catch(()=>{if(data?.upload)throw Error('沒有收到送出確認，請按重試');return {}})
  if(!r.ok)throw Error(json.error||'Hub 沒有完成這個動作，請再試一次')
  return json
}
function bottom(){
  if(article.value)article.value.scrollTop=article.value.scrollHeight
  unreadBelow.value=false
  see()
}
function nearEnd(){let l=article.value;return !l||l.scrollHeight-l.scrollTop-l.clientHeight<90}
function syncPrivate(agent){
  if(agent&&!['dot','duet','muse'].includes(agent))return
  void api('native-history',agent?{agent}:{}).catch(()=>{})
}
function syncOnShow(){if(!document.hidden)syncPrivate()}
function see(){
  if(opening||communityOpen.value||editing.value)return
  const seq=isDM.value?Math.max(0,...items.value.map(m=>m.seq)):items.value.at(-1)?.seq
  if(!document.hidden && document.hasFocus() && room.value?.unread && seq && nearEnd() && !modal.value && !menu.value)
    api("seen",{room:current.value,seq}).catch(()=>{})
}
// Resizing the desk can reflow hundreds of lines. Follow the last message only
// when the reader was already there, never when browsing an earlier passage.
let followTail=true
watch(article,(el,prev,cleanup)=>{
  if(!el)return
  followTail=true
  const observer=new ResizeObserver(()=>{
    if(followTail&&!jump.value&&el===article.value)el.scrollTop=el.scrollHeight
  })
  observer.observe(el)
  cleanup(()=>observer.disconnect())
})
function scrolled(){
  followTail=nearEnd()
  if(followTail){unreadBelow.value=false;see()}
}
async function refresh(force=false){
  const rid=current.value,call=++refreshId
  try{
    const data=await api("state?room="+encodeURIComponent(rid))
    if(call!==refreshId || current.value!==rid)return
    const prev=items.value.at(-1)?.seq, wasNear=nearEnd()
    const old=allMessages.value
    rooms.value=data.rooms.filter(r=>r.kind!=='demo');agents.value=data.agents;trash.value=data.trash||[]
    meta.value={inbox:data.inbox||[],health:data.health||{},outbox:data.outbox||[],storage:data.storage||0}
    if(!room.value&&!opening&&rid)return go(fallback(rooms.value))
    capabilities.value=data.capabilities||{};toolQueue.value=data.toolQueue||[]
    friends.value=data.friends||[]
    guestOrigin.value=data.guestOrigin||'';catalog.value=data.catalog||{};toolTitles.value=data.tools||{};labels.value=data.names||{}
    settings.value=data.settings||settings.value;faces.pictures=data.pictures||{};faces.name=settings.value.name||'';codexSession.value=data.codexSession;claudeSession.value=data.claudeSession;neonSession.value=data.neonSession
    const valid=new Set(data.rooms.flatMap(r=>[...(r.visitors||[]).filter(v=>v.phase==='invited'),...(r.inviteLinks||[])].map(v=>v.id)))
    for(const id of Object.keys(links.value))if(!valid.has(id))delete links.value[id]
    if(!room.value){status.value='ready';items.value=[];return}
    if(people.value.length<2)mode.value='group'
    if(!force&&history.value.length && data.messages.length){
      const first=data.messages[0]
      history.value=old.filter(m=>isDM.value?
        (m.ts-first.ts||(m.timelineSeq??m.seq)-(first.timelineSeq??first.seq)||
          (m.timelinePos??0)-(first.timelinePos??0)||m.seq-first.seq)<0:m.seq<first.seq)
    }else{more.value=data.more;history.value=[]}
    activity.value={typing:data.typing,processing:data.processing}
    items.value=data.messages
    status.value='ready'
    await nextTick()
    if(force || !prev || wasNear && !jump.value)bottom()
    else if(items.value.at(-1)?.seq!==prev)unreadBelow.value=true
  }catch(e){if(call===refreshId){status.value="down";report('連不上 Hub，草稿還在。')}}
}
async function earlier(){
  if(loadingOld.value||!more.value)return
  const rid=current.value
  loadingOld.value=true
  try{
    const d=await api("state?room="+rid+"&before="+allMessages.value[0].seq)
    if(current.value!==rid)return
    const el=article.value,old=el.scrollHeight
    const loaded=new Set(allMessages.value.map(m=>m.id))
    history.value=[...d.messages.filter(m=>!loaded.has(m.id)),...history.value]
    more.value=d.more
    await nextTick()
    el.scrollTop+=el.scrollHeight-old
  }catch(e){report(e.message)}finally{loadingOld.value=false}
}
function close(){modal.value='';menu.value=false;error.value=''}
function leave(){
  if(!opening&&current.value&&initialized){
    drafted.set(current.value,{draft:draft.value,mode:mode.value,files:files.value})
    storeDraft(current.value,draft.value,mode.value)
  }
  initialized=true
  requests.value={};activity.value={}
}
async function go(rid,mid=''){
  if(rid==='sandbox')return
  communityOpen.value=false
  close()
  window.history.replaceState(null,'','#room='+encodeURIComponent(rid))
  if(rid)try{localStorage.setItem('hub.lastRoom',rid)}catch{}
  leave()
  current.value=rid
  if(rid)syncPrivate(rid)
  void checkPending(rid)
  files.value=drafted.get(rid)?.files||[]
  draft.value=(drafted.get(rid)??read(rid)).draft||''
  mode.value=(drafted.get(rid)??read(rid)).mode||'group'
  items.value=[];history.value=[];more.value=false;resetReply();jump.value=mid
  await refresh(true)
  if(mid)await locate(mid)
}
async function locate(mid){
  const rid=current.value
  while(more.value && !allMessages.value.some(m=>m.id===mid) && !loadingOld.value){
    const length=allMessages.value.length
    await earlier()
    if(rid!==current.value||allMessages.value.length===length)break
  }
  jump.value=mid
  await nextTick()
  document.getElementById("m"+mid)?.scrollIntoView({block:'center'})
  clearTimeout(revamp);revamp=setTimeout(()=>jump.value='',2100)
}
function dialog(key){
  menu.value=false;error.value='';modal.value=key
  nextTick(()=>{nameBox.value?.focus()})
}
const codexModels=ref({})
const claudeModels=ref({}),loadingClaude=ref(false),claudeProblem=ref('')
async function loadClaude(){
  if(loadingClaude.value)return
  loadingClaude.value=true;claudeProblem.value=''
  try{claudeModels.value=await api('claude-models',{})}
  catch(e){claudeProblem.value=e.message}
  finally{loadingClaude.value=false}
}
watch(()=>modal.value==='room'&&!!form.value.policy?.claude,active=>{if(active)void loadClaude()})
function edit(fresh,section){
  form.value=fresh?{name:'',policy:{},preset:'custom',model:'gpt-6.1-terra',effort:'medium'}:
    {name:room.value.name,room:current.value,rev:room.value.rev,preset:room.value.preset,model:room.value.model,effort:room.value.effort,
     policy:JSON.parse(JSON.stringify(room.value.policy)),archived:!!room.value.archived}
  form.value.claudeModel=(!fresh&&room.value.claudeModel)||'default'
  form.value.claudeEffort=(!fresh&&room.value.claudeEffort)||'default'
  form.value.neonEffort=(!fresh&&room.value.neonEffort)||catalog.value.neon.defaultEffort
  form.value.section=section||assign(layout.value,fresh?{id:'new',kind:'group'}:room.value)
  dialog('room')
  api('codex-models',{}).then(x=>codexModels.value=x).catch(e=>report(e.message))
}
async function save({archive,capacity}){
  if(busy.value)return
  busy.value=true
  try{
    const {section,blocked,shortcutKey,...details}=form.value
    if(blocked&&!details.room)details.initialBlocks=Object.fromEntries(Object.entries(blocked).filter(([a])=>details.policy[a]))
    if(!details.policy.codex){delete details.model;delete details.effort}
    if(!details.policy.claude){delete details.claudeModel;delete details.claudeEffort}
    if(!details.policy.neon)delete details.neonEffort
    const res=await api('class',{action:'edit',...details,archived:archive,capacity})
    if(shortcutKey&&Object.keys(details.policy).length===1&&details.policy[shortcutKey]&&!capacity){
      agentRooms.value={...agentRooms.value,[shortcutKey]:res.id}
      try{localStorage.setItem(agentRoomKey,JSON.stringify(agentRooms.value))}catch{}
    }
    move(res.id,section)
    showArchive.value=false
    await go(archive?fallback(rooms.value,[res.id]):res.id)
    if(details.fork&&current.value===res.id&&items.value[0]){replying(items.value[0]);toast('已建立分支')}
    if(res.links?.length){
      res.links.forEach(cacheLink)
      dialog('visitors')
    }
  }catch(e){report(e.message)}finally{busy.value=false}
}
const linked=a=>a==='dot'?!!dotBridge.value.enabled:!!nativeOf(a).enabled
function connect(a='dot'){selected.value=a;dialog('connect')}
function setMode(v){mode.value=v;if(v==='blind'&&quote.value?.author!=='me')resetReply();composer.value?.focus()}
function focus(){nextTick(()=>{if(!communityOpen.value)composer.value?.focus()})}
function toggle(a){
  if(targets.value.includes(a)){
    draft.value=omitMember(draft.value,a,available.value)
  }else draft.value='@'+(a==='claude'?'Claude':names(a))+' '+draft.value
  focus()
}
function replying(m){
  if(m.author!=='me'&&mode.value==='blind')setMode('group')
  dispatch({action:{id:'reply'},message:m})
  if(!isDM.value && people.value.includes(m.author)&&!targets.value.length)toggle(m.author)
  focus()
}
function newChannel(){form.value={name:'',description:'',participation:'passive',roundLimit:1};dialog('newChannel')}
async function createChannel(){
  if(busy.value||!form.value.name?.trim())return
  busy.value=true
  try{
    const result=await api('channels',{action:'create',name:form.value.name,description:form.value.description,participation:form.value.participation,roundLimit:form.value.roundLimit})
    await go(result.id)
  }catch(e){report(e.message)}finally{busy.value=false}
}
const attempts=new Map(),returned=new Map()
const awaiting=m=>meta.value.inbox.some(i=>i.kind==='issue'&&i.mid===m.id)
async function settle(m){
  // 已另外送出，原本那筆不必再列為待處理。這一步失敗也不影響送出，可自行略過。
  for(const a of unsent(m))await api('class',{action:'dismiss',room:m.room,id:m.id,agent:a,state:m.status[a]}).catch(()=>{})
}
// The first private chat that cannot take a message now. A message to several people still goes to the others.
const unlinked=list=>list.find(a=>['dot','duet','muse'].includes(a)&&!linked(a))||
  (list.length===1&&list[0]==='dot'&&!dotOnline.value?'dot':'')
async function retry(m){
  if(busy.value||sending.value||!retryable(m)||!awaiting(m))return
  const rid=m.room,group=isGroup.value,to=Object.keys(m.status)
  if(group&&mentions(m.body).has('all')&&(to.length!==people.value.length||to.some(a=>!people.value.includes(a)))){
    report('聊天室成員已變動，請放回輸入框確認收件人。');return
  }
  const away=unlinked(to)
  if(away){connect(away);report(names(away)+' 沒有連線，這則還沒有重送。連上後再試一次。');return}
  // 沒收到回應時再按一次仍沿用同一個識別碼，不會送成兩則。
  const id=attempts.get(m.id)||crypto.randomUUID().replaceAll('-','')
  attempts.set(m.id,id)
  busy.value=true;error.value=''
  try{
    await api(group?'class':'send',{room:rid,id,body:m.body,mode:'group',parent:null,files:[],
      ...(group?{rev:room.value.rev,action:'send',requests:{}}:{})})
    attempts.delete(m.id)
    await settle(m)
    if(current.value===rid){await refresh();if(current.value===rid)bottom()}
  }catch(e){report(e.message)}finally{busy.value=false}
}
function putBack(m){
  const text=putBackText(m),kept=!!draft.value.trim(),next=joinDraft(draft.value,text)
  if(!text)return
  if(next===null)return report('輸入框放不下這段文字，草稿沒有更動。')
  if(!kept)mode.value='group'
  if(kept&&next!==draft.value)toast('已接在草稿後面')
  draft.value=next
  returned.set(m.room,{m,text})
  focus()
}
async function send(){
  if(!canSend.value)return
  const away=demo.value||isChannel.value||mode.value==='blind'?'':unlinked(targets.value)
  if(away){connect(away);report(names(away)+' 沒有連線，訊息還在輸入框。連上後再送出。');return}
  presence.stop()
  const group=isGroup.value, channel=isChannel.value
  const data={room:current.value,body:draft.value,mode:mode.value,parent:quote.value?.id||null,...(group?{rev:room.value.rev,action:'send',requests:requests.value}:{})}
  const chosen=files.value
  const key=JSON.stringify([data,chosen.map(x=>x.key)])
  if(pendingByRoom.get(data.room)?.key!==key)pendingByRoom.set(data.room,{key,id:crypto.randomUUID().replaceAll('-','')})
  const id=pendingByRoom.get(data.room).id
  busyRooms.value[data.room]=true;delete failed.value[data.room];error.value=''
  try{
    const result=channel?await api('channels',{action:'post',room:data.room,id,text:data.body,participation:room.value.participation,members:people.value,roundLimit:room.value.roundLimit})
       :await submit(data.room,'',chosen,id,parts=>api(group?'class':'send',{...data,...parts}))
    pendingByRoom.delete(data.room)
    if(result.cancelled)return
    const back=returned.get(data.room)
    if(back&&data.body.includes(back.text)){returned.delete(data.room);await settle(back.m)}
    if(data.room===current.value){
      if(files.value===chosen)files.value=[]
      requests.value={}
      if(draft.value===data.body&&!result.alreadyPosted){draft.value='';resetReply()}
      await refresh();if(data.room===current.value){bottom();focus()}
      if(result.alreadyPosted)report('上次已經送出，沒有重複傳送。')
    }else if(drafted.get(data.room)?.draft===data.body&&!result.alreadyPosted){drafted.delete(data.room);forget(data.room)}
  }catch(e){failed.value[data.room]=e.message||'傳送失敗，請再試一次';if(data.room===current.value)report(failed.value[data.room])}
  finally{delete busyRooms.value[data.room]}
}
async function reveal(m){
  try{
    await api("reveal",{id:m.id})
    if(history.value.length){await refresh(true);await locate(m.id)}
    else await refresh()
  }catch(e){report(e.message)}
}
async function copy(m){
  try{await navigator.clipboard.writeText(m.body);flash.value=m.id;clearTimeout(timeout);timeout=setTimeout(()=>flash.value='',1300)}
  catch{report('無法使用剪貼簿，請直接選取文字。')}
}
// 訊息下方只放現在用得到的動作，其餘放在「更多」。
function acts(m){
  const list=[],status=m.status||{},several=Object.keys(status).length>1
  const add=(label,run,more={})=>list.push({label,run,...more})
  const to=a=>several?' '+names(a):''
  for(const [a,s] of Object.entries(status)){
    const check={title:'只查看最新一輪，不會重送'}
    if(s==='dot_queue')add('取消'+to(a),()=>dotAction({cancel:m.id}))
    if(s==='native_queue')add('取消'+to(a),()=>nativeAction(a,{cancel:m.id}))
    if(s==='dot_uncertain'&&dotBridge.value.enabled)add('核對'+to(a),()=>dotAction({readPair:m.id}),{...check,off:!dotOnline.value})
    if(s==='native_uncertain'&&nativeOf(a).enabled)add('核對'+to(a),()=>nativeAction(a,{readPair:m.id}),check)
  }
  if(m.mode==='blind'&&m.author==='me'){
    if(!m.shown)add('揭曉回答',()=>reveal(m),{title:'只有你看得到'})
    if(!demo.value)add(m.shown?'並排比較':'匿名比較',()=>compare(m),{title:m.shown?'':'會揭曉這一輪的回答'})
  }
  if(!room.value.archived&&unsent(m).length){
    if(!isChannel.value&&retryable(m)&&awaiting(m))add('重試',()=>retry(m),{off:sending.value,title:'再送一次原文'})
    add('放回輸入框',()=>putBack(m),{free:true,title:'只填入文字，不會送出'})
  }
  if(m.author==='me'&&Object.values(status).some(v=>['failed','interrupted'].includes(v)))add('重試或改問',()=>openPanel('forward',m),{free:true})
  return list
}
function extras(m){
  const list=[],add=(label,run)=>list.push({label,run})
  if(m.room!==current.value)return list
  if(!isChannel.value&&!room.value.archived)add('回覆',()=>{close();replying(m)})
  if(m.body)add('複製文字',async()=>{await copy(m);if(flash.value===m.id){close();toast('已複製')}})
  return list
}
function facts(m){
  const i=m.info||{}
  return [['時間',m.estimatedTime?'原生介面未提供':new Date(m.ts).toLocaleString('zh-TW',{hour12:false})],
    ['來源',m.localCopy?'從官方 App 補入':''],
    ['模型',i.tokens&&[i.model,m.author==='neon'?'':i.effort].filter(Boolean).join('，')],
    ['用量',i.tokens&&i.tokens.toLocaleString()+' tokens'+(i.turn?'，第 '+i.turn+' 輪':'')],['使用工具',i.tools?.join('、')]].filter(x=>x[1])
}
const sites={search:'Bing',papers:'Crossref',openai_docs:'OpenAI 官方文件'}
// One bell for messages from other apps and for things that wait on the owner.
const alerts=computed(()=>(socialCounts.value?.total||0)+todo.value)
const alertsLabel=computed(()=>['通知',socialCounts.value?.total&&socialCounts.value.total+' 則未讀',todo.value&&todo.value+' 件待處理'].filter(Boolean).join('，'))
function openAlerts(){
  if(socialCounts.value&&(socialCounts.value.total||!todo.value))notifications()
  else openPanel('inbox')
}
const waiting=computed(()=>toolQueue.value.filter(q=>q.room!==current.value))
const titles={newChannel:'新增共享頻道',channelInfo:'使用方式',connect:'Agent 連線',profile:'稱呼與授權',capabilities:'工具權限',permissions:'@ 權限',visitors:'成員與邀請',usage:'工作階段與用量',organize:'整理聊天室'}
const heading=computed(()=>modal.value==='room'?form.value.room?'管理聊天室':'新增聊天室':titles[modal.value])
function keys(e){
  if(document.querySelector('dialog[open]'))return
  if(communityOpen.value&&!modal.value){if(menu.value&&e.key==='Escape')menu.value=false;return}
  if(editing.value){if(e.key==='Escape')cancelLayout();return}
  if(modal.value==='trash'){
    if(e.key==='Escape'){e.preventDefault();removal.value?.back()}
    return
  }
  if((e.ctrlKey||e.metaKey)&&e.key.toLowerCase()==='k'){e.preventDefault();openPanel('find')}
  if(e.key==='Escape'){if(modal.value||menu.value)close();else resetReply()}
}
const unreadCount=computed(()=>meta.value.inbox.filter(i=>i.kind!=='issue').length+rooms.value.reduce((n,r)=>n+(r.archived||r.kind==='demo'?0:r.notifyUnread??r.unread??0),0))
// Desktop already adds social notifications to the taskbar total. Only
// combine them for the in-window navigation, never send them back twice.
const navUnread=computed(()=>unreadCount.value+(socialCounts.value?.total||0))
const menuLabel=computed(()=>'開啟選單'+(navUnread.value?'，'+navUnread.value+' 則未讀':''))
// The desktop host only accepts a count and connection state. Never forward chat contents.
watch([unreadCount,status],([count,state])=>{
  window.chrome?.webview?.postMessage?.('hub-v1:'+state+':'+count)
},{immediate:true,flush:'post'})
watch(unreadCount,(n,prev)=>{if(!opening&&sound.value&&n>prev)beep()})
watch(unreadCount,n=>{
  if(n)navigator.setAppBadge?.(n)?.catch(()=>{})
  else navigator.clearAppBadge?.()?.catch(()=>{})
  const icon=document.querySelector('link[rel=icon]')
  if(icon)icon.href=n?'/unread.svg':'/orbit.svg'
},{immediate:true})
onMounted(async()=>{
  syncOnShow()
  window.addEventListener('focus',syncOnShow)
  document.addEventListener('visibilitychange',syncOnShow)
  window.addEventListener('focus',see)
  document.addEventListener('keydown',keys);document.addEventListener('visibilitychange',see);window.addEventListener('resize',measure)
  const {id,mid}=restoreInitial()
  await refresh(true)
  opening=false
  if(rooms.value.some(r=>r.id===id&&r.kind!=='demo'&&(!r.archived||mid)))await go(id,mid)
  else await go(fallback(rooms.value))
  window.addEventListener('hashchange',deepLink)
  stream=new EventSource('/events')
  stream.onmessage=()=>{beat.value++;refresh()}
  stream.onerror=()=>{status.value="down"}
  stream.onopen=()=>{status.value="ready";error.value=''}
})
onUnmounted(()=>{
  window.removeEventListener('focus',syncOnShow)
  document.removeEventListener('visibilitychange',syncOnShow)
  window.removeEventListener('hashchange',deepLink)
  clearTimeout(trashTimer)
  window.removeEventListener('focus',see)
  stream?.close()
  document.removeEventListener('keydown',keys)
  document.removeEventListener('visibilitychange',see);window.removeEventListener('resize',measure)
})
</script>
<template>
<div ref="frame" class="hub-frame modern" :class="{designing:editing,communal:communityOpen,tight:appearance.dense,slim:directoryHidden&&!editing&&!communityOpen}" :style="{'--desk-hue':palette[appearance.tint]}">
  <div class="owner-rail" :inert="!!modal||editing" aria-label="工作區">
    <button class="rail-home" title="聊天" aria-label="聊天" :class="{here:!communityOpen&&!quickAgents.some(a=>a.room?.id===current)}" @click="goHome"><img src="/orbit.svg" alt=""/></button>
    <button v-if="isLocal" title="社群" aria-label="社群" :class="{here:communityOpen}" @click="showCommunity('')"><Users/></button>
    <button class="rail-inbox" :title="alertsLabel" :aria-label="alertsLabel" @click="openAlerts"><Bell/><b v-if="alerts" aria-live="polite">{{alerts>99?'99+':alerts}}</b></button>
    <i></i>
    <AgentShortcuts ref="agentRail" :entries="quickAgents" :current="communityOpen?'':current" @choose="chooseAgent" @feedback="toast"/>
    <div></div>
    <button class="rail-settings" :title="'設定與工具'+(trouble?' · '+trouble:'')" aria-label="開啟設定與工具" @click="openPanel()"><Settings2/><span v-if="trouble" class="rail-dot"></span></button>
  </div>
<div v-if="!settings.ready" class="veil first-run"><section class="dialog" role="dialog" aria-modal="true" aria-label="開始使用 Agent Hub">
  <Welcome first :api="api" :beat="beat" @changed="refresh()" @done="welcomed"/></section></div>
<div class="shell" :class="{open:menu}" :inert="!settings.ready">
  <div v-if="menu" class="cover" @click="close"></div>
  <aside :inert="modal==='trash'||modal==='workspace'">
    <div class="brand narrow-only"><img src="/orbit.svg" alt=""><span>Agent Hub</span><ThemeSwitch/>
      <button class="mobile icon" title="關閉選單" @click="menu=false"><X/></button>
    </div>
    <div class="find-row chat-nav">
      <button class="search" title="搜尋（Ctrl K）" aria-label="搜尋" @click="openPanel('find')"><Search/>搜尋對話</button>
      <button class="new-chat" title="新增聊天室" aria-label="新增聊天室" @click="edit(true)"><SquarePen/></button>
    </div>
    <div class="shortcuts narrow-only">
      <button @click="openPanel('inbox')"><Bell/>待處理<b v-if="todo">{{todo}}</b></button>
      <button @click="openPanel('saved')"><Bookmark/>收藏</button>
      <button v-if="isLocal" @click="showCommunity('')"><Users/>社群</button>
      <button @click="agentRail?.manage()"><MessagesSquare/>Agent</button>
    </div>
    <nav>
      <CommunityDirectory ref="communityDirectory" class="community-nav" v-if="isLocal&&status==='ready'" :collapsed="!communityOpen&&layout.collapsed.includes('community')" @enter="showCommunity"/>
      <div class="chat-nav">
        <SocialInbox ref="socialView" :api="api" :collapsed="layout.collapsed.includes('social')" :tasks="todo" @toggle="fold('social')" @summary="socialCounts=$event" @tasks="openPanel('inbox')" @feedback="toast"/>
        <section v-for="s in directoryRows" :key="s.id" :data-section="s.id">
          <div class="label">
            <button class="fold" :aria-expanded="!s.closed" @click="fold(s.id)"><ChevronRight/><span class="crop">{{s.name}}</span><b v-if="s.closed&&s.unread">{{s.unread}}</b></button>
            <button v-if="layout.orders?.[s.id]" class="icon" title="恢復最近訊息排序" @click="rowDrag.reset(s.id)"><RotateCcw/></button>
            <button v-if="s.id!=='direct'" class="icon" @click="edit(true,s.id)" :title="'在「'+s.name+'」新增聊天室'"><Plus/></button>
          </div>
          <template v-if="!s.closed">
            <div v-for="r in s.list" :key="r.id" class="room-row" :draggable="s.list.length>1" :data-move-id="r.id"
              :class="{moving:dragging?.id===r.id,insertAbove:dragging?.target===r.id&&!dragging.after,insertBelow:dragging?.target===r.id&&dragging.after}"
              @dragstart="rowDrag.begin($event,s,r)" @dragover="rowDrag.over" @drop="rowDrag.drop" @dragend="rowDrag.end"
              @touchstart="rowDrag.startTouch($event,s,r)" @touchmove="rowDrag.moveTouch" @touchend="rowDrag.finishTouch" @touchcancel="rowDrag.end"
              @click.capture="rowDrag.click" @keydown.alt.up.prevent="rowDrag.step(s,r.id,-1)" @keydown.alt.down.prevent="rowDrag.step(s,r.id,1)">
              <ChatRow :room="r" :line="lines[r.id]" :chosen="!communityOpen&&current===r.id" :pinned="layout.pins.includes(r.id)" :muted="isMuted(r)" :tone="warned(r)" @click="communityOpen?shortcut(r.id):go(r.id)"/>
              <button v-if="r.kind==='group'" class="remove-room" :aria-label="'刪除聊天室 '+r.name" title="刪除聊天室" @click="openTrash(false,r)"><Trash2/></button>
            </div>
            <button v-if="!s.list.length&&s.id!=='direct'" class="vacant" @click="s.id==='rooms'?edit(true):dialog('organize')">{{s.id==='rooms'?'新增聊天室':'移入聊天室'}}</button>
          </template>
        </section>
        <section v-if="settings.agreed?.direct||channels.length" data-section="shared-channels">
          <div class="label">
            <button class="fold" :aria-expanded="!layout.collapsed.includes('shared-channels')" @click="fold('shared-channels')"><ChevronRight/><span class="crop">共享頻道</span></button>
            <button v-if="layout.orders?.['shared-channels']" class="icon" title="恢復預設排序" @click="rowDrag.reset('shared-channels')"><RotateCcw/></button>
            <button class="icon" title="新增共享頻道" @click="newChannel"><Plus/></button>
          </div>
          <template v-if="!layout.collapsed.includes('shared-channels')">
            <div v-for="r in channels" :key="r.id" class="room-row" :draggable="channels.length>1" :data-move-id="r.id"
              :class="{moving:dragging?.id===r.id,insertAbove:dragging?.target===r.id&&!dragging.after,insertBelow:dragging?.target===r.id&&dragging.after}"
              @dragstart="rowDrag.begin($event,channelSection,r)" @dragover="rowDrag.over" @drop="rowDrag.drop" @dragend="rowDrag.end"
              @touchstart="rowDrag.startTouch($event,channelSection,r)" @touchmove="rowDrag.moveTouch" @touchend="rowDrag.finishTouch" @touchcancel="rowDrag.end"
              @click.capture="rowDrag.click" @keydown.alt.up.prevent="rowDrag.step(channelSection,r.id,-1)" @keydown.alt.down.prevent="rowDrag.step(channelSection,r.id,1)">
              <ChatRow :room="r" :line="lines[r.id]" :chosen="!communityOpen&&current===r.id" :muted="isMuted(r)" @click="communityOpen?shortcut(r.id):go(r.id)"/>
            </div>
            <button v-if="!channels.length" class="vacant" @click="newChannel">新增共享頻道</button>
          </template>
        </section>
        <section v-if="archived.length">
          <div class="label"><button class="fold" :aria-expanded="showArchive" @click="showArchive=!showArchive"><ChevronRight/><span class="crop">已封存</span></button></div>
          <template v-if="showArchive">
            <div v-for="r in archived" :key="r.id" class="room-row">
              <ChatRow :room="r" :line="lines[r.id]" :chosen="current===r.id" @click="go(r.id)"/>
              <button v-if="r.kind==='group'" class="remove-room" :aria-label="'刪除聊天室 '+r.name" title="刪除聊天室" @click="openTrash(false,r)"><Trash2/></button>
            </div>
          </template>
        </section>
      </div>
    </nav>
    <footer :class="{quiet:!trouble}"><Face class="narrow-only" who="me"/><span class="who"><span class="narrow-only">{{names('me')}}</span><button v-if="trouble" class="trouble crop" @click="openPanel('health')"><TriangleAlert/>{{trouble}}</button><button v-else class="hub-presence" @click="openPanel('health')" title="查看 Agent 狀態"><i :class="{online:status==='ready'}"/>{{status==='ready'?'已連線':status==='down'?'已離線':'連線中'}}</button></span><button title="設定與工具" class="icon narrow-only" @click="openPanel()"><Settings2/></button></footer>
  </aside>
  <ColumnSplit v-if="!editing" side="directory" :width="widths.directory" :range="limits.directory" :closed="listFolded" label="清單寬度"
    @size="w=>sizeColumn('directory',w)" @keep="w=>keepColumn('directory',w)" @cancel="dropColumn" @reset="resetColumn('directory')">
    <button v-if="listFolds" class="directory-handle" :title="directoryHidden?'展開聊天清單':'收合聊天清單'" :aria-label="directoryHidden?'展開聊天清單':'收合聊天清單'" :aria-expanded="!directoryHidden" @click="directoryHidden=!directoryHidden"><ChevronRight/></button>
  </ColumnSplit>
  <ColumnSplit v-if="infoShown&&!editing" side="details" :width="widths.details" :range="limits.details" label="資訊欄寬度"
    @size="w=>sizeColumn('details',w)" @keep="w=>keepColumn('details',w)" @cancel="dropColumn" @reset="resetColumn('details')"/>
  <OwnerCanvas :room="room" :online="!!guestOrigin" :rooms="rooms" :channels="channels" :names-for="names" :marks="deskMarks" :todo="todo"
    @go="shortcut" @mention="deskMention" @people="dialog('visitors')" @community="showCommunity" @panel="openPanel" @locate="locate" @feedback="toast">
  <main v-if="room" :inert="modal==='trash'||modal==='workspace'">
    <header>
      <button class="mobile icon menu-open" @click="menu=true" title="開啟選單" :aria-label="menuLabel"><Menu/><b v-if="navUnread">{{navUnread>99?'99+':navUnread}}</b></button>
      <button class="roomtitle" :title="demo?'':isDM?'連線設定':isChannel?'管理頻道':'管理聊天室'" @click="changing(room)">
        <RoomIcon :room="room"/>
        <span class="lines"><strong class="crop">{{room.name}}</strong><small class="crop" :class="'is-'+roomState.tone"><i v-if="isDM"></i>{{subtitle}}</small></span>
      </button>
      <button v-if="appearance.grid.length&&!editing" class="icon desk-zoom" :title="fullChat?'顯示元件':'專注聊天'" @click="fullChat=!fullChat"><PanelRight/></button>
      <button v-if="room.branch" class="icon" :title="'回到分支來源「'+(rooms.find(r=>r.id===room.branch.origin)?.name||'')+'」'" @click="go(room.branch.origin,room.branch.anchor)"><GitBranch/></button>
      <button v-if="guestOrigin&&isGroup&&!room.archived" class="icon invite" title="成員與邀請" @click="dialog('visitors')"><UserPlus/></button>
      <button v-if="allowDetails" class="icon info-trigger" :title="detailsOpen?'隱藏對話資訊':'顯示對話資訊'" :aria-expanded="detailsOpen" @click="detailsOpen=!detailsOpen"><PanelRight/></button>
      <button v-if="!demo" class="icon" title="聊天室選單" @click="openPanel('room')"><Ellipsis/></button>
    </header>
    <div v-if="notice" class="notice"><span>{{notice.text}}</span><button v-for="[label,run] in notice.acts" :key="label" :disabled="busy" @click="run">{{label}}</button></div>
    <div ref="article" class="thread" @scroll.passive="scrolled">
      <section v-if="!items.length" class="empty">
        <div v-if="isGroup&&people.length" class="faces">
          <button v-for="a in people" :key="a" :title="'提及 '+names(a)" :aria-pressed="targets.includes(a)" @click="toggle(a)"><Face :who="a"/>{{names(a)}}</button>
        </div>
        <RoomIcon v-else :room="room"/>
        <h1>{{room.name}}</h1>
        <p>{{isChannel?room.description||'還沒有貼文':isDM||demo?'還沒有訊息':mode==='blind'?'每位分開回答，由你揭曉':people.length?'點頭像或輸入 @，選擇要問誰':room.visitors?.length?'只有你和朋友看得到':'只有你看得到'}}</p>
        <button v-if="isGroup&&!people.length" class="text" @click="edit(false)">加入 Agent</button>
      </section>
      <div v-else class="log">
        <button v-if="more" class="text earlier" @click="earlier" :disabled="loadingOld">{{loadingOld?'載入中…':'較早的訊息'}}</button>
        <template v-for="(m,i) in allMessages" :key="m.id">
          <div v-if="flow[i].day&&!m.estimatedTime" class="day">{{dateName(m.ts)}}</div>
          <section v-if="m.discussion?.number>1" class="round-divider" :id="'m'+m.id">
            <button class="round-title" @click="locate(m.discussion.root)" title="回到原始提問">{{discussionLabel(m.discussion)}}</button>
            <small v-if="m.quote" class="crop">{{m.quote.body}}</small>
            <div class="foot">
              <span v-for="r in marks[i]" :key="r.kind+r.note" class="receipt" :class="r.tone" :title="r.title">{{r.text}}</span>
              <button v-for="x in acts(m)" :key="x.label" class="act" :disabled="!x.free&&busy||x.off" :title="x.title" @click="x.run()">{{x.label}}</button>
            </div>
          </section>
          <div v-else class="msg" :data-ack="m.canRead?m.id:null" :id="'m'+m.id" :class="{mine:m.author==='me',first:flow[i].first,last:flow[i].last,spot:jump===m.id,picked:picked===m.id}">
            <Face v-if="m.author!=='me'&&flow[i].first" :who="m.author"/>
            <div class="content" @click="tap(m,$event)">
              <div v-if="(m.author!=='me'&&!isDM||m.mode==='blind')&&flow[i].first||m.incoming" class="meta">
                <span v-if="m.author!=='me'&&!isDM">{{names(m.author)}}</span>
                <small v-if="people.includes(m.author)&&!isDM" class="ai-tag">AI</small>
                <time v-if="!m.estimatedTime&&m.author!=='me'&&!isDM&&flow[i].first">{{formatTime(m.ts)}}</time>
                <span v-if="m.mode==='blind'" class="seal"><LockKeyhole/>獨立回答</span><span v-if="m.incoming" class="seal">主動訊息</span>
              </div>
              <div class="bubble" v-if="m.body!=='〔附件〕'||!m.files?.length||m.quote">
                <button v-if="flow[i].quote" class="quote" @click="locate(m.parent)"><b>{{names(m.quote.author)}}</b>{{m.quote.body}}</button>
                <RichMessage v-if="m.body!==null" :body="m.body"/>
                <div v-else class="locked"><LockKeyhole/>已收到，尚未揭曉</div>
              </div>
              <SharedFile v-for="f in m.files" :key="f.id" :file="f" :fetch-file="getFile"/>
              <ResearchLinks :links="m.info?.links"/>
              <Sources v-if="m.info?.sources" :items="Object.values(m.info.sources)"/>
              <small v-if="m.info?.limited" class="aside">查詢次數已達上限，資料可能不完整</small>
              <Readers :message="m"/>
              <div v-if="m.canPublish" class="aside">只有你看得到 <button class="text" :disabled="busy" @click="operate('publish',{id:m.id})">分享給在場的朋友</button></div>
              <section class="turn-decision" v-for="req in m.toolPending" :key="req.ticket">
                <b>{{names(req.agent)}} 想使用「{{toolTitles[req.cap]}}」</b>
                <small v-if="req.verifyInput" class="caution">查詢內容和原題不同，請先核對。</small>
                <small>{{!req.external?'只會讀取下面的範圍。':req.cap==='page'?'同意後會連到這個公開網址。':'同意後，下面的內容會送到 '+(sites[req.cap]||capabilities[req.cap]?.provider||'外部服務')+'。'}}</small>
                <div v-for="(v,k) in req.arguments" :key="k" class="query-preview" dir="auto">{{k==='query'?'':k+'：'}}{{['docs','images'].includes(req.cap)?'這則訊息的附件摘錄':v}}</div>
                <small>{{names(m.author)}} 提問，只限這一次，{{formatTime(req.until)}} 前有效。</small>
                <div class="moderate">
                  <button :disabled="busy" @click="decideTool(req,'review')">允許，我先看</button>
                  <button v-if="m.activeShared&&m.mode!=='blind'&&!req.reviewOnly" class="flat" :disabled="busy" @click="decideTool(req,'share')">允許並分享</button>
                  <button :disabled="busy" class="flat" title="這一題會停止" @click="decideTool(req,'deny')">拒絕</button>
                </div>
              </section>
              <template v-for="(s,a) in m.status" :key="'check-'+a">
                <section v-if="s==='approval'" class="turn-decision">
                  <b>{{names(m.author)}} 想問 {{names(a)}}</b>
                  <small>可用資料：{{capNames(a)}}</small>
                  <div v-for="(v,k) in m.requests?.[a]" :key="k">
                    <small>{{room.policy[a]?.includes(k)?'這題使用：':'另外申請：'}}{{toolTitles[k]}}</small>
                    <div v-if="v!==true" class="query-preview" dir="auto">{{v}}</div>
                  </div>
                  <small v-if="['search','papers','page','openai_docs'].some(k=>m.requests?.[a]?.[k])">查詢詞或網址會送到公開網站。</small>
                  <small v-if="['dot','duet','muse'].includes(a)">會傳到你的私人對話，回答可能帶有其中的記憶。</small>
                  <small>只限這一題。</small>
                  <div class="moderate">
                    <button :disabled="busy" @click="decide(m,a,'review')">允許，我先看</button>
                    <button :disabled="busy" class="flat" @click="decide(m,a,'share')">允許並分享</button>
                    <button :disabled="busy" class="flat" @click="operate('decline',{id:m.id,agent:a})">拒絕</button>
                    <button class="flat" :disabled="busy" @click="permissions(m.author)">@ 權限</button>
                  </div>
                </section>
              </template>
              <div v-if="showFoot(m,i)" class="foot">
                <span v-if="m.discussion" class="receipt">{{discussionLabel(m.discussion)}}</span>
                <span v-if="isChannel&&!m.parent&&!Object.keys(m.status).length" class="receipt">僅分享，未通知</span>
                <span v-for="r in marks[i]" :key="r.kind+r.note" class="receipt" :class="r.tone" :title="r.title">{{r.text}}</span>
                <button v-for="x in acts(m)" :key="x.label" class="act" :disabled="!x.free&&busy||x.off" :title="x.title" @click="x.run()">{{x.label}}</button>
                <span v-if="onlyMe(m)">只有你看得到</span>
                <span v-if="m.edited&&!m.deleted">已編輯</span>
                <Pin v-if="m.pinned" aria-label="已釘選"/><Bookmark v-if="m.folder" :aria-label="'收藏在 '+m.folder"/>
                <time v-if="!m.estimatedTime&&(m.author==='me'||isDM||!flow[i].first)">{{formatTime(m.ts)}}</time>
              </div>
              <div class="ops" v-if="m.body!==null&&!demo">
                <button v-if="!isChannel&&!room.archived" @click="replying(m)" title="回覆"><Reply/></button>
                <button @click="copy(m)" title="複製"><Check v-if="flash===m.id"/><Copy v-else/></button>
                <button @click="actionSource(m)" title="更多"><Ellipsis/></button>
              </div>
            </div>
          </div>
        </template>
      </div>
    </div>
    <div class="dock" v-if="!room.archived" @input="presence.edit" @focusout="presence.blur">
      <button v-if="waiting.length" class="jump-approval" @click="go(waiting[0].room,waiting[0].mid)">
        {{waiting.length>1?waiting.length+' 個工具申請等你確認':names(waiting[0].agent)+' 想使用「'+toolTitles[waiting[0].cap]+'」，等你確認'}}<ChevronRight/>
      </button>
      <RoomActivity v-if="isGroup" :typing="activity.typing" :processing="activity.processing"/>
      <button v-if="unreadBelow" class="newmsg" @click="bottom"><ChevronDown/>新訊息</button>
      <div v-if="error && !modal" class="warn" role="alert">{{error}}<button title="關閉" @click="error=''"><X/></button></div>
      <div v-if="resumeHint&&!files.length&&!isChannel" class="hint">上次的附件沒有傳完，選回相同檔案再送出就會接續。</div>
      <UploadProgress v-if="upload&&upload.room===current&&(sending||files.length)" :state="upload" :controls="controls" @retry="send" @dismiss="upload=null;error=''"/>
      <button v-else-if="upload&&sending" class="text" @click="go(upload.room)">回到上傳中的聊天室</button>
      <div v-if="blocked" class="warn direct-block" role="alert">
        <span>{{blocked.agents.map(names).join('、')}} 目前只能收文字，{{blocked.files&&blocked.quote?'附件和引用':blocked.files?'附件':'引用'}}送不出去</span>
        <button v-if="blocked.files" :disabled="sending" @click="dropFiles">移除附件</button>
        <button v-if="blocked.quote" @click="dropQuote">移除引用</button>
      </div>
      <MessageBox v-if="isChannel" ref="composer" v-model="draft" :context="current" text-only label="貼文"
        :members="['free','mention'].includes(room.participation)?available:[]" :placeholder="channelMode.placeholder" :busy="sending" :disabled="!canSend" @send="send"/>
      <MessageBox v-else :voice="isGroup" @voice="file=>add([file])" ref="composer" v-model="draft" :mode="mode" :context="current" :members="available" :busy="sending" :disabled="!canSend"
        :placeholder="isDM?'傳訊息給 '+room.name:mode==='blind'?'@ 至少兩位':'輸入訊息'"
        :files="files" :notice="fileNotice"
        @paste="paste" @pick="pick" @drop="drop" @remove="remove" @send="send" @mode="setMode">
        <div v-if="quote" class="quoted"><Reply/><span class="crop"><b>{{names(quote.author)}}</b>{{quote.body}}</span><button class="icon" title="取消引用" @click="resetReply"><X/></button></div>
        <template #tools><TurnTools v-if="isGroup&&people.length" compact :key="current" v-model="requests" :busy="sending" :targets="targets"
          :members="capabilityMembers" :tools="toolTitles" @mention="a=>toggle(a.id)"/></template>
      </MessageBox>
      <div v-if="hint" class="hint">{{hint}}</div>
    </div>
  </main>
  <main v-else-if="status==='ready'" class="hub-empty">
    <button class="mobile icon menu-open" title="開啟選單" :aria-label="menuLabel" @click="menu=true"><Menu/><b v-if="unreadCount">{{unreadCount>99?'99+':unreadCount}}</b></button>
    <img src="/orbit.svg" width="44" alt=""><p>選擇一個聊天室，或建立新的</p>
    <button class="primary" @click="edit(true)">新增聊天室</button>
  </main>
  <main v-else class="loading">{{status==='down'?'連不上 Agent Hub':'連線中…'}}<button v-if="status==='down'" @click="refresh(true)">重新連線</button></main>
  </OwnerCanvas>
  <CommunitySurface v-if="isLocal" ref="communityView" :catalog="catalog" :notifications="socialCounts" @notifications="notifications()" @directory="menu=true" @back="backToChat"/>
  <RoomDetails v-if="allowDetails&&detailsOpen" :room="room" :online="!!guestOrigin" :guests="joined" :agents="people" :targets="targets" :marks="deskMarks" :names="names" :status="agentState"
    :inert="!!modal" @dismiss="detailsOpen=false" @panel="openPanel" @manage="changing(room)" @members="dialog('visitors')" @mention="deskMention" @locate="locate"/>
  <div v-if="trashNotice&&(!modal||(modal==='trash'&&trashEntry.after&&!trashNotice.undo.length))" class="trash-toast" role="status" :class="{above:!!modal}">
    <span>{{trashNotice.text}}</span>
    <button v-if="trashNotice.undo.length" :disabled="busy" @click="manageTrash('restoreRooms',trashNotice.undo)"><RotateCcw/>復原</button>
    <button aria-label="關閉通知" @click="trashNotice=null"><X/></button>
  </div>
  <div v-if="modal==='trash'" class="veil" @click.self="!busy&&close()">
    <RoomTrash ref="removal" :key="trashEntry.after||'initial'" :entry="trashEntry" :rooms="rooms" :trash="trash" :busy="busy"
      @run="manageTrash" @close="close" @clear="error=''">
      <div v-if="error" class="warn" role="alert">{{error}}</div>
    </RoomTrash>
  </div>
  <div v-else-if="modal==='workspace'" class="veil" :class="{conceal:panel==='compare'}" @click.self="close">
    <WorkspacePanel :key="panelRun" :view="panel" :room="room" :rooms="rooms" :source="source" :history="allMessages" :templates="templates"
      :design-target="communityOpen?(communityDirectory?.canDesign?'社群空間':''):'聊天'"
      :meta="{...meta,sound}" :community="isLocal" :social="socialCounts" :agents="agents" :tools="toolTitles" :names="names" :status="agentState" :api="api" :error="error" :failed="failed" :trash="trash.length" :online="!!guestOrigin" :extras="extras" :facts="facts"
      @close="close" @go="panelGo" @settings="setting" @sound="toggleSound" @refresh="refresh(true)" @template="template" @remove-template="removeTemplate"
      @open="openPanel" @fork="fork" @prepare="prepare" @archive="removed=>go(removed?fallback(rooms):current)"/>
  </div>
  <div v-else-if="modal" class="veil" @click.self="close">
    <section class="dialog" :class="{wide:['room','permissions','capabilities'].includes(modal)}" role="dialog" aria-modal="true" :aria-label="heading">
      <div class="dialog-head"><h2>{{heading}}</h2><button title="關閉" class="icon" @click="close"><X/></button></div>
      <button v-if="modal==='room'&&!form.room&&!form.fork&&templates.length" class="text" @click="openPanel('templates')">從範本建立</button>
      <form v-if="modal==='newChannel'" @submit.prevent="createChannel">
        <label>名稱<input ref="nameBox" v-model="form.name" required maxlength="36" placeholder="讀書清單"></label>
        <label>用途（選填）<input v-model="form.description" maxlength="120" placeholder="適合放哪些內容"></label>
        <ChannelMode v-model="form.participation" v-model:limit="form.roundLimit"/>
        <p>Dot、Duet、Muse 都能讀，建立後可調整。朋友看不到。</p>
        <div class="actions"><button type="button" class="flat" @click="close">取消</button><span class="push"></span>
          <button type="submit" class="primary" :disabled="busy||!form.name.trim()">建立</button></div>
      </form>
      <template v-else-if="modal==='channelInfo'">
        <p>{{channelMode.title}} · {{channelMode.detail}}</p>
        <p>{{readers(room)}} 可以讀。只有你新發的貼文能通知成員。點頻道名稱可變更模式。</p>
      </template>
      <AgentConnection v-else-if="modal==='connect'" :agent="selected" :agents="agents" :names="names" :status="agentState" :api="api" :beat="beat"
        @select="a=>{selected=a;error=''}" @changed="refresh()" @history="syncPrivate"/>
      <Welcome v-else-if="modal==='profile'" :api="api" :beat="beat" @changed="refresh()"/>
      <CapabilityCenter v-else-if="modal==='capabilities'" :rooms="rooms" :current="current" :capabilities="capabilities"
        :catalog="catalog" :busy="busy" :queue="toolQueue" @change="changeCapability" @goto="q=>go(q.room,q.mid)"/>
      <RoomEditor v-else-if="modal==='room'" @trash="openTrash(false,room)" :blocked="form.room?room.blocked:form.blocked||{}" :model="form" :catalog="catalog" :tools="toolTitles" :sections="sections" :busy="busy" :models="codexModels" :claude-models="claudeModels" :claude-loading="loadingClaude" :claude-error="claudeProblem" :online="!!guestOrigin" @retry="loadClaude" @submit="save" @close="close"/>
      <MentionSettings v-else-if="modal==='permissions'" :key="current" :people="joined" :selected="permissionGuest" :agents="people" :busy="busy" :saved="savedAccess" :rev="room.rev" @change="savedAccess=''" @save="p=>operate('visitorSettings',p)" @invite="dialog('visitors')" @room="edit(false)"/>
      <Visitors v-else-if="modal==='visitors'" :people="room.visitors" :groups="room.inviteLinks" :agents="room.members" :links="links" :online="!!guestOrigin" :busy="busy" @add="o=>operate('invite',o)" @revoke="id=>operate('revokeLink',{id})" @permissions="permissions" @remove="id=>operate('remove',{id})"/>
      <AgentSessions v-else-if="modal==='usage'" :room="room" :agents="['neon','claude','codex'].filter(a=>people.includes(a))" :sessions="{codex:codexSession,claude:claudeSession,neon:neonSession}" :allowed="capNames" :busy="busy"
        @edit="edit(false)" @reset="a=>operate('reset',{agent:a})"/>
      <RoomOrganizer v-else-if="modal==='organize'" :layout="layout" :rooms="all" @save="organize" @cancel="close"/>
      <div v-if="error" class="warn" role="alert">{{error}}</div>
    </section>
  </div>
</div>
</div>
</template>
