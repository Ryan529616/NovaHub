<script setup>
import {ref,computed,watch,nextTick,onMounted,onUnmounted,defineAsyncComponent} from 'vue'
import {useRailOrder} from './railOrder'
import DailyDesk from './DailyDesk.vue'
import {Compass} from 'lucide-vue-next'
import OwnerCanvas from './OwnerCanvas.vue'
import RoomDetails from './RoomDetails.vue'
import CommunitySurface from './CommunitySurface.vue'
import OwnPage from './OwnPage.vue'
import OwnTools from './OwnTools.vue'
import PhoneAccess from './PhoneAccess.vue'
import GuestAccess from './GuestAccess.vue'
import PageIcon from './PageIcon.vue'
import AgentShortcuts from './AgentShortcuts.vue'
import {agentEntries,directorySections} from './agentSlots'
import {orderRows} from './organize'
import {MessagesSquare,PanelRight,Users,Puzzle,ContactRound} from 'lucide-vue-next'
import {appearance,editing,communityOpen,fullChat,palette,editLayout,cancel as cancelLayout,isLocal} from './desktopLayout'
import {useReplyEdit} from '@advanced-chat/components'
import {Check,ChevronDown,ChevronRight,Plus,Search,Settings2,Ellipsis,Menu,X,Reply,LockKeyhole,Pin,Bell,Bookmark,
 Copy,UserPlus,GitBranch,SquarePen,Trash2,RotateCcw,TriangleAlert} from 'lucide-vue-next'
import Face from './Face.vue'
import {faces} from './faces'
import RoomActivity from './RoomActivity.vue'
import CapabilityCenter from './CapabilityCenter.vue'
import TurnTools from './TurnTools.vue'
import {groupTitles} from './toolGroups'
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
import PersonalMark from './PersonalMark.vue'
import FirstStart from './FirstStart.vue'
import DemoInbox from './DemoInbox.vue'
import {startInInbox,preferInbox} from './inboxStart'
import {english,tr} from './language'
import {eligibleDraftTargets,privatePrompt} from './socialWorkspace'
import {Inbox,ChevronLeft} from 'lucide-vue-next'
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
const friends=ref([]),guestOrigin=ref(''),outside=ref({}),catalog=ref({}),toolTitles=ref({}),labels=ref({}),busy=ref(false),links=ref({}),codexSession=ref(null)
const joined=computed(()=>room.value?.visitors?.filter(p=>p.phase==='joined')||[])
const isGroup=computed(()=>room.value?.kind==='group')
const capNames=a=>groupTitles(room.value?.policy?.[a],capabilities.value,toolTitles.value)||'只有提問文字'
function describe(r){
  const guests=r.visitors?.filter(x=>x.phase==='joined')||[]
  const agentsInRoom=r.members.map(a=>catalog.value[a]?.name||a)
  if(guests.length)agentsInRoom.unshift(guests.length+tr(' 位朋友',guests.length===1?' guest':' guests'))
  const invited=r.visitors?.filter(v=>v.phase==='invited').length
  if(invited)agentsInRoom.push(invited+tr(' 人待加入',' invited'))
  return agentsInRoom.join(tr('、',', '))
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
const privateDrafts=ref(new Map())
const draftOrigins=new Map(),replyOrigins=ref(new Map())
const desk=ref(null),deskPrefs=ref({}),marketStart=ref(null),loadedSettings=ref(false)
const canOpenDesk=computed(()=>isLocal&&settings.value.ready&&!inDemo.value&&!editing.value&&!modal.value&&!selection.value&&!archiveView.value)
const deskStyle=computed(()=>({
 '--daily-font':({system:'system-ui',jhenghei:'"Microsoft JhengHei UI"',serif:'serif'})[deskPrefs.value.font]||'inherit',
 '--daily-scale':(deskPrefs.value.scale||100)/100
}))
function openMarket(origin){marketStart.value=origin||'manage';dialog('extensions')}
function keepSelection(){
 const ctx=selection.value
 selection.value=null
 nextTick(()=>desk.value?.newText(ctx.selection,ctx.title,ctx.site))
}
const peopleStart=ref(null)
function openPeople(id=''){
  peopleStart.value={id,back:socialOpen.value}
  dialog('extensions')
}
// Closing People returns to the inbox it was opened from.
function leaveExtensions(){
  const back=peopleOpen.value&&peopleStart.value.back
  close()
  if(back)showSocial()
}
// People is a page beside the sidebar. The sidebar stays usable and any other button there leaves the page.
const peopleOpen=computed(()=>modal.value==='extensions'&&!!peopleStart.value)
function railClick(e){
  if(rail.suppress(e))return
  if(peopleOpen.value&&!e.target.closest('.rail-people,.rail-home')&&e.target.closest('button'))close()
}
function returnTarget(m){
  if(!m.parent||!m.shown||!m.body||m.body.length>2000||m.deleted)return null
  const target=replyOrigins.value.get(m.parent)
  return target&&target.room===current.value&&target.agent===m.author&&
    destinations.value.some(d=>d.room===target.room&&d.agent===target.agent)?target.origin:null
}
function returnAnswer(m){
  const dest=returnTarget(m)
  if(dest?.desk){
    desk.value?.answer(m.body,dest)
    if(desk.value?.open)replyOrigins.value.delete(m.parent)
    return
  }
  if(dest?.web){
    if(!validSite(dest.site))return toast(tr('原網站已移除。','The original site is no longer available.'))
    reviewText({...dest,answer:m.body})
    if(selection.value)replyOrigins.value.delete(m.parent)
    return
  }
  if(!dest||!window.confirm(tr('只填入原對話的空白草稿，請再自行檢查。','Fill the original empty draft for review.')+'\n'+dest.source+' · '+dest.title+'\n\n'+m.body))return
  if(!socialView.value?.useAnswer(dest,m.body))return toast(tr('原對話已變更或已有草稿，沒有覆寫。','Chat changed or draft occupied. Nothing overwritten.'))
  replyOrigins.value.delete(m.parent)
}
const {sending,upload,controls,submit,resumeHint,checkPending,busyRooms,failed,pendingByRoom,read,forget,save:storeDraft}=useOutgoing(current,draft,mode,privateDrafts.value)
const {files,paste,pick,drop,remove,add}=useFiles(error,sending)
const getFile=id=>api('file',{room:current.value,id})
const showArchive=ref(false), flash=ref(''), jump=ref(''), unreadBelow=ref(false)
const room=computed(()=>rooms.value.find(r=>r.id===current.value))
const communityView=ref(null),communityDirectory=ref(null)
const CommunityDirectory=defineAsyncComponent(()=>import('./CommunityDirectory.vue'))
const socialView=ref(null),socialCounts=ref(null)
const socialOpen=ref(false),dueCount=ref(0)
const WebArchive=defineAsyncComponent(()=>import('./WebArchive.vue'))
const SelectionReview=defineAsyncComponent(()=>import('./SelectionReview.vue'))
const ExtensionHub=defineAsyncComponent(()=>import('./ExtensionHub.vue'))
const extensionDrafts=ref(new Map())
const inDemo=ref(false),desktopInbox=isLocal&&!!window.chrome?.webview?.postMessage
const pendingInbox=ref(false)
const personal=ref({sites:[],opened:[],active:null})
const siteNames={discord:'Discord',telegram:'Telegram'}
const customSites=ref({}),archives=ref([]),archiveView=ref(''),selection=ref(null),selectionView=ref(null)
const archiveSites=computed(()=>personal.value.sites.filter(id=>['discord','telegram'].includes(id)))
const siteName=id=>siteNames[id]||customSites.value[id]?.name
const validSite=id=>typeof id==='string'&&(Object.hasOwn(siteNames,id)||/^site-[a-f0-9]{16}$/.test(id)&&!!customSites.value[id])
let archiveVersion=0
async function fetchArchives(){
 const version=++archiveVersion
 if(!archiveSites.value.length){archives.value=[];return}
 try{
  const result=await api('extensions',{op:'archiveRows'})
  if(version===archiveVersion)archives.value=(result.rows||[]).filter(m=>archiveSites.value.includes(m.source))
 }catch{if(version===archiveVersion)toast(tr('讀取匯入紀錄失敗，請重試。','Cannot load imported history. Try again.'))}
}
watch(()=>archiveSites.value.join('/'),()=>{
 archives.value=archives.value.filter(i=>archiveSites.value.includes(i.source))
 fetchArchives()
})
function manageHistory(site){
 if(modal.value==='extensions')close()
 archiveView.value=archiveSites.value.includes(site)?site:'all'
 fetchArchives()
}
function findArchived(id,key){
 archiveView.value=''
 nextTick(()=>socialView.value?.open('',id,true,key))
}
function reviewText(info){
 if(selection.value||archiveView.value||inDemo.value||!settings.value.ready||!validSite(info.site))return
 if(modal.value==='extensions')close()
 if(modal.value)return
 selection.value={...info,title:info.title||siteName(info.site)}
}
function handBack(text){
 const {site,ticket}=selection.value||{}
 if(!validSite(site)||!ticket||!personal.value.opened.includes(site)){
  selectionView.value?.failed(tr('原分頁已關閉。可以複製草稿。','Original closed. Copy the draft instead.'));return
 }
 window.chrome.webview.postMessage(['hub-handback',site,ticket,text].join(':'))
}
async function stageWeb(d){
 const message=await socialDraft(d)
 if(message)selectionView.value?.failed(message)
 else selection.value=null
}
function personalCommand(site='list'){
  if(!desktopInbox||inDemo.value||site!=='list'&&!validSite(site))return
  window.chrome.webview.postMessage('hub-personal:'+site+':'+(english.value?'en':'zh'))
}
function openPersonal(site){
  if(!desktopInbox||inDemo.value||!settings.value.ready||!validSite(site))return
  if(modal.value==='extensions')close()
  personalCommand(site)
}
function personalStatus({data}){
  if(data?.type==='hub-excerpt-v1'&&typeof data.selection==='string'&&/^[0-9a-f]{32}$/.test(data.ticket)){
    reviewText({site:data.site,ticket:data.ticket,selection:data.selection});return
  }
  if(data?.type==='hub-handback-v1'&&selection.value?.ticket===data.ticket){
    if(data.placed)selection.value=null
    else selectionView.value?.failed(tr('分頁已變動或已有草稿，請自行複製。','Page changed or draft occupied. Copy manually.'))
    return
  }
  if(data?.type!=='hub-personal-v1'||!Array.isArray(data.sites)||!Array.isArray(data.opened))return
  customSites.value=Object.fromEntries((data.custom||[]).filter(x=>/^site-[a-f0-9]{16}$/.test(x.site)).map(x=>[x.site,x]))
  personal.value={sites:data.sites.filter(validSite),opened:data.opened,active:data.active,unread:data.unread||{}}
  if(data.reason==='busy')toast(tr('請先關閉登入或核對視窗。','Close the sign-in or review first.'))
  if(data.reason==='disabled')toast(tr('此擴充已停用或需要重新安裝。','Enable or reinstall this extension.'))
  if(data.reason==='unavailable')toast(tr('暫時無法核對擴充，請稍後再試。','Cannot verify the extension right now. Please retry.'))
}
watch(english,()=>personalCommand())
function tryDemo(){inDemo.value=true}
async function socialFirst(){
  preferInbox(true)
  await refresh(true)
  pendingInbox.value=true
}
watch([pendingInbox,socialCounts,()=>settings.value.ready,inDemo],()=>{
  if(!pendingInbox.value||!settings.value.ready||!socialCounts.value||inDemo.value||opening)return
  pendingInbox.value=false
  if(!modal.value&&!editing.value&&!communityOpen.value&&!pageOpen.value)socialView.value?.open()
},{flush:'post'})
const destinations=computed(()=>eligibleDraftTargets(rooms.value,catalog.value,agents.value))
function showSocial(){
  if(!settings.value.ready||editing.value||modal.value)return
  menu.value=false
  socialOpen.value=true
}
function hideSocial(){
  socialOpen.value=false
  nextTick(()=>{if(!covered.value)see()})
}
function discardSocialDraft(){
  if(sending.value||!privateDrafts.value.has(current.value))return
  draft.value=''
  drafted.delete(current.value)
  privateDrafts.value.delete(current.value);draftOrigins.delete(current.value)
}
async function socialDraft({id,agent,text,origin}){
  const match=()=>destinations.value.find(d=>d.room===id&&d.agent===agent)
  const occupied=()=>privateDrafts.value.has(id)||busyRooms.value[id]||(current.value===id
    ?draft.value||files.value.length||quote.value
    :drafted.get(id)?.draft||drafted.get(id)?.files?.length||read(id).draft)
  const problem=msg=>origin?.web||origin?.desk?msg:socialView.value?.problem(msg)
  if(!socialOpen.value&&!origin?.web&&!origin?.desk||!match()||!text?.trim()||occupied()){
    return problem(tr('請選擇空白且未分享的 AI 對話，現有草稿會保留。','Choose a private AI chat with an empty composer. Your draft was kept.'))
  }
  const body=privatePrompt(text,match())
  if(body.length>4000)return problem(tr('請先將草稿縮短到 4,000 字以內。','Shorten this draft to 4,000 characters.'))
  if(id!==current.value)await go(id)
  else backToChat()
  if(current.value!==id||!match()||occupied()||status.value!=='ready')return problem(tr('對話已變更，沒有放入草稿。','Chat changed. No draft added.'))
  privateDrafts.value.set(id,agent)
  if(origin)draftOrigins.set(id,origin)
  else draftOrigins.delete(id)
  mode.value='group';requests.value={};draft.value=body
  toast(tr('這份草稿只保留在記憶體，尚未送出。','Draft is in memory only. Nothing sent.'))
  focus()
}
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
// Pages the owner added. They cover the chat, which stays as it was, and keep running once opened.
const pages=ref([]),pageOpen=ref(''),visited=ref([])
const siteDefaults=computed(()=>{
 const order=deskPrefs.value.order||[]
 const score=id=>order.includes(id)?order.indexOf(id):100
 return personal.value.sites.map(id=>({id,name:siteName(id),active:id===personal.value.active})).sort((a,b)=>score(a.id)-score(b.id))
})
const railDefaults=computed(()=>[
 {key:'home'},...(socialCounts.value?[{key:'social'}]:[]),
 ...(isLocal?[{key:'daily'},...siteDefaults.value.map(s=>({key:'site:'+s.id,site:s.id})),
    {key:'community'},{key:'people'},{key:'extensions'}]:[]),
 {key:'inbox'},...pages.value.map(page=>({key:'page:'+page.id,page}))
])
const rail=useRailOrder(railDefaults,()=>toast(tr('無法儲存側欄順序，這次調整只在目前視窗生效。','Sidebar order is only saved for this window.')))
const railItems=rail.items
const deskSites=computed(()=>railItems.value.filter(i=>i.site).map(i=>({id:i.site,name:siteName(i.site),active:i.site===personal.value.active})))
const covered=computed(()=>socialOpen.value||communityOpen.value||!!pageOpen.value||peopleOpen.value)
const pageLabel=p=>p.name+(p.unread?'，'+p.unread+' 則未讀':'')
function showPage(id){
  if(editing.value||modal.value||!pages.value.some(p=>p.id===id))return
  socialOpen.value=false
  menu.value=false;communityOpen.value=false
  if(!visited.value.includes(id))visited.value.push(id)
  pageOpen.value=id
  window.history.replaceState(null,'','#page='+encodeURIComponent(id))
}
function leavePage(){
  if(!pageOpen.value)return
  pageOpen.value=''
  window.history.replaceState(null,'','#room='+encodeURIComponent(current.value))
}
function keepPages(list){
  pages.value=list
  visited.value=visited.value.filter(id=>list.some(p=>p.id===id))
  if(pageOpen.value&&!visited.value.includes(pageOpen.value))leavePage()
}
const deskMarks=computed(()=>allMessages.value.filter(m=>m.pinned&&m.body!=null))
function showCommunity(panel='',target=''){
  if(panel==='fold'){fold('community');return}
  if(!isLocal||editing.value||modal.value||sending.value)return
  socialOpen.value=false
  menu.value=false
  if(current.value)storeDraft(current.value,draft.value,mode.value)
  if(layout.value.collapsed.includes('community'))fold('community')
  leavePage()
  communityView.value?.show(panel,target)
}
function backToChat(){
  socialOpen.value=false
  communityOpen.value=false
  leavePage()
  nextTick(()=>{see();focus()})
}
// The chat icon always leads back to the list, also when the list was folded away.
function goHome(){
  if(!covered.value)directoryHidden.value=false
  if(peopleOpen.value)close()
  backToChat()
}
function shortcut(id){
  if(editing.value||modal.value)return
  socialOpen.value=false
  communityOpen.value=false
  leavePage()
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
  ()=>!opening&&!modal.value&&!menu.value&&!sending.value&&!covered.value&&!editing.value&&mode.value!=='blind',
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
  if(mode.value==='blind')return targets.value.length<2?tr('獨立回答至少要 @ 兩位','Mention at least two agents for independent answers'):''
  if(!draft.value.trim()&&!files.value.length)return ''
  if(!targets.value.length)return joined.value.length?tr('沒有 @ Agent，只傳給朋友','No agent mentioned. Guests only.'):people.value.length?tr('沒有 @ Agent，只有你看得到','No agent mentioned. Only you can see this.'):''
  const off=targets.value.filter(a=>agentState(a).text&&(!linked(a)||agentState(a).tone==='warn'))
  if(off.length)return off.map(a=>names(a)+' '+agentState(a).text).join('，')
  return mentions(draft.value).has('all')?tr('全體 Agent · '+targets.value.length+' 位','All agents · '+targets.value.length):''
})
const fileNotice=computed(()=>blocked.value?'':isDM.value?room.value.name+' 只會收到文字摘錄':joined.value.length&&mode.value!=='blind'?'朋友可以下載原檔':'')
const allMessages=computed(()=>[...history.value,...items.value])
const formatTime=ts=>new Date(ts).toLocaleTimeString('zh-TW',{hour:'2-digit',minute:'2-digit',hour12:false})
function dateName(ts){
  const day=new Date(ts),now=new Date(),yesterday=new Date()
  if(day.toDateString()===now.toDateString())return tr('今天','Today')
  yesterday.setDate(now.getDate()-1)
  if(day.toDateString()===yesterday.toDateString())return tr('昨天','Yesterday')
  return day.toLocaleDateString(english.value?'en-US':'zh-TW',{month:'short',day:'numeric',weekday:'short',...(day.getFullYear()!==now.getFullYear()?{year:'numeric'}:{})})
}
const flow=computed(()=>arrange(allMessages.value))
const marks=computed(()=>allMessages.value.map(m=>receipts(m.status,{dm:isDM.value,names,channel:isChannel.value})))
const onlyMe=m=>m.author==='me'&&isGroup.value&&!m.shared&&!Object.keys(m.status).length&&!!(people.value.length||joined.value.length)
const showFoot=(m,i)=>flow.value[i].last||marks.value[i].length||m.edited||m.pinned||m.folder||onlyMe(m)||acts(m).length
const picked=ref('')
// 觸控時沒有滑鼠停留，點一下訊息就顯示動作。
let swipe=null,skipTapUntil=0
function tap(m,e){
  if(performance.now()<skipTapUntil||!window.getSelection()?.isCollapsed||e.target.closest('button,a,summary,input,pre,code'))return
  picked.value=picked.value===m.id?'':m.id
}
function messageMenu(m,e){
  if(m.body===null||demo.value||!window.getSelection()?.isCollapsed||e.target.closest('a,button,input,pre,code,img,video,audio'))return
  e.preventDefault()
  picked.value=''
  actionSource(m)
}
function clearSwipe(){
  if(!swipe)return
  swipe.el.style.removeProperty('--swipe-offset')
  swipe.el.classList.remove('sliding','armed')
  swipe=null
}
function beginSwipe(m,e){
  clearSwipe()
  if(e.touches.length!==1||isChannel.value||room.value.archived||demo.value||sending.value||
     m.body===null||m.deleted||!window.getSelection()?.isCollapsed||
     e.target.closest('a,button,input,pre,code,table,.rh-figure,.rh-display,img'))return
  const t=e.touches[0]
  swipe={el:e.currentTarget,room:current.value,id:m.id,dir:m.author==='me'?-1:1,x:t.clientX,y:t.clientY,dist:0}
}
function moveSwipe(e){
  if(!swipe)return
  if(e.touches.length!==1)return clearSwipe()
  const t=e.touches[0],x=(t.clientX-swipe.x)*swipe.dir,y=Math.abs(t.clientY-swipe.y)
  if(y>Math.max(12,x*.65)||x< -8)return clearSwipe()
  if(x<8&&!swipe.dist)return
  swipe.dist=Math.min(68,Math.max(0,x))
  swipe.el.style.setProperty('--swipe-offset',swipe.dist*swipe.dir+'px')
  swipe.el.classList.add('sliding')
  swipe.el.classList.toggle('armed',swipe.dist>=52)
}
function endSwipe(m){
  const active=swipe
  if(!active)return
  clearSwipe()
  if(active.dist>=12)skipTapUntil=performance.now()+400
  if(active.id===m.id&&active.room===current.value&&active.dist>=52&&!sending.value&&
     !room.value.archived&&!isChannel.value&&!m.deleted&&window.getSelection()?.isCollapsed)replying(m)
}
watch(current,()=>{clearSwipe();picked.value=''})
const {replyMessage:quote,resetReply,dispatch}=useReplyEdit({resetKey:current})
const targets=computed(()=>isDM.value?people.value:recipients(draft.value,available.value).map(m=>m.id))
const requests=ref({})
const capabilityMembers=computed(()=>available.value.map(v=>({...v,allowed:(catalog.value[v.id]?.allowed||[]).filter(k=>!room.value?.blocked?.[v.id]?.includes(k)&&!capabilities.value[k]?.asks),granted:room.value?.policy?.[v.id]||[]})))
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
const preferences=ref({current:'general',filter:''}),settingsBack=ref(false)
function preference(field,value){preferences.value[field]=value}
function returnSettings(){settingsBack.value=false;openPanel('home',null,true)}
const meta=ref({health:{},inbox:[],outbox:[],storage:0})
const templates=ref([]),sound=ref(false)
try{sound.value=localStorage.getItem('hub.sound')==='yes'}catch{}
const todo=computed(()=>meta.value.inbox.length+Object.keys(failed.value).length)
function openPanel(v='home',m=null,resume=false){
  settingsBack.value=false
  if(v==='home'&&!resume)preferences.value={current:'general',filter:''}
  panelRun.value++;source.value=m;panel.value=v;dialog('workspace')
}
// Templates live in the Hub, so every device of the owner sees the same ones.
function startFrom(t){
  const f=form.value,prior=templates.value.find(x=>x.id===f.from)?.name||''
  if(!f.name||f.name===prior)f.name=t?.name||''
  Object.assign(f,blankRoom(),t?roomSetup(t):{},{from:t?.id||''})
}
function template(t){edit(true);startFrom(t)}
function editTemplate(t,origin){
  edit(true)
  Object.assign(form.value,t||origin?roomSetup(t||origin):{},{name:(t||origin)?.name||'',template:true,tid:t?.id||''})
}
async function changeTemplates(data){
  if(busy.value)return false
  busy.value=true;error.value=''
  try{templates.value=(await api('class',data)).templates;return true}
  catch(e){error.value=e.message;return false}
  finally{busy.value=false}
}
const removeTemplate=t=>changeTemplates({action:'removeTemplate',id:t.id})
async function saveTemplate(){
  const {name,tid,...f}=form.value
  if(await changeTemplates({action:'saveTemplate',template:{name,...roomSetup(f)},...(tid?{id:tid}:{})}))openPanel('templates')
}
// Version 0.1.0 kept them in this browser. Move those over once.
async function moveTemplates(){
  let old=[]
  try{old=JSON.parse(localStorage.getItem('hub.templates')||'[]')}catch{}
  if(!Array.isArray(old)||!old.length)return
  const left=[]
  for(const t of old){
    try{templates.value=(await api('class',{action:'saveTemplate',template:{name:t.name,...roomSetup(t)}})).templates}
    catch(e){if(e.name==='TimeoutError'||e.name==='TypeError')left.push(t)}
  }
  try{if(left.length)localStorage.setItem('hub.templates',JSON.stringify(left));else localStorage.removeItem('hub.templates')}catch{}
}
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
function locateNative(id,key){
  close()
  nextTick(()=>socialView.value?.open('',id,true,key))
}
function setting(key,fromSettings=false){
 if(key==='extensions'&&isLocal){dialog('extensions');return}
 if(key==='demoInbox'){tryDemo();return}
 settingsBack.value=fromSettings&&['dot','profile','phone','guests','pages','center','organize'].includes(key)
 if(key==='manageData'){close();return socialView.value?.openData()}
 if(key==='sources'){close();return socialView.value?.openSources()}
 if(key==='social'){close();return notifications()}
 if(key==='friends'||key==='providers'){close();return nextTick(()=>showCommunity(key))}
 if(key==='layout'||key==='shortcuts'){
   close()
   if(key==='shortcuts')return nextTick(()=>agentRail.value?.manage())
   leavePage()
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
 return {id,mid:params.get('mid')||'',page:params.get('page')||''}
}
async function deepLink(){
 communityOpen.value=false
 if(editing.value)cancelLayout()
 const {id,mid,page}=restoreInitial()
 if(page)return showPage(page)
 if(rooms.value.some(r=>r.id===id&&r.kind!=='demo'))await go(id,mid)
}

let stream,refreshId=0,timeout,revamp
function report(text){error.value=text}
async function api(path,data){
  const r=await fetch("/hub/"+path,{method:data?'POST':'GET',headers:{'X-Agent-Hub':'1','Content-Type':'application/json',...(path==='extensions'&&data?.op==='saveDesk'?{'X-Desk-Write':'1'}:{})},
     body:data?JSON.stringify(data):undefined,signal:AbortSignal.timeout(data?.upload||['tools-add','tools-again'].includes(data?.op)?115000:path==='pages'?55000:data?.files?.length?70000:25000)})
  if(path==='file'&&r.ok)return r.blob()
  const json=await r.json().catch(()=>{if(data?.upload)throw Error('沒有收到送出確認，請按重試');return {}})
  if(!r.ok)throw Error(json.error||'Hub 沒有完成這個動作，請再試一次')
  return json
}
function bottom(){
  awayFromEnd.value=false
  followTail=true
  if(article.value)article.value.scrollTop=article.value.scrollHeight
  unreadBelow.value=false
  see()
}
function nearEnd(){let l=article.value;return !l||l.scrollHeight-l.scrollTop-l.clientHeight<90}
function syncPrivate(agent){
  if(inDemo.value||!settings.value.ready)return
  if(agent&&!['dot','duet','muse'].includes(agent))return
  void api('native-history',agent?{agent}:{}).catch(()=>{})
}
function syncOnShow(){if(!document.hidden&&!inDemo.value&&settings.value.ready&&initialized)syncPrivate()}
function see(){
  if(opening||covered.value||editing.value||inDemo.value||!settings.value.ready)return
  const seq=isDM.value?Math.max(0,...items.value.map(m=>m.seq)):items.value.at(-1)?.seq
  if(!document.hidden && document.hasFocus() && room.value?.unread && seq && nearEnd() && !modal.value && !menu.value)
    api("seen",{room:current.value,seq}).catch(()=>{})
}
// Resizing the desk can reflow hundreds of lines. Follow the last message only
// when the reader was already there, never when browsing an earlier passage.
let followTail=true
const awayFromEnd=ref(false)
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
  const el=article.value
  awayFromEnd.value=!!el&&el.scrollHeight-el.scrollTop-el.clientHeight>Math.max(140,el.clientHeight*.45)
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
    meta.value={inbox:data.inbox||[],health:data.health||{},outbox:data.outbox||[],storage:data.storage||0,chatCount:data.chatCount||0,dbBytes:data.dbBytes||0}
    if(!room.value&&!opening&&rid)return go(fallback(rooms.value))
    capabilities.value=data.capabilities||{};toolQueue.value=data.toolQueue||[]
    friends.value=data.friends||[]
    keepPages(data.pages||[]);templates.value=data.templates||[]
    guestOrigin.value=data.guestOrigin||'';outside.value=data.outside||{};catalog.value=data.catalog||{};toolTitles.value=data.tools||{};labels.value=data.names||{}
    if(data.settings){settings.value=data.settings;loadedSettings.value=true}
    faces.pictures=data.pictures||{};faces.name=settings.value.name||'';codexSession.value=data.codexSession;claudeSession.value=data.claudeSession;neonSession.value=data.neonSession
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
function close(){marketStart.value=null;peopleStart.value=null;settingsBack.value=false;modal.value='';menu.value=false;error.value=''}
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
  socialOpen.value=false
  communityOpen.value=false;pageOpen.value=''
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
  socialOpen.value=false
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
const blankRoom=()=>({policy:{},blocked:{},role:'',model:'gpt-6.1-terra',effort:'medium',claudeModel:'default',claudeEffort:'default',neonEffort:catalog.value.neon.defaultEffort})
// Everything of a room or a template that a new room can take over.
function roomSetup(from){
  const parts={codex:['model','effort'],claude:['claudeModel','claudeEffort'],neon:['neonEffort']}
  const keys=['policy','blocked','role',...Object.entries(parts).flatMap(([a,names])=>from.policy?.[a]?names:[])]
  return JSON.parse(JSON.stringify(Object.fromEntries(keys.filter(k=>from[k]).map(k=>[k,from[k]]))))
}
function edit(fresh,section){
  form.value=fresh?{name:'',preset:'custom',from:'',...blankRoom()}:
    {name:room.value.name,room:current.value,rev:room.value.rev,preset:room.value.preset,model:room.value.model,effort:room.value.effort,
     policy:JSON.parse(JSON.stringify(room.value.policy)),archived:!!room.value.archived,role:room.value.role||''}
  form.value.claudeModel=(!fresh&&room.value.claudeModel)||'default'
  form.value.claudeEffort=(!fresh&&room.value.claudeEffort)||'default'
  form.value.neonEffort=(!fresh&&room.value.neonEffort)||catalog.value.neon.defaultEffort
  form.value.section=section||assign(layout.value,fresh?{id:'new',kind:'group'}:room.value)
  dialog('room')
  api('codex-models',{}).then(x=>codexModels.value=x).catch(e=>report(e.message))
}
async function save({archive,capacity}){
  if(form.value.template)return saveTemplate()
  if(busy.value)return
  busy.value=true
  try{
    const {section,blocked,shortcutKey,from,...details}=form.value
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
function focus(){nextTick(()=>{if(!covered.value)composer.value?.focus()})}
function toggle(a){
  if(targets.value.includes(a)){
    draft.value=omitMember(draft.value,a,available.value)
  }else draft.value='@'+(a==='claude'?'Claude':names(a))+' '+draft.value
  focus()
}
function replying(m){
  picked.value=''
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
  const protectedAgent=privateDrafts.value.get(current.value)
  if(protectedAgent&&(!destinations.value.some(d=>d.room===current.value&&d.agent===protectedAgent)||
     targets.value.length!==1||targets.value[0]!==protectedAgent||files.value.length||quote.value||Object.keys(requests.value).length)){
    return report(tr('社群草稿只能傳給原先選擇的單一 AI，且不能夾帶檔案、工具或引用。','Use the original private agent without files, tools or quotes for this draft.'))
  }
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
    if(protectedAgent&&result.id&&draftOrigins.has(data.room)){
      replyOrigins.value.set(result.id,{room:data.room,agent:protectedAgent,origin:draftOrigins.get(data.room)})
      draftOrigins.delete(data.room)
      if(replyOrigins.value.size>32)replyOrigins.value.delete(replyOrigins.value.keys().next().value)
    }
    const back=returned.get(data.room)
    if(back&&data.body.includes(back.text)){returned.delete(data.room);await settle(back.m)}
    if(data.room===current.value){
      if(files.value===chosen)files.value=[]
      requests.value={}
      if(draft.value===data.body&&!result.alreadyPosted){
        draft.value='';resetReply()
        if(protectedAgent){privateDrafts.value.delete(data.room);drafted.delete(data.room)}
      }
      await refresh();if(data.room===current.value){bottom();focus()}
      if(result.alreadyPosted)report('上次已經送出，沒有重複傳送。')
    }else if(drafted.get(data.room)?.draft===data.body&&!result.alreadyPosted){drafted.delete(data.room);privateDrafts.value.delete(data.room);forget(data.room)}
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
const alerts=computed(()=>todo.value)
function openAlerts(){openPanel('inbox')}
const waiting=computed(()=>toolQueue.value.filter(q=>q.room!==current.value))
const titles={newChannel:'新增共享頻道',channelInfo:'使用方式',connect:'Agent 連線',profile:'稱呼與授權',capabilities:'工具',permissions:'@ 權限',visitors:'成員與邀請',usage:'工作階段與用量',organize:'整理聊天室',pages:'頁面',phone:'手機',guests:'邀請朋友'}
const heading=computed(()=>modal.value==='room'?form.value.template?form.value.tid?'編輯範本':'新增範本':form.value.room?'管理聊天室':'新增聊天室':titles[modal.value])
function keys(e){
  if(desk.value?.open)return
  if(canOpenDesk.value&&e.ctrlKey&&e.shiftKey&&e.key.toLowerCase()==='k'){e.preventDefault();desk.value?.show();return}
  if(selection.value||archiveView.value)return
  if(desktopInbox&&!inDemo.value&&!modal.value&&e.ctrlKey&&e.key==='Tab'&&personal.value.sites.length){
    e.preventDefault()
    const tabs=deskSites.value.map(s=>s.id),i=tabs.indexOf(personal.value.active)
    openPersonal(tabs[(Math.max(-1,i)+(e.shiftKey?(i<0?0:-1):1)+tabs.length)%tabs.length]);return
  }
  if(document.querySelector('dialog[open]'))return
  if(socialOpen.value){
    if(e.key==='Escape'){e.preventDefault();socialView.value?.escape()}
    if((e.ctrlKey||e.metaKey)&&e.key.toLowerCase()==='k'){e.preventDefault();socialView.value?.search()}
    return
  }
  if(communityOpen.value&&!modal.value){if(menu.value&&e.key==='Escape')menu.value=false;return}
  if(editing.value){if(e.key==='Escape')cancelLayout();return}
  if(modal.value==='trash'){
    if(e.key==='Escape'){e.preventDefault();removal.value?.back()}
    return
  }
  if((e.ctrlKey||e.metaKey)&&e.key.toLowerCase()==='k'){
    e.preventDefault()
    const pref=document.querySelector('.settings-shell .lookup input')
    if(pref)pref.focus()
    else openPanel('find')
  }
  if(e.key==='Escape'&&settingsBack.value){returnSettings();return}
  if(e.key==='Escape'){if(modal.value||menu.value)close();else resetReply()}
}
const unreadCount=computed(()=>meta.value.inbox.filter(i=>i.kind!=='issue').length+rooms.value.reduce((n,r)=>n+(r.archived||r.kind==='demo'?0:r.notifyUnread??r.unread??0),0))
// Desktop already adds social notifications to the taskbar total. Only
// combine them for the in-window navigation, never send them back twice.
const navUnread=computed(()=>unreadCount.value+(socialCounts.value?.total||0))
const menuLabel=computed(()=>'開啟選單'+(navUnread.value?'，'+navUnread.value+' 則未讀':''))
// What a restart would lose: open windows and whatever is only in memory. A normal draft is saved and comes back.
function unsaved(){
  return !!(desk.value?.busy||modal.value||editing.value||pageOpen.value||communityOpen.value||busy.value||quote.value||
     (socialOpen.value&&socialView.value?.updateIdle?.()!==true)||socialView.value?.repliesIdle?.()===false||
     extensionDrafts.value.size||privateDrafts.value.size||files.value.length||pendingByRoom.size||
     [...drafted].some(([id,saved])=>id!==current.value&&saved.files?.length)||
     Object.values(busyRooms.value).some(Boolean)||document.querySelector('.voice,[role="dialog"],.veil'))
}
// The native updater asks for one boolean. Unknown or unsaved state postpones the restart.
function updateIdle(){
  if(unsaved()||desk.value?.open||selection.value||archiveView.value||!initialized||opening||inDemo.value||!settings.value.ready||status.value!=='ready'||
     menu.value||draft.value)return false
  for(const [id,saved] of drafted)if(id!==current.value&&saved.draft)return false
  try{
    for(const key of Object.keys(localStorage)){
      if(key.startsWith('hub.draft.')&&JSON.parse(localStorage.getItem(key))?.draft)return false
    }
  }catch{return false}
  return true
}
// Animate the existing surface on restore. Keep the document, selection,
// scroll position and drafts mounted, even across fast hide/show sequences.
let entrance
function revealHub(){
  entrance?.cancel()
  if(document.hidden||!frame.value?.animate||!matchMedia('(prefers-reduced-motion: no-preference)').matches)return
  entrance=frame.value.animate([{opacity:.76},{opacity:1}],{duration:155,easing:'cubic-bezier(.23,1,.32,1)'})
}
// The desktop host only accepts a count and connection state. Never forward chat contents.
watch([unreadCount,status],([count,state])=>{
  window.chrome?.webview?.postMessage?.('hub-v1:'+state+':'+count)
},{immediate:true,flush:'post'})
watch(unreadCount,(n,prev)=>{if(!opening&&sound.value&&!deskPrefs.value.focus&&n>prev)beep()})
watch(unreadCount,n=>{
  if(n)navigator.setAppBadge?.(n)?.catch(()=>{})
  else navigator.clearAppBadge?.()?.catch(()=>{})
  const icon=document.querySelector('link[rel=icon]')
  if(icon)icon.href=n?'/unread.svg':'/orbit.svg'
},{immediate:true})
onMounted(async()=>{
  if(isLocal&&window.chrome?.webview)Object.assign(window,{agentHubUpdateIdle:updateIdle,agentHubUnsaved:unsaved})
  if(desktopInbox)window.chrome.webview.addEventListener('message',personalStatus)
  window.addEventListener('focus',syncOnShow)
  document.addEventListener('visibilitychange',syncOnShow)
  window.addEventListener('focus',see)
  document.addEventListener('keydown',keys);document.addEventListener('visibilitychange',see);window.addEventListener('resize',measure)
  const deepLinked=!!location.hash
  const {id,mid,page}=restoreInitial()
  await refresh(true)
  opening=false
  if(desktopInbox)personalCommand()
  void moveTemplates()
  if(rooms.value.some(r=>r.id===id&&r.kind!=='demo'&&(!r.archived||mid)))await go(id,mid)
  else await go(fallback(rooms.value))
  if(page)showPage(page)
  if(desktopInbox&&settings.value.ready&&startInInbox.value&&!deepLinked)pendingInbox.value=true
  syncOnShow()
  if(!frame.value)return
  revealHub()
  document.addEventListener('visibilitychange',revealHub)
  window.addEventListener('hashchange',deepLink)
  stream=new EventSource('/events')
  stream.onmessage=()=>{beat.value++;refresh()}
  stream.onerror=()=>{status.value="down"}
  stream.onopen=()=>{status.value="ready";error.value=''}
})
onUnmounted(()=>{
  if(desktopInbox)window.chrome.webview.removeEventListener('message',personalStatus)
  entrance?.cancel()
  document.removeEventListener('visibilitychange',revealHub)
  if(window.agentHubUpdateIdle===updateIdle){delete window.agentHubUpdateIdle;delete window.agentHubUnsaved}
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
<div ref="frame" class="hub-frame modern" :class="{dailyCompact:deskPrefs.compact,customFont:!!deskPrefs.font,designing:editing,communal:communityOpen,paging:!!pageOpen,tight:appearance.dense,slim:directoryHidden&&!editing&&!communityOpen}" :style="{...deskStyle,'--desk-hue':palette[appearance.tint]}">
  <DemoInbox v-if="inDemo" @close="inDemo=false"/>
  <div class="owner-rail" :inert="!settings.ready||!!modal&&!peopleOpen||editing" :aria-label="tr('工作區','Workspace')" @click.capture="railClick"
       @pointerdown="rail.start" @keydown="rail.nudge" @dragstart.prevent>
    <template v-for="{key:id,site,page:p} in railItems" :key="id">
      <button v-if="id==='home'" :data-rail="id" aria-keyshortcuts="Alt+ArrowUp Alt+ArrowDown" class="rail-home" :title="tr('聊天','Chats')" :aria-label="tr('聊天','Chats')" :class="{here:!covered&&!quickAgents.some(a=>a.room?.id===current)}" @click="goHome"><img draggable="false" src="/orbit.svg" alt=""/><em>{{tr('聊天','Chats')}}</em></button>
      <button v-else-if="id==='social'" :data-rail="id" aria-keyshortcuts="Alt+ArrowUp Alt+ArrowDown" class="rail-social" :title="tr('社群收件匣','Social inbox')" :aria-label="tr('社群收件匣','Social inbox')" :aria-pressed="socialOpen" :class="{here:socialOpen}" @click="socialOpen?hideSocial():notifications()"><Inbox/><b v-if="socialCounts.total">{{socialCounts.total>99?'99+':socialCounts.total}}</b><span v-if="dueCount" class="rail-dot"></span><em>{{tr('收件匣','Inbox')}}</em></button>
      <button v-else-if="id==='daily'" :data-rail="id" aria-keyshortcuts="Alt+ArrowUp Alt+ArrowDown" class="rail-daily" title="Nova Deck · Ctrl+Shift+K" @click="desk?.show()"><Compass/><b v-if="desk?.overdue">{{desk.overdue}}</b><em>Nova Deck</em></button>
      <button v-else-if="site" :data-rail="id" aria-keyshortcuts="Alt+ArrowUp Alt+ArrowDown" class="rail-personal" :data-platform="site" :class="{here:personal.active===site}"
        :title="siteName(site)+(siteNames[site]?tr(' · 官方網頁',' · Official site'):' · '+customSites[site]?.home)" :aria-label="siteName(site)" :aria-pressed="personal.active===site" @click="openPersonal(site)">
        <PersonalMark v-if="siteNames[site]" :site="site"/><span v-else class="custom-mark">{{customSites[site]?.icon}}</span>
        <b v-if="personal.unread?.[site]">{{personal.unread[site]}}</b><span v-if="personal.opened.includes(site)" class="page-opened"></span><em>{{siteName(site)}}</em>
      </button>
      <button v-else-if="id==='community'" :data-rail="id" aria-keyshortcuts="Alt+ArrowUp Alt+ArrowDown" :title="tr('社群空間','Community')" :aria-label="tr('社群空間','Community')" :class="{here:communityOpen&&!socialOpen&&!peopleOpen}" @click="showCommunity('')"><Users/><em>{{tr('社群','Spaces')}}</em></button>
      <button v-else-if="id==='people'" :data-rail="id" aria-keyshortcuts="Alt+ArrowUp Alt+ArrowDown" class="rail-people" :title="tr('聯絡人','People')" :aria-label="tr('聯絡人','People')" :aria-pressed="peopleOpen" :class="{here:peopleOpen}" @click="peopleOpen?leaveExtensions():openPeople()"><ContactRound/><em>{{tr('聯絡人','People')}}</em></button>
      <button v-else-if="id==='extensions'" :data-rail="id" aria-keyshortcuts="Alt+ArrowUp Alt+ArrowDown" class="rail-extensions" :aria-label="tr('擴充中心','Extensions')" :title="tr('擴充中心','Extensions')" @click="dialog('extensions')"><Puzzle/><em>{{tr('擴充','Add-ons')}}</em></button>
      <button v-else-if="id==='inbox'" :data-rail="id" aria-keyshortcuts="Alt+ArrowUp Alt+ArrowDown" class="rail-inbox" :title="tr('待處理','Tasks')" :aria-label="tr('待處理','Tasks')" @click="openAlerts"><Bell/><b v-if="alerts" aria-live="polite">{{alerts>99?'99+':alerts}}</b><em>{{tr('待處理','Tasks')}}</em></button>
      <button v-else-if="p" :data-rail="id" aria-keyshortcuts="Alt+ArrowUp Alt+ArrowDown" :title="pageLabel(p)" :aria-label="pageLabel(p)" :class="{here:pageOpen===p.id&&!peopleOpen}" @click="showPage(p.id)"><PageIcon :page="p"/><b v-if="p.unread">{{p.unread>99?'99+':p.unread}}</b></button>
    </template>
    <i></i>
    <AgentShortcuts ref="agentRail" :entries="quickAgents" :current="covered?'':current" @choose="chooseAgent" @feedback="toast"/>
    <div></div>
    <button class="rail-settings" :title="tr('設定與工具','Settings and tools')+(trouble?' · '+trouble:'')" :aria-label="tr('開啟設定與工具','Settings and tools')" @click="openPanel()"><Settings2/><span v-if="trouble" class="rail-dot"></span><em>{{tr('設定','Settings')}}</em></button>
  </div>
  <div v-show="socialOpen" id="owner-social"></div>
  <div v-show="peopleOpen" id="owner-people"></div>
<div v-if="!settings.ready" class="veil first-run"><section class="dialog" role="dialog" aria-modal="true" :aria-label="tr('開始使用 NovaHub','Get started with NovaHub')">
  <FirstStart v-if="isLocal" :api="api" :beat="beat" :desktop="desktopInbox" :connected="!!socialCounts" @changed="refresh()" @done="welcomed" @social="socialFirst" @demo="tryDemo"/>
  <Welcome v-else first :api="api" :beat="beat" @changed="refresh()" @done="welcomed"/></section></div>
<div class="shell" :class="{open:menu}" :inert="!settings.ready||socialOpen||peopleOpen">
  <div v-if="menu" class="cover" @click="close"></div>
  <aside :inert="modal==='trash'||modal==='workspace'">
    <div class="brand narrow-only"><img src="/orbit.svg" alt=""><span>NovaHub</span><ThemeSwitch/>
      <button class="mobile icon" :title="tr('關閉選單','Close menu')" @click="menu=false"><X/></button>
    </div>
    <div class="find-row chat-nav">
      <button class="search" :title="tr('搜尋（Ctrl K）','Search (Ctrl K)')" :aria-label="tr('搜尋','Search')" @click="openPanel('find')"><Search/>{{tr('搜尋對話','Search chats')}}</button>
      <button class="new-chat" :title="tr('新增聊天室','New chat')" :aria-label="tr('新增聊天室','New chat')" @click="edit(true)"><SquarePen/></button>
    </div>
    <div class="shortcuts narrow-only">
      <button v-if="socialCounts" @click="notifications()"><Inbox/>{{tr('收件匣','Inbox')}}<b v-if="socialCounts.total">{{socialCounts.total}}</b></button>
      <button @click="openPanel('inbox')"><Bell/>{{tr('待處理','Tasks')}}<b v-if="todo">{{todo}}</b></button>
      <button @click="openPanel('saved')"><Bookmark/>{{tr('收藏','Saved')}}</button>
      <button v-if="isLocal" @click="showCommunity('')"><Users/>{{tr('社群','Community')}}</button>
      <button @click="agentRail?.manage()"><MessagesSquare/>Agent</button>
      <button v-for="p in pages" :key="p.id" @click="showPage(p.id)"><PageIcon :page="p"/><span class="crop">{{p.name}}</span><b v-if="p.unread">{{p.unread}}</b></button>
    </div>
    <nav>
      <CommunityDirectory ref="communityDirectory" class="community-nav" v-if="isLocal&&status==='ready'" :collapsed="!communityOpen&&layout.collapsed.includes('community')" @enter="showCommunity"/>
      <div class="chat-nav">
        <SocialInbox v-if="isLocal" ref="socialView" :desk-prefs="deskPrefs" :starred="desk?.starred" @save-card="m=>desk?.show('saved',m)" :archives="archives" :archive-sites="archiveSites" @archive="manageHistory" @open-web="openPersonal" @excerpt="reviewText" :api="api" :meta="meta" @return-settings="hideSocial();openPanel('home',null,true)" :active="socialOpen" :destinations="destinations" :collapsed="layout.collapsed.includes('social')" :tasks="todo" @toggle="fold('social')" @summary="socialCounts=$event" @tasks="openPanel('inbox')" @feedback="toast" @show="showSocial" @close="hideSocial" @due="dueCount=$event" @prepare="socialDraft" @people="openPeople" @demo="tryDemo"/>
        <section v-for="s in directoryRows" :key="s.id" :data-section="s.id">
          <div class="label">
            <button class="fold" :aria-expanded="!s.closed" @click="fold(s.id)"><ChevronRight/><span class="crop">{{english&&s.id==='rooms'&&s.name==='聊天室'?'Chat rooms':english&&s.id==='direct'&&s.name==='私訊'?'AI chats':s.name}}</span><b v-if="s.closed&&s.unread">{{s.unread}}</b></button>
            <button v-if="layout.orders?.[s.id]" class="icon" :title="tr('恢復最近訊息排序','Sort by latest message')" @click="rowDrag.reset(s.id)"><RotateCcw/></button>
            <button v-if="s.id!=='direct'" class="icon" @click="edit(true,s.id)" :title="english?'New room':'在「'+s.name+'」新增聊天室'"><Plus/></button>
          </div>
          <template v-if="!s.closed">
            <div v-for="r in s.list" :key="r.id" class="room-row" :draggable="s.list.length>1" :data-move-id="r.id"
              :class="{moving:dragging?.id===r.id,insertAbove:dragging?.target===r.id&&!dragging.after,insertBelow:dragging?.target===r.id&&dragging.after}"
              @dragstart="rowDrag.begin($event,s,r)" @dragover="rowDrag.over" @drop="rowDrag.drop" @dragend="rowDrag.end"
              @touchstart="rowDrag.startTouch($event,s,r)" @touchmove="rowDrag.moveTouch" @touchend="rowDrag.finishTouch" @touchcancel="rowDrag.end"
              @click.capture="rowDrag.click" @keydown.alt.up.prevent="rowDrag.step(s,r.id,-1)" @keydown.alt.down.prevent="rowDrag.step(s,r.id,1)">
              <ChatRow :room="r" :line="lines[r.id]" :chosen="!covered&&current===r.id" :pinned="layout.pins.includes(r.id)" :muted="isMuted(r)" :tone="warned(r)" @click="communityOpen?shortcut(r.id):go(r.id)"/>
              <button v-if="r.kind==='group'" class="remove-room" :aria-label="tr('刪除聊天室 ','Delete room ')+r.name" :title="tr('刪除聊天室','Delete room')" @click="openTrash(false,r)"><Trash2/></button>
            </div>
            <button v-if="!s.list.length&&s.id!=='direct'" class="vacant" @click="s.id==='rooms'?edit(true):dialog('organize')">{{s.id==='rooms'?tr('新增聊天室','New chat'):tr('移入聊天室','Move a room here')}}</button>
          </template>
        </section>
        <section v-if="settings.agreed?.direct||channels.length" data-section="shared-channels">
          <div class="label">
            <button class="fold" :aria-expanded="!layout.collapsed.includes('shared-channels')" @click="fold('shared-channels')"><ChevronRight/><span class="crop">{{tr('共享頻道','Channels')}}</span></button>
            <button v-if="layout.orders?.['shared-channels']" class="icon" :title="tr('恢復預設排序','Reset order')" @click="rowDrag.reset('shared-channels')"><RotateCcw/></button>
            <button class="icon" :title="tr('新增共享頻道','New channel')" @click="newChannel"><Plus/></button>
          </div>
          <template v-if="!layout.collapsed.includes('shared-channels')">
            <div v-for="r in channels" :key="r.id" class="room-row" :draggable="channels.length>1" :data-move-id="r.id"
              :class="{moving:dragging?.id===r.id,insertAbove:dragging?.target===r.id&&!dragging.after,insertBelow:dragging?.target===r.id&&dragging.after}"
              @dragstart="rowDrag.begin($event,channelSection,r)" @dragover="rowDrag.over" @drop="rowDrag.drop" @dragend="rowDrag.end"
              @touchstart="rowDrag.startTouch($event,channelSection,r)" @touchmove="rowDrag.moveTouch" @touchend="rowDrag.finishTouch" @touchcancel="rowDrag.end"
              @click.capture="rowDrag.click" @keydown.alt.up.prevent="rowDrag.step(channelSection,r.id,-1)" @keydown.alt.down.prevent="rowDrag.step(channelSection,r.id,1)">
              <ChatRow :room="r" :line="lines[r.id]" :chosen="!covered&&current===r.id" :muted="isMuted(r)" @click="communityOpen?shortcut(r.id):go(r.id)"/>
            </div>
            <button v-if="!channels.length" class="vacant" @click="newChannel">{{tr('新增共享頻道','New channel')}}</button>
          </template>
        </section>
        <section v-if="archived.length">
          <div class="label"><button class="fold" :aria-expanded="showArchive" @click="showArchive=!showArchive"><ChevronRight/><span class="crop">{{tr('已封存','Archived')}}</span></button></div>
          <template v-if="showArchive">
            <div v-for="r in archived" :key="r.id" class="room-row">
              <ChatRow :room="r" :line="lines[r.id]" :chosen="current===r.id" @click="go(r.id)"/>
              <button v-if="r.kind==='group'" class="remove-room" :aria-label="tr('刪除聊天室 ','Delete room ')+r.name" :title="tr('刪除聊天室','Delete room')" @click="openTrash(false,r)"><Trash2/></button>
            </div>
          </template>
        </section>
      </div>
    </nav>
    <footer :class="{quiet:!trouble}"><Face class="narrow-only" who="me"/><span class="who"><span class="narrow-only">{{names('me')}}</span><button v-if="trouble" class="trouble crop" @click="openPanel('health')"><TriangleAlert/>{{trouble}}</button><button v-else class="hub-presence" @click="openPanel('health')" :title="tr('查看 Agent 狀態','Agent status')"><i :class="{online:status==='ready'}"/>{{status==='ready'?tr('已連線','Connected'):status==='down'?tr('已離線','Offline'):tr('連線中','Connecting')}}</button></span><button :title="tr('設定與工具','Settings and tools')" class="icon narrow-only" @click="openPanel()"><Settings2/></button></footer>
  </aside>
  <ColumnSplit v-if="!editing" side="directory" :width="widths.directory" :range="limits.directory" :closed="listFolded" :label="tr('清單寬度','List width')"
    @size="w=>sizeColumn('directory',w)" @keep="w=>keepColumn('directory',w)" @cancel="dropColumn" @reset="resetColumn('directory')">
    <button v-if="listFolds" class="directory-handle" :title="directoryHidden?tr('展開聊天清單','Show chat list'):tr('收合聊天清單','Collapse chat list')" :aria-label="directoryHidden?tr('展開聊天清單','Show chat list'):tr('收合聊天清單','Collapse chat list')" :aria-expanded="!directoryHidden" @click="directoryHidden=!directoryHidden"><ChevronRight/></button>
  </ColumnSplit>
  <ColumnSplit v-if="infoShown&&!editing" side="details" :width="widths.details" :range="limits.details" :label="tr('資訊欄寬度','Details width')"
    @size="w=>sizeColumn('details',w)" @keep="w=>keepColumn('details',w)" @cancel="dropColumn" @reset="resetColumn('details')"/>
  <OwnerCanvas :room="room" :online="!!guestOrigin" :rooms="rooms" :channels="channels" :names-for="names" :marks="deskMarks" :todo="todo"
    @go="shortcut" @mention="deskMention" @people="dialog('visitors')" @community="showCommunity" @panel="openPanel" @locate="locate" @feedback="toast">
  <main v-if="room" :inert="modal==='trash'||modal==='workspace'">
    <header>
      <button class="mobile icon menu-open" @click="menu=true" :title="tr('開啟選單','Open menu')" :aria-label="menuLabel"><Menu/><b v-if="navUnread">{{navUnread>99?'99+':navUnread}}</b></button>
      <button class="roomtitle" :title="demo?'':isDM?tr('連線設定','Connections'):isChannel?tr('管理頻道','Manage channel'):tr('管理聊天室','Manage room')" @click="changing(room)">
        <RoomIcon :room="room"/>
        <span class="lines"><strong class="crop">{{room.name}}</strong><small class="crop" :class="'is-'+roomState.tone"><i v-if="isDM"></i>{{subtitle}}</small></span>
      </button>
      <button v-if="appearance.grid.length&&!editing" class="icon desk-zoom" :title="fullChat?tr('顯示元件','Show widgets'):tr('專注聊天','Focus chat')" @click="fullChat=!fullChat"><PanelRight/></button>
      <button v-if="room.branch" class="icon" :title="'回到分支來源「'+(rooms.find(r=>r.id===room.branch.origin)?.name||'')+'」'" @click="go(room.branch.origin,room.branch.anchor)"><GitBranch/></button>
      <button v-if="guestOrigin&&isGroup&&!room.archived" class="icon invite" :title="tr('成員與邀請','Members and invitations')" @click="dialog('visitors')"><UserPlus/></button>
      <button v-if="allowDetails" class="icon info-trigger" :title="detailsOpen?tr('隱藏對話資訊','Hide chat details'):tr('顯示對話資訊','Show chat details')" :aria-expanded="detailsOpen" @click="detailsOpen=!detailsOpen"><PanelRight/></button>
      <button v-if="!demo" class="icon chat-search" :title="tr('搜尋這段對話','Search this chat')" @click="openPanel('findRoom')"><Search/></button>
      <button v-if="!demo" class="icon" :title="tr('聊天室選單','Room menu')" @click="openPanel('room')"><Ellipsis/></button>
    </header>
    <div v-if="notice" class="notice"><span>{{notice.text}}</span><button v-for="[label,run] in notice.acts" :key="label" :disabled="busy" @click="run">{{label}}</button></div>
    <div ref="article" class="thread" @scroll.passive="scrolled">
      <section v-if="!items.length" class="empty">
        <div v-if="isGroup&&people.length" class="faces">
          <button v-for="a in people" :key="a" :title="tr('提及 ','Mention ')+names(a)" :aria-pressed="targets.includes(a)" @click="toggle(a)"><Face :who="a"/>{{names(a)}}</button>
        </div>
        <RoomIcon v-else :room="room"/>
        <h1>{{room.name}}</h1>
        <p>{{isChannel?room.description||'還沒有貼文':isDM||demo?tr('還沒有訊息','No messages yet'):mode==='blind'?tr('每位分開回答，由你揭曉','Reveal answers when you are ready'):people.length?tr('點頭像或輸入 @，選擇要問誰','Select a face or type @ to choose an agent'):room.visitors?.length?tr('只有你和朋友看得到','Visible to you and your guests'):tr('只有你看得到','Only you can see this')}}</p>
        <button v-if="isGroup&&!people.length" class="text" @click="edit(false)">{{tr('加入 Agent','Add an agent')}}</button>
      </section>
      <div v-else class="log">
        <button v-if="more" class="text earlier" @click="earlier" :disabled="loadingOld">{{loadingOld?tr('載入中…','Loading…'):tr('較早的訊息','Earlier messages')}}</button>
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
            <div class="content" @click="tap(m,$event)" @contextmenu="messageMenu(m,$event)">
              <div v-if="(m.author!=='me'&&!isDM||m.mode==='blind')&&flow[i].first||m.incoming" class="meta">
                <span v-if="m.author!=='me'&&!isDM">{{names(m.author)}}</span>
                <small v-if="people.includes(m.author)&&!isDM" class="ai-tag">AI</small>
                <time v-if="!m.estimatedTime&&m.author!=='me'&&!isDM&&flow[i].first">{{formatTime(m.ts)}}</time>
                <span v-if="m.mode==='blind'" class="seal"><LockKeyhole/>{{tr('獨立回答','Independent answers')}}</span><span v-if="m.incoming" class="seal">{{tr('主動訊息','Incoming')}}</span>
              </div>
              <div class="bubble" v-if="m.body!=='〔附件〕'||!m.files?.length||m.quote"
                @touchstart.passive="beginSwipe(m,$event)" @touchmove.passive="moveSwipe" @touchend="endSwipe(m)" @touchcancel="clearSwipe">
                <Reply class="swipe-cue" aria-hidden="true"/>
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
                <small v-if="req.writes" class="caution">這個工具可能會改動資料。</small>
                <small>{{req.own&&!req.external?req.own+' 會收到下面的內容。':!req.external?'只會讀取下面的範圍。':req.cap==='page'?'同意後會連到這個公開網址。':'同意後，下面的內容會送到 '+(sites[req.cap]||capabilities[req.cap]?.provider||'外部服務')+'。'}}</small>
                <div v-for="(v,k) in req.arguments" :key="k" class="query-preview" dir="auto">{{k==='query'?'':k+'：'}}{{['docs','images'].includes(req.cap)?'這則訊息的附件摘錄':typeof v==='string'?v:JSON.stringify(v)}}</div>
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
                <span v-if="onlyMe(m)">{{tr('只有你看得到','Only you can see this')}}</span>
                <span v-if="m.edited&&!m.deleted">{{tr('已編輯','Edited')}}</span>
                <Pin v-if="m.pinned" aria-label="已釘選"/><Bookmark v-if="m.folder" :aria-label="'收藏在 '+m.folder"/>
                <time v-if="!m.estimatedTime&&(m.author==='me'||isDM||!flow[i].first)">{{formatTime(m.ts)}}</time>
              </div>
              <button v-if="returnTarget(m)" class="return-answer" @click="returnAnswer(m)"><Reply/>{{tr('放回原對話草稿','Use in original draft')}}</button>
              <div class="ops" v-if="m.body!==null&&!demo">
                <button v-if="!isChannel&&!room.archived" @click="replying(m)" :title="tr('回覆','Reply')"><Reply/></button>
                <button @click="copy(m)" :title="tr('複製','Copy')"><Check v-if="flash===m.id"/><Copy v-else/></button>
                <button @click="actionSource(m)" :title="tr('更多','More')"><Ellipsis/></button>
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
      <button v-if="unreadBelow||awayFromEnd" class="jump-latest" :class="{fresh:unreadBelow}" :aria-label="tr('回到最新訊息','Jump to latest')" :title="tr('回到最新訊息','Jump to latest')" @click="bottom"><ChevronDown/><span v-if="unreadBelow">{{tr('新訊息','New messages')}}</span></button>
      <div v-if="error && !modal" class="warn" role="alert">{{error}}<button :title="tr('關閉','Close')" @click="error=''"><X/></button></div>
      <div v-if="resumeHint&&!files.length&&!isChannel" class="hint">上次的附件沒有傳完，選回相同檔案再送出就會接續。</div>
      <UploadProgress v-if="upload&&upload.room===current&&(sending||files.length)" :state="upload" :controls="controls" @retry="send" @dismiss="upload=null;error=''"/>
      <button v-else-if="upload&&sending" class="text" @click="go(upload.room)">回到上傳中的聊天室</button>
      <div v-if="blocked" class="warn direct-block" role="alert">
        <span>{{blocked.agents.map(names).join('、')}} 目前只能收文字，{{blocked.files&&blocked.quote?'附件和引用':blocked.files?'附件':'引用'}}送不出去</span>
        <button v-if="blocked.files" :disabled="sending" @click="dropFiles">移除附件</button>
        <button v-if="blocked.quote" @click="dropQuote">移除引用</button>
      </div>
      <div v-if="privateDrafts.has(current)" class="social-draft-note">{{tr('社群草稿 · 只保留在記憶體，送出後會交給所選 AI 並寫入對話。','Social draft · Memory only. Sending shares it with the selected AI and stores it in this chat.')}} <button :disabled="sending" @click="discardSocialDraft">{{tr('丟棄','Discard')}}</button></div>
      <MessageBox v-if="isChannel" ref="composer" v-model="draft" :context="current" text-only :label="tr('貼文','Post')"
        :members="['free','mention'].includes(room.participation)?available:[]" :placeholder="channelMode.placeholder" :busy="sending" :disabled="!canSend" @send="send"/>
      <MessageBox v-else chat-tools :tools-active="!!Object.keys(requests).length" :key="privateDrafts.has(current)?'private-'+current:'regular'" :text-only="privateDrafts.has(current)" :voice="isGroup" @voice="file=>add([file])" ref="composer" v-model="draft" :mode="mode" :context="current" :members="available" :busy="sending" :disabled="!canSend" :label="tr('訊息','Message')"
        :placeholder="isDM?tr('傳訊息給 ','Message ')+room.name:mode==='blind'?tr('@ 至少兩位','Mention at least two agents'):tr('輸入訊息','Message')"
        :files="files" :notice="fileNotice"
        @paste="paste" @pick="pick" @drop="drop" @remove="remove" @send="send" @mode="setMode">
        <div v-if="quote" class="quoted"><Reply/><button class="quote-target" :title="tr('查看原訊息','View original')" @click="locate(quote.id)"><b>{{tr('回覆 ','Replying to ')}}{{names(quote.author)}}</b><span class="crop">{{quote.body}}</span></button><button class="icon" :title="tr('取消引用','Remove quote')" @click="resetReply"><X/></button></div>
        <template #tools="{expanded}"><TurnTools v-if="isGroup&&people.length&&!privateDrafts.has(current)" compact :expanded="expanded" :key="current" v-model="requests" :busy="sending" :targets="targets"
          :members="capabilityMembers" :tools="toolTitles" :capabilities="capabilities" @mention="a=>toggle(a.id)"/></template>
      </MessageBox>
      <div v-if="hint" class="hint">{{hint}}</div>
    </div>
  </main>
  <main v-else-if="status==='ready'" class="hub-empty">
    <button class="mobile icon menu-open" :title="tr('開啟選單','Open menu')" :aria-label="menuLabel" @click="menu=true"><Menu/><b v-if="unreadCount">{{unreadCount>99?'99+':unreadCount}}</b></button>
    <img src="/orbit.svg" width="44" alt=""><p>{{tr('選擇一個聊天室，或建立新的','Choose a chat or create a new one')}}</p>
    <button class="primary" @click="edit(true)">{{tr('新增聊天室','New chat')}}</button>
  </main>
  <main v-else class="loading">{{status==='down'?tr('連不上 NovaHub','Cannot reach NovaHub'):tr('連線中…','Connecting…')}}<button v-if="status==='down'" @click="refresh(true)">{{tr('重新連線','Reconnect')}}</button></main>
  </OwnerCanvas>
  <CommunitySurface v-if="isLocal" ref="communityView" :catalog="catalog" :notifications="socialCounts" @notifications="notifications()" @directory="menu=true" @back="backToChat"/>
  <section v-if="visited.length" v-show="pageOpen" class="own-pages" :inert="!!modal">
    <div class="returnBar narrow-only"><button class="icon" :title="tr('開啟選單','Open menu')" :aria-label="menuLabel" @click="menu=true"><Menu/></button><b class="crop">{{pages.find(p=>p.id===pageOpen)?.name}}</b></div>
    <OwnPage v-for="id in visited" :key="id" :page="pages.find(p=>p.id===id)" :shown="pageOpen===id" :hue="palette[appearance.tint]" :api="api"/>
  </section>
  <RoomDetails v-if="allowDetails&&detailsOpen" :room="room" :online="!!guestOrigin" :guests="joined" :agents="people" :targets="targets" :marks="deskMarks" :names="names" :status="agentState"
    :inert="!!modal" @dismiss="detailsOpen=false" @panel="openPanel" @manage="changing(room)" @members="dialog('visitors')" @mention="deskMention" @locate="locate"/>
  <div v-if="trashNotice&&(!modal||(modal==='trash'&&trashEntry.after&&!trashNotice.undo.length))" class="trash-toast" role="status" :class="{above:!!modal}">
    <span>{{trashNotice.text}}</span>
    <button v-if="trashNotice.undo.length" :disabled="busy" @click="manageTrash('restoreRooms',trashNotice.undo)"><RotateCcw/>復原</button>
    <button aria-label="關閉通知" @click="trashNotice=null"><X/></button>
  </div>
  <DailyDesk ref="desk" v-if="isLocal&&loadedSettings&&settings.ready" :api="api" :desktop="desktopInbox" :can-open="canOpenDesk"
    :rows="socialView?.deskRows||[]" :active-item="socialView?.activeItem" :health="socialView?.deskSources"
    :rooms="rooms" :destinations="destinations" :sites="deskSites" :stage="socialDraft" :place="(...a)=>socialView?.placeDesk(...a)"
    @site-order="rail.orderSites" @preferences="deskPrefs=$event" @locate="locateNative" @room="shortcut" @web="openPersonal" @notice="toast"
    @people="id=>{peopleStart={person:id,back:socialOpen};dialog('extensions')}" @extensions="openMarket" @refresh="personalCommand()"/>
  <WebArchive v-if="archiveView" :sites="archiveSites" :initial="archiveView==='all'?'':archiveView" :api="api" :rows="archives" @close="archiveView=''" @refresh="fetchArchives" @locate="findArchived"/>
  <SelectionReview @collect="text=>{selection.selection=text;keepSelection()}" v-if="selection" ref="selectionView" :context="selection" :api="api" :rows="archives" :enabled="archiveSites.includes(selection.site)" :destinations="destinations" @close="selection=null" @refresh="fetchArchives" @back="handBack" @prepare="stageWeb"/>
  <Teleport v-if="modal==='extensions'&&isLocal" to="#owner-people" :disabled="!peopleStart"><ExtensionHub :market-start="marketStart" @archive="manageHistory" @excerpt="reviewText" :key="peopleStart?'people':'extensions'" :people-start="peopleStart" :api="api" :web-enabled="!!desktopInbox" :opened-sites="personal.opened" @open-web="openPersonal" @web-change="personalCommand()" :drafts="extensionDrafts" :local="socialView?.extensionInbox||[]" :local-reply="socialView?.extensionReply" @close="leaveExtensions" @locate="locateNative"/></Teleport>
  <div v-else-if="modal==='trash'" class="veil" @click.self="!busy&&close()">
    <RoomTrash ref="removal" :key="trashEntry.after||'initial'" :entry="trashEntry" :rooms="rooms" :trash="trash" :busy="busy"
      @run="manageTrash" @close="close" @clear="error=''">
      <div v-if="error" class="warn" role="alert">{{error}}</div>
    </RoomTrash>
  </div>
  <div v-else-if="modal==='workspace'" class="veil" :class="{conceal:panel==='compare'}" @click.self="close">
    <WorkspacePanel :key="panelRun" :view="panel" :room="room" :rooms="rooms" :source="source" :history="allMessages" :templates="templates"
      :preferences="preferences" @preference="preference"
      :design-target="communityOpen?(communityDirectory?.canDesign?'社群空間':''):tr('聊天','Chats')"
      :meta="{...meta,sound}" :community="isLocal" :social="socialCounts" :agents="agents" :tools="toolTitles" :names="names" :status="agentState" :api="api" :error="error" :failed="failed" :trash="trash.length" :online="!!guestOrigin" :outside="outside" :extras="extras" :facts="facts"
      @close="close" @go="panelGo" @settings="setting" @sound="toggleSound" @refresh="refresh(true)" @template="template" @edit-template="editTemplate" :remove-template="removeTemplate"
      @open="openPanel" @fork="fork" @prepare="prepare" @archive="removed=>go(removed?fallback(rooms):current)"/>
  </div>
  <div v-else-if="modal" class="veil" @click.self="close">
    <section class="dialog" :class="{wide:['room','permissions','capabilities','pages'].includes(modal)}" role="dialog" aria-modal="true" :aria-label="heading">
      <div class="dialog-head"><button v-if="settingsBack" class="icon back-settings" :aria-label="tr('返回設定','Back to settings')" @click="returnSettings"><ChevronLeft/></button><h2>{{heading}}</h2><button :title="tr('關閉','Close')" class="icon" @click="close"><X/></button></div>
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
      <CapabilityCenter v-else-if="modal==='capabilities'" :api="api" :rooms="rooms" :current="current" :capabilities="capabilities"
        :catalog="catalog" :busy="busy" :queue="toolQueue" @change="changeCapability" @goto="q=>go(q.room,q.mid)"/>
      <OwnTools v-else-if="modal==='pages'" pages :api="api"/>
      <PhoneAccess v-else-if="modal==='phone'" :api="api" :beat="beat"/>
      <GuestAccess v-else-if="modal==='guests'" :api="api" :beat="beat"/>
      <RoomEditor v-else-if="modal==='room'" @trash="openTrash(false,room)" :blocked="form.room?room.blocked:form.blocked||{}" :model="form" :templates="templates" @use="startFrom" :catalog="catalog" :capabilities="capabilities" :tools="toolTitles" :sections="sections" :busy="busy" :models="codexModels" :claude-models="claudeModels" :claude-loading="loadingClaude" :claude-error="claudeProblem" :online="!!guestOrigin" @retry="loadClaude" @submit="save" @close="close"/>
      <MentionSettings v-else-if="modal==='permissions'" :key="current" :people="joined" :selected="permissionGuest" :agents="people" :busy="busy" :saved="savedAccess" :rev="room.rev" @change="savedAccess=''" @save="p=>operate('visitorSettings',p)" @invite="dialog('visitors')" @room="edit(false)"/>
      <Visitors v-else-if="modal==='visitors'" :people="room.visitors" :groups="room.inviteLinks" :agents="room.members" :links="links" :online="outside.guests==='open'" :busy="busy" @add="o=>operate('invite',o)" @revoke="id=>operate('revokeLink',{id})" @permissions="permissions" @remove="id=>operate('remove',{id})"/>
      <AgentSessions v-else-if="modal==='usage'" :room="room" :agents="['neon','claude','codex'].filter(a=>people.includes(a))" :sessions="{codex:codexSession,claude:claudeSession,neon:neonSession}" :allowed="capNames" :busy="busy"
        @edit="edit(false)" @reset="a=>operate('reset',{agent:a})"/>
      <RoomOrganizer v-else-if="modal==='organize'" :layout="layout" :rooms="all" @save="organize" @cancel="close"/>
      <div v-if="error" class="warn" role="alert">{{error}}</div>
    </section>
  </div>
</div>
</div>
</template>
