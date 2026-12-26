<script setup>
import {computed,nextTick,onMounted,onUnmounted,ref,watch} from 'vue'
import {CheckCheck,ChevronLeft,ChevronRight,Instagram,MessageCircle,AtSign,MessagesSquare,Settings2,X,EyeOff,Undo2,Eye,Check} from 'lucide-vue-next'
import SocialAvatar from './SocialAvatar.vue'
import SocialText from './SocialText.vue'
import {notices} from './setup'
import {socialTimeline,recentSenders,conversationId,socialTimeHint,linePreviewNote,instagramCount,visibleUpdates,notificationText} from './socialDisplay'
const host=window.chrome?.webview
const apps={
  instagram:{name:'Instagram',icon:Instagram},line:{name:'LINE',icon:MessageCircle},
  messenger:{name:'Messenger',icon:MessagesSquare},threads:{name:'Threads',icon:AtSign}
}
const states={starting:'正在連接 Windows 通知中心…',denied:'Windows 還沒允許 Agent Hub 讀取通知。',
  limited:'目前無法核對瀏覽器的通知來源，僅顯示可辨識的應用程式。',error:'暫時讀不到通知，稍後會自動重試。',paused:'所有來源已暫停。'}
const packet=ref(null),panel=ref(null),dock=ref(null),settings=ref(false),selected=ref(''),alert=ref(null)
const ignoredView=ref(false)
const rows=computed(()=>(packet.value?.items||[]).filter(x=>!x.ignored))
const ignored=computed(()=>(packet.value?.items||[]).filter(x=>x.ignored))
const now=ref(new Date())
const ordered=computed(()=>socialTimeline(rows.value,now.value))
const thread=ref('')
const recent=computed(()=>recentSenders(ordered.value,now.value))
const reasons={manual:'手動忽略',official:'官方帳號',merchant:'商家',promotion:'宣傳通知'}
const actionTitle=item=>(item.ignored?'保留':item.explicitKeep?'恢復自動判斷':'忽略')+
  (item.forThread?'這個對話':'這一則通知')
function setRule(item){
  command('rule:'+(item.ignored?'keep':item.explicitKeep?'auto':'ignore')+':'+item.key)
}
const props=defineProps({collapsed:Boolean,tasks:Number,api:Function})
const emit=defineEmits(['toggle','summary','tasks','feedback'])
const counts=computed(()=>Object.fromEntries(Object.keys(apps).map(id=>[id,rows.value.filter(x=>x.source===id&&x.unread).length])))
function last(id){
  const at=packet.value.lastReceived?.[id]
  return at?'最後收件 '+when(at):'尚未收件'
}
const recentPictures=computed(()=>{
  const seen=new Set(),pictures=[]
  for(const {item} of ordered.value){
    if(!item.avatar||seen.has(item.avatar)||item.avatarKind==='igLogo')continue
    seen.add(item.avatar)
    pictures.push(item)
    if(pictures.length===3)break
  }
  return pictures
})
const unread=computed(()=>rows.value.filter(x=>x.unread).length)
const current=computed(()=>rows.value.filter(x=>thread.value?conversationId(x)===thread.value:!selected.value||x.source===selected.value))
const threadHead=computed(()=>thread.value?ordered.value.find(r=>conversationId(r.item)===thread.value)?.item:null)
const lineKey=computed(()=>!settings.value&&threadHead.value?.direct&&threadHead.value.source==='line'?threadHead.value.key:'')
const autoIG=computed(()=>packet.value.instagramSync)
const igStatus=computed(()=>{
  const s=autoIG.value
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
  if(!s?.enabled)return '已暫停逐則同步，仍會收到 LINE 通知。'
  if(s.state==='storage')return '加密紀錄無法讀寫，已暫停同步。'
  if(s.state==='login')return '還沒和 LINE 配對，目前只有 LINE 的通知預覽。'
  if(s.state==='helper-changed')return 'LINE 讀取程式不完整，請重新安裝 Agent Hub。目前只有通知預覽。'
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
function recentLine(event){
  if(!event.isTrusted||!lineKey.value||!panel.value?.open||document.hidden||!document.hasFocus())return
  clearPeek()
  const key=lineKey.value,request=crypto.randomUUID().replaceAll('-','').slice(0,16)
  peek.value={key,request,pending:true}
  command('line-recent:'+request+':'+key)
  peekTimeout=setTimeout(()=>{
    if(peek.value?.request!==request)return
    clearPeek();peek.value={error:'連線逾時，未更新來訊。'}
  },40000)
}
function receivedLine(data){
  if(!peek.value?.pending||data.request!==peek.value.request||data.key!==lineKey.value||!panel.value?.open||
     document.hidden||!document.hasFocus())return
  clearTimeout(peekTimeout)
  if(data.state==='ok'&&Array.isArray(data.messages)&&data.messages.length<=5&&data.messages.every(
    m=>m?.Who==='other'&&typeof m.Text==='string'&&Number.isSafeInteger(m.At)&&m.At>0)){
    peek.value={messages:data.messages,partial:data.partial}
  }else{
    const reasons={'no-match':'這一頁沒有符合通知時間與內容的來訊，未顯示對話。',identity:'無法唯一確認 LINE 聯絡人或通知。',login:'LINE 需要重新配對。',changed:'對話狀態已改變，請重新查看。',busy:'正在處理上一筆查詢，請稍後再試。'}
    peek.value={error:reasons[data.state]||'目前無法讀取近期來訊。'}
  }
}
const nickname=ref(''),asGroup=ref(false)
const edited=computed(()=>nickname.value.trim()!==(threadHead.value?.igName||'')||asGroup.value!==!!threadHead.value?.igGroup)
function saveIdentity(){
  const item=threadHead.value
  if(item?.igLabel&&edited.value)command('ig:'+(asGroup.value?'1':'0')+':'+item.key+':'+nickname.value.trim())
}
const filtered=computed(()=>ignored.value.filter(x=>!selected.value||x.source===selected.value))
const visible=computed(()=>ignoredView.value?filtered.value:current.value)
const allRows=computed(()=>!thread.value&&!selected.value&&!ignoredView.value?ordered.value:socialTimeline(visible.value,now.value))
const expanded=ref(new Set())
const timeline=computed(()=>visibleUpdates(allRows.value,expanded.value))
function toggleUpdates(id){
  if(expanded.value.has(id))expanded.value.delete(id)
  else expanded.value.add(id)
  reportImages()
}
const off=k=>packet.value?.off.includes(k)
const statusText={ready:'收件列表已連線',account:'IG 收件帳號尚未核對成功',signingIn:'登入視窗開著，完成後會自動連線',starting:'連線中',paused:'已暫停',closed:'請先啟動 LINE',
  empty:'暫時無法辨識收件列表',search:'LINE 搜尋中，已暫停',prompt:'需要在原平台確認',login:'需要登入',route:'非收件列表，已停止',error:'連線失敗'}
function status(id){
  if(off(id))return '已暫停'
  if(packet.value.sources?.[id])return statusText[packet.value.sources[id]]||'檢查中'
  return rows.value.some(x=>x.source===id)?'已收到 Windows 通知':'等待可辨識的 Windows 通知'
}
const command=cmd=>host?.postMessage('social:'+cmd)
// Off until the owner has read what this does. The service keeps the answer, the desktop program acts on it.
const agreed=computed(()=>packet.value?.agreed!==false),deciding=ref(false),refusal=ref('')
async function agree(){
  if(deciding.value)return
  deciding.value=true;refusal.value=''
  try{await props.api('setup',{op:'settings',agree:'social'});command('consent');settings.value=true}
  catch(e){refusal.value=e.message}finally{deciding.value=false}
}
const signed=id=>!!packet.value?.login?.[id]
const signing=id=>packet.value?.signing===(id==='line'?'line':'site')
// A row leads to the real conversation. An older desktop program cannot do that yet and keeps the Hub view.
const opens=computed(()=>!!packet.value?.opens),opened=ref('')
function visit(item){
  opened.value=''
  if(opens.value){hide();command('open:'+item.key)}
  else if(!panel.value?.open)open(item.source,conversationId(item))
  else if(item.unread)command('read:'+item.key)
}
function arrived({source,result}){
  if(!Object.hasOwn(apps,source)||result==='opened')return
  const name=apps[source].name
  const text=result==='failed'?'打不開 '+name+'。':source==='line'?'找不到唯一符合的聊天室，已切到 LINE。':'找不到這個對話的網址，已改開 '+name+' 收件匣。'
  if(panel.value?.open)opened.value=text
  else emit('feedback',text)
}
const label=item=>apps[item.source].name.toLowerCase()===item.title.toLowerCase()?apps[item.source].name:apps[item.source].name+' · '+item.title
// Only totals leave the widget. Decode success is distinct from an item
// having an image string, and a hidden dialog has no painted rows.
let lastReport='',scheduled=false
function reportImages(){
  if(scheduled)return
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
const when=ts=>new Date(ts).toLocaleString('zh-TW',{month:'numeric',day:'numeric',hour:'2-digit',minute:'2-digit',hour12:false})
let timer,pendingKey=''
function hide(){clearTimeout(timer);alert.value=null}
function surface(nativeForeground=false){
  if(!pendingKey||document.hidden||(!nativeForeground&&!document.hasFocus())||panel.value?.open)return
  const item=rows.value.find(x=>x.key===pendingKey&&x.unread&&!x.imported&&!x.listOnly)
  pendingKey=''
  if(!item)return
  hide();alert.value=item;timer=setTimeout(hide,6500)
}
function blur(){hide();clearPeek()}
function visibleAgain(){if(document.hidden)blur();else surface()}
function open(source='',id=''){
  expanded.value.clear()
  if(!panel.value)return
  clearPeek()
  pendingKey=''
  now.value=new Date()
  thread.value=id
  nickname.value=threadHead.value?.igName||''
  asGroup.value=!!threadHead.value?.igGroup
  hide();opened.value='';selected.value=source;settings.value=false;ignoredView.value=false
  if(!panel.value.open)panel.value.showModal()
  reportImages()
}
defineExpose({open})
function markVisible(){
  if(thread.value){
    const item=threadHead.value
    if(item)command('read-thread:'+item.key)
  }else command(selected.value?'read-source:'+selected.value:'read')
}
function receive({data}){
  if(data?.type==='hub-line-recent'){receivedLine(data);return}
  if(data?.type==='hub-social-opened'){arrived(data);return}
  if(data?.type!=='hub-social-v1'||!Array.isArray(data.items)||!Array.isArray(data.off)||
     !data.items.every(v=>v&&Object.hasOwn(apps,v.source)&&typeof v.key==='string'))return
  const previous=packet.value
  packet.value={...data,items:data.items.map(x=>x.igLabel?{...x,title:x.igLabel}:x)}
  emit('summary',{total:unread.value,line:counts.value.line,messenger:counts.value.messenger,instagram:counts.value.instagram})
  now.value=new Date()
  reportImages()
  nextTick(()=>command('displayed:'+data.items.length))
  if(alert.value){
    const live=rows.value.find(x=>x.key===alert.value.key&&x.unread&&!x.ignored)
    if(live)alert.value=live
    else hide()
  }
  if(pendingKey&&!rows.value.some(x=>x.key===pendingKey&&x.unread))pendingKey=''
  if(panel.value?.open||(!data.arrival&&!data.pop))return
  // New hosts identify the new item. An older WebView packet can be matched
  // against its preceding snapshot, never against arbitrary old unread rows.
  const known=new Set(previous?.items.map(x=>x.key))
  const next=rows.value.find(x=>x.unread&&!x.imported&&!x.listOnly&&
    (data.arrival?x.key===data.arrival:previous&&!known.has(x.key)))
  if(!next||previous?.items.some(x=>x.key===next.key&&x.unread&&!x.ignored))return
  pendingKey=next.key
  if(data.pop)surface(true)
}
onMounted(()=>{
  if(!host?.addEventListener)return
  host.addEventListener('message',receive)
  window.addEventListener('blur',blur)
  window.addEventListener('focus',visibleAgain)
  document.addEventListener('visibilitychange',visibleAgain)
  command('hello')
})
onUnmounted(()=>{
  blur();host?.removeEventListener?.('message',receive)
  window.removeEventListener('blur',blur);window.removeEventListener('focus',visibleAgain)
  document.removeEventListener('visibilitychange',visibleAgain)
})
</script>
<template>
  <section v-if="packet" ref="dock" data-section="social" class="social-dock">
    <div class="label">
      <button class="fold" :aria-expanded="!collapsed" aria-controls="recent-senders" @click="$emit('toggle')">
        <ChevronRight/><span class="crop">最近來訊</span>
      </button>
      <button v-if="agreed" class="social-open" @click="open()" :title="'全部通知 · '+unread+' 則未讀'">
        全部通知
      </button>
    </div>
    <button v-if="!agreed" v-show="!collapsed" id="recent-senders" class="social-offer" @click="open()">收 LINE、IG、Messenger、Threads 的來訊</button>
    <div v-else v-show="!collapsed" id="recent-senders">
      <p v-if="!recent.length" class="recent-empty">尚無個人來訊</p>
      <div v-for="r in recent" :key="r.id" class="social-person">
      <button class="social-chat" :class="{unread:r.unread}"
        :aria-label="apps[r.item.source].name+'，'+r.item.title+(r.item.igPending?'，待確認':'')+'，'+r.unread+' 則未讀'"
        :title="label(r.item)+' · '+r.stamp+(linePreviewNote(r.item)?'\n'+linePreviewNote(r.item):'')+(instagramCount(r.item)?'\nHub 累計 '+r.unread+' 筆未讀通知':'')+(notificationText(r.item)?'\n'+notificationText(r.item):'')+(r.unreadItem?'\n另有未讀 · '+(notificationText(r.unreadItem)||'通知'):'')" @click="visit(r.item)">
        <SocialAvatar :item="r.item" :app="apps[r.item.source]" @settled="reportImages"/>
        <span class="social-lines">
          <span><strong class="crop"><SocialText :text="r.item.title"/></strong><time :title="socialTimeHint(r.item)">{{r.stamp}}</time></span>
          <span><small class="crop"><span v-if="r.item.igPending" class="ig-pending">待確認 · </span><SocialText :text="notificationText(r.item)||apps[r.item.source].name"/></small><b v-if="r.unread&&!r.unreadItem" :title="'Hub 累計 '+r.unread+' 筆未讀通知'">{{r.unread>99?'99+':r.unread}}</b></span>
          <span v-if="r.item.nativeCount>1&&linePreviewNote(r.item)" class="line-batch">{{linePreviewNote(r.item)}}</span>
          <span v-if="r.unreadItem" class="older-unread" :title="socialTimeHint(r.unreadItem)">
            <small class="crop">未讀 · <SocialText :text="notificationText(r.unreadItem)||apps[r.item.source].name"/></small><b>{{r.unread>99?'99+':r.unread}}</b>
          </span>
        </span>
      </button>
      <button v-if="opens" class="social-peek" title="只在 Hub 查看，不送已讀" :aria-label="'只在 Hub 查看 '+r.item.title" @click="open(r.item.source,r.id)"><Eye/></button>
      </div>
    </div>
  </section>
  <Teleport to="body" v-if="packet">
    <div v-if="alert" class="social-pop" role="status">
      <button class="social-jump" @click="opens?visit(alert):open(alert.source)">
        <SocialAvatar :item="alert" :app="apps[alert.source]"/>
        <span class="social-copy"><strong><SocialText :text="label(alert)"/></strong><span><SocialText :text="notificationText(alert)||''"/></span>
          <small v-if="alert.nativeCount>1&&linePreviewNote(alert)">{{linePreviewNote(alert)}}</small>
        </span>
      </button>
      <button class="icon" aria-label="關閉提示" @click="hide"><X/></button>
    </div>
    <dialog ref="panel" class="social-panel" aria-labelledby="social-title" @keydown.stop @close="clearPeek();reportImages()" @click.self="panel.close()">
      <section>
        <div class="social-top">
          <button v-if="agreed&&settings" class="icon" aria-label="返回通知" @click="settings=false;reportImages()"><ChevronLeft/></button>
          <button v-else-if="thread" class="icon" aria-label="返回全部通知" @click="open()"><ChevronLeft/></button>
          <span v-if="!settings&&!thread&&!selected&&!ignoredView&&recentPictures.length" class="recent-pictures" aria-hidden="true">
            <SocialAvatar v-for="(item,i) in recentPictures" :key="item.key" :item="item" :app="apps[item.source]"
              :style="{zIndex:3-i}" @settled="reportImages"/>
          </span>
          <h2 id="social-title" class="crop"><SocialText :text="!agreed?'社群收件匣':settings?'通知來源':threadHead?.title||'通知'"/></h2>
          <button v-if="agreed&&!settings&&!ignoredView" class="social-read" :disabled="!current.some(x=>x.unread)"
            @click="markVisible"><CheckCheck/>{{thread?'此對話已讀':selected?'此平台已讀':'全部標為已讀'}}</button>
          <button v-if="agreed&&!settings" class="icon" aria-label="通知來源" title="通知來源" @click="settings=true"><Settings2/></button>
          <button class="icon" aria-label="關閉社群通知" @click="panel.close()"><X/></button>
        </div>
        <div v-if="!agreed" class="social-consent">
          <p>{{notices.social.does}}</p><p class="risk">{{notices.social.risk}}</p><p>{{notices.social.keeps}}</p>
          <p v-if="refusal" role="alert">{{refusal}}</p>
          <div><button class="agree" :disabled="deciding" @click="agree">我了解風險，開啟</button><button @click="panel.close()">先不要</button></div>
        </div>
        <template v-else>
        <div v-if="opened" class="social-state" role="status">{{opened}}</div>
        <div v-if="states[packet.state]" class="social-state ig-recheck" role="status"><span>{{states[packet.state]}}</span>
          <button v-if="packet.state==='denied'" @click="command('windows')">允許讀取通知</button></div>
        <div v-if="packet.historyError" class="social-state" role="alert">無法讀寫本機加密紀錄，部分通知可能無法在重開後還原。</div>
        <div v-if="!off('instagram')&&packet.sources?.instagram==='account'&&(settings||selected==='instagram'||!selected)" class="social-state ig-recheck" role="status">
          <span>IG 收件匣和通知的身分對不上。請按「登入」確認是同一個 IG 帳號，完成後會自動核對。原有通知會保留。</span>
          <button @click="command('recheck-ig')">重新核對</button>
        </div>
        <div v-if="settings" class="social-settings">
          <label v-for="(app,id) in apps" :key="id">
            <span :class="['social-icon',id]"><component :is="app.icon"/></span>
            <span>{{app.name}}<small>{{status(id)}}</small><small>{{last(id)}}</small></span>
            <button v-if="id!=='line'&&!off(id)" type="button" class="sign" :disabled="!!packet.signing" @click.prevent="command((signed(id)&&packet.sources?.[id]!=='login'?'logout:':'login:')+id)">{{signing(id)?'登入中…':signed(id)&&packet.sources?.[id]!=='login'?'登出':'登入'}}</button>
            <input type="checkbox" :aria-label="app.name" :checked="!off(id)" @change="command('toggle:'+id)">
          </label>
          <p v-if="!off('messenger')&&packet.messengerSync">Messenger · {{packet.messengerSync.watching&&packet.sources?.messenger==='ready'?'正在接收私訊預覽':'等待收件匣連線'}}。只保留收件列表實際顯示的內容，不開聊天室。平台合併或截短的訊息可能不完整。</p>
          <label v-if="autoIG&&!off('instagram')">
            <span class="social-icon instagram"><Instagram/></span>
            <span>IG 私訊逐則同步<small>{{igStatus}}</small><small>只讀收件匣載入的來訊，不開聊天室。近 24 小時的漏訊可補回部分內容。</small></span>
            <input type="checkbox" aria-label="IG 私訊逐則同步" :checked="autoIG.enabled" @change="command(autoIG.enabled?'ig-sync-pause':'ig-sync-resume')">
          </label>
          <label v-if="autoLine&&!off('line')">
            <span class="social-icon line"><component :is="apps.line.icon"/></span>
            <span>LINE 私訊逐則同步<small>{{lineStatus}}</small><small>{{signed('line')?'來訊以 Windows 帳戶加密保留。暫停同步會保留原紀錄。':'用手機掃碼配對。這是非官方連線，會占用一台裝置，手機上的其他登入可能被登出。'}}</small></span>
            <button type="button" class="sign" :disabled="!!packet.signing" @click.prevent="command((signed('line')&&autoLine.state!=='login'?'logout:':'login:')+'line')">{{signing('line')?'配對中…':signed('line')&&autoLine.state!=='login'?'解除配對':'配對'}}</button>
            <input type="checkbox" aria-label="LINE 私訊逐則同步" :checked="autoLine.enabled" @change="command(autoLine.enabled?'line-sync-pause':'line-sync-resume')">
          </label>
          <p>「最近來訊」依最後來訊時間排序，已讀也列入。「約」表示根據相對時間或首次觀測估算。滑鼠停在時間上可查看來源。方向不明或最後一句是你傳的，保留先前確認的來訊。</p>
          <p>官方帳號、商家和明確的宣傳通知會移到「已忽略」，不跳提示、不計入未讀。一般群組會保留。若有誤判，可以在「已忽略」按保留。</p>
          <p>關閉來源會停止檢查並清除該平台的本機紀錄。重新開啟時會重新匯入未讀預覽。</p>
        </div>
        <template v-else>
          <div v-if="!thread" class="social-filter" aria-label="篩選平台" @click="reportImages">
            <button :aria-pressed="!selected" @click="selected=''">全部</button>
            <button v-for="(app,id) in apps" :key="id" :data-social-source="id" :aria-pressed="selected===id" @click="selected=id">{{app.name}}<b v-if="counts[id]">{{counts[id]}}</b></button>
          </div>
          <div v-if="!thread" class="mail-tabs" aria-label="通知分類" @click="reportImages">
            <button :aria-pressed="!ignoredView" @click="ignoredView=false">收件匣 <span>{{current.length}}</span></button>
            <button @click="panel.close();emit('tasks')">待處理 <span>{{tasks}}</span></button>
            <button :aria-pressed="ignoredView" @click="ignoredView=true">已忽略 <span>{{filtered.length}}</span></button>
          </div>
          <div v-if="thread" class="source-note">{{apps[selected].name}} · {{current.length}} 則 Hub 通知</div>
          <div v-else-if="selected" class="source-note">{{status(selected)}} · {{last(selected)}}</div>
          <form v-if="threadHead?.igLabel" class="ig-identity" @submit.prevent="saveIdentity">
            <span v-if="threadHead.igPending">等待 IG 收件匣核對名稱，這個對話也可能是群組。</span>
            <span v-else-if="threadHead.igGroup">已設為群組，仍會保留通知。</span>
            <span v-else-if="!threadHead.igName">名稱已從 IG 收件匣同步。</span>
            <label>本機暱稱<input v-model="nickname" maxlength="24" autocomplete="off" placeholder="選填，留空使用自動名稱"></label>
            <button type="submit" :disabled="!edited">儲存</button>
            <label><input type="checkbox" v-model="asGroup">群組，不列入最近來訊</label>
          </form>
          <div class="social-list" :key="thread+selected+ignoredView">
            <div v-if="lineKey" class="line-peek">
              <div class="peek-head">
                <strong>{{autoLine?.enabled?'LINE 私訊 · 自動同步':'LINE 近期來訊'}}</strong>
                <button v-if="peek" @click="clearPeek">{{peek.pending?'取消':'收起'}}</button>
                <button v-else @click="recentLine">查看近期來訊</button>
              </div>
              <small v-if="!peek&&autoLine?.enabled">{{linePreviewNote(threadHead)||'新來訊會自動列在下方，不送已讀。'}}</small>
              <small v-else-if="!peek">按下後唯讀核對此私訊最近一頁，最多顯示 5 則對方傳來的文字。離開即清除，不送已讀。</small>
              <small v-else-if="peek.pending" role="status">正在核對聯絡人與近期來訊…</small>
              <small v-else-if="peek.error" role="alert">{{peek.error}}</small>
              <template v-else>
                <small v-if="!peek.messages.length">最近一頁沒有可讀取的對方文字訊息。</small>
                <small v-if="peek.partial">部分訊息非文字或無法讀取，以下內容可能不完整。</small>
                <div v-for="(message,i) in peek.messages" :key="i" class="peek-entry">
                  <time>{{precise(message.At)}}</time><SocialText :text="message.Text"/>
                </div>
              </template>
            </div>
            <p v-if="!visible.length">{{off(selected)?'此來源已暫停。':ignoredView?'沒有已忽略的通知。':'尚未收到可辨識的通知。'}}</p>
            <template v-for="{item,heading,clock,gap,updates} in timeline" :key="item.key">
            <div v-if="heading" class="social-day" role="heading" aria-level="3">{{heading}}</div>
            <div :class="['social-item',{fresh:item.unread&&!item.ignored,gap}]">
            <button class="social-row" :disabled="!!item.ignored"
              :aria-label="(item.unread?'未讀，':'')+apps[item.source].name+'，'+item.title+'，'+notificationText(item)"
              :title="item.ignored?reasons[item.ignored]:opens?'在 '+apps[item.source].name+' 開啟':item.unread?'只在 Hub 標為已讀':'已查看'" @click="(opens||item.unread)&&!item.ignored&&visit(item)">
              <SocialAvatar :item="item" :app="apps[item.source]" @settled="reportImages"/>
              <span class="social-copy"><small>{{apps[item.source].name}}{{item.igPending?' · 待確認':item.igGroup?' · 群組':''}} <time :title="socialTimeHint(item)">{{clock}}</time></small>
                <strong v-if="label(item)!==apps[item.source].name"><SocialText :text="item.title"/></strong><span v-if="item.preview" :class="{'line-message':lineKey&&item.lineSync||thread&&(item.messengerOrder||item.source==='instagram')}"><SocialText :text="lineKey&&item.lineBody||thread&&(item.messengerBody||item.igBody)||notificationText(item)"/></span>
                <small v-if="item.ignored" class="reason">{{reasons[item.ignored]}}</small>
                <small v-else-if="item.igBody&&item.imported" class="source-count">IG · 已同步的歷史來訊</small>
                <small v-else-if="!instagramCount(item)&&item.listOnly" class="source-count">從收件列表補入 · 原平台已讀</small>
                <small v-else-if="linePreviewNote(item)" class="source-count">{{linePreviewNote(item)}}</small>
                <small v-else-if="item.messengerOrder&&item.nativeCount>1" class="source-count">Messenger 收件時有 {{item.nativeCount}} 則未讀</small>
                <small v-else-if="!instagramCount(item)&&item.nativeCount>1&&!item.lineSync" class="source-count">收件時有 {{item.nativeCount}} 則未讀 · 僅顯示最新一則</small>
              </span>
              <i v-if="item.unread&&!item.ignored" aria-hidden="true"/>
            </button>
            <button v-if="(item.source==='line'||item.source==='messenger')&&item.direct&&!thread&&!item.ignored&&conversationId(item)" class="social-rule ig-manage" :title="opens?'只在 Hub 查看，不送已讀':null" :aria-label="'查看通知對話 '+item.title" @click="open(item.source,conversationId(item))">{{opens?'預覽':'對話'}}</button>
            <button v-if="item.igLabel&&!thread&&!item.ignored" class="social-rule ig-manage" :aria-label="'管理 '+item.igLabel" @click="open('instagram',conversationId(item))">管理</button>
            <button v-if="opens&&item.unread&&!item.ignored&&!thread" class="social-rule" title="只在 Hub 標為已讀" :aria-label="'只在 Hub 將 '+item.title+' 標為已讀'" @click="command('read:'+item.key)"><Check/><span>已讀</span></button>
            <button class="social-rule" :title="actionTitle(item)" :aria-label="actionTitle(item)" @click="setRule(item)">
              <Undo2 v-if="item.ignored||item.explicitKeep"/><EyeOff v-else/>
              <span>{{item.ignored?'保留':item.explicitKeep?'自動':'忽略'}}</span>
            </button>
            </div>
            <button v-if="updates" class="ig-updates" type="button" :aria-expanded="expanded.has(updates.id)"
                    @click="toggleUpdates(updates.id)">
              <ChevronRight/>{{expanded.has(updates.id)?'收合':'展開'}}先前 {{updates.older}} 次數量更新
              <small v-if="updates.unread">· {{updates.unread}} 筆未讀</small>
            </button>
            </template>
          </div>
          <div class="social-foot">{{ignoredView?'保留後回到收件匣。對話可恢復提醒，無法辨識對話時只保留這一則。':opens?'點一則會開啟原平台的對話，對方可能看到已讀。右側的已讀與忽略只在 Hub 生效。':thread?'僅顯示這個對話在 Hub 收到的通知。已讀與忽略只在 Hub 生效。':'已讀與忽略只在 Hub 生效。通知預覽以 Windows 帳戶加密。'}}</div>
        </template>
        </template>
      </section>
    </dialog>
  </Teleport>
</template>
<style scoped>
.social-panel,.social-pop{color:var(--ink);background:var(--paper);border:1px solid var(--line);border-radius:18px;box-shadow:0 15px 54px #0003;font:inherit}
.social-panel{width:min(530px,94vw);margin:auto;padding:0;overflow:hidden}
.social-panel::backdrop{background:#0c0e1b65}
.social-offer{display:block;width:calc(100% - 16px);margin:2px 8px 6px;padding:9px 11px;border-radius:10px;text-align:left;font-size:13px;line-height:1.5;color:var(--muted);background:var(--input)}
.social-offer:hover{color:var(--blue)}
.social-consent{padding:2px 20px 20px}.social-consent p{margin:0 0 11px;font-size:14px;line-height:1.7;color:var(--muted)}.social-consent .risk{color:var(--ink)}
.social-consent div{display:flex;gap:9px;margin-top:16px}.social-consent button{padding:9px 16px;border-radius:10px;font-size:14px;font-weight:550;color:var(--blue);background:var(--light)}
.social-consent .agree{background:var(--action);color:#fff}
.social-settings .sign{flex:none;margin-left:auto;padding:6px 11px;border-radius:9px;font-size:13px;font-weight:550;color:var(--blue);background:var(--light)}.social-settings .sign:disabled{opacity:.6}.social-settings .sign+input{margin-left:6px}
.social-panel section{display:flex;flex-direction:column;max-height:min(78dvh,680px);min-height:0}
.social-top,.social-filter,.social-row,.social-pop,.social-jump,.social-settings label,.social-read{display:flex;align-items:center}
.social-top{padding:14px 16px;gap:6px}.social-top h2{font-size:18px;flex:1;margin:0}
.social-read{color:var(--blue);font-size:13px;gap:5px;padding:6px}.social-read svg{width:16px}.social-read:disabled{opacity:.48}
.social-filter{gap:4px;flex-wrap:wrap;padding:0 16px 13px;border-bottom:1px solid var(--line)}
.social-filter button{font-size:13px;padding:5px 10px;border-radius:9px;color:var(--muted)}
.social-filter button[aria-pressed=true]{background:var(--action);color:white}
.social-list,.social-settings{overflow:auto;overscroll-behavior:contain;padding:6px 10px}
.social-row,.social-jump{gap:13px;text-align:left;width:100%;padding:11px;border-radius:11px}
.social-row:hover,.social-jump:hover,.social-settings label:hover{background:var(--hover)}
.social-row i{height:8px;width:8px;border-radius:50%;background:var(--action)}
.mail-tabs{display:flex;align-items:center;gap:20px;padding:0 17px;border-bottom:1px solid var(--line)}
.mail-tabs button{height:39px;padding:0 2px;font-size:13px;border-bottom:2px solid transparent;color:var(--muted);border-radius:0}
.mail-tabs button[aria-pressed=true]{color:var(--blue);border-color:var(--blue);font-weight:600}
.mail-tabs span{font-size:12px;font-variant-numeric:tabular-nums}
.social-day{display:flex;align-items:center;gap:10px;position:sticky;top:-6px;z-index:1;padding:11px 10px 8px;background:var(--paper);color:var(--muted);font-size:12px;font-weight:600}
.social-day::after{content:"";height:1px;flex:1;background:var(--line)}
.social-item{display:flex;align-items:center;gap:2px;border-radius:11px;padding-right:5px;margin-bottom:4px}
.ig-updates{display:flex;align-items:center;gap:5px;margin:-2px 0 7px 60px;padding:5px 9px;border-radius:7px;font-size:12px;color:var(--blue)}
.ig-updates:hover{background:var(--hover)}
.ig-updates svg{width:14px;height:14px}
.ig-updates[aria-expanded=true] svg{transform:rotate(90deg)}
.ig-updates small{font-size:inherit;font-weight:650}
.social-item.gap{margin-top:13px;position:relative}
.social-item.gap::before{position:absolute;content:"";top:-7px;left:12px;right:12px;height:1px;background:var(--line)}
.social-copy time{font-variant-numeric:tabular-nums}
.social-item.fresh{background:var(--halo)}
.social-item .social-row{width:auto;min-width:0;flex:1;padding-right:6px}
.social-item .social-row:disabled{opacity:1;cursor:default;background:transparent;transform:none}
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
.social-copy .line-message{white-space:pre-wrap;overflow-wrap:anywhere;line-height:1.55;color:var(--text);padding:2px 0}
.social-copy strong{font-weight:600;font-size:14px}
.social-copy span,.social-settings p{color:var(--muted);font-size:13px}
.social-copy small,.social-settings small{display:flex;justify-content:space-between;color:var(--muted);font-size:12px}
.social-foot,.social-state{padding:11px 18px;color:var(--muted);font-size:12px;border-top:1px solid var(--line)}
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
.peek-head{display:flex;align-items:center;gap:10px;font-size:14px;margin-bottom:6px}
.peek-head button{margin-left:auto;color:var(--blue);font-size:13px;padding:7px 10px;border-radius:9px;background:var(--light)}
.line-peek small,.peek-entry time{display:block;color:var(--muted);font-size:12px;line-height:1.6}
.peek-entry{font-size:14px;white-space:pre-wrap;overflow-wrap:anywhere;line-height:1.6;margin-top:9px;border-top:1px solid var(--line);padding:9px 0 1px}
.peek-entry time{font-variant-numeric:tabular-nums;margin-bottom:3px}
.social-lines b{min-width:18px;padding:0 5px;border-radius:9px;background:var(--action);color:#fff;font:600 11px/18px "Segoe UI",sans-serif;text-align:center}
.social-filter b{margin-left:5px;font-size:11px}
.social-top h2{min-width:0}
.source-note{padding:8px 18px 0;font-size:12px;color:var(--muted)}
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
.recent-pictures{display:flex;align-items:center;isolation:isolate;flex:none;margin-right:4px}
.recent-pictures .sender{width:26px;height:26px;box-shadow:0 0 0 2px var(--paper)}
.recent-pictures .sender+.sender{margin-left:-10px}
.recent-pictures .sender :deep(i){display:none}
@media(max-width:460px){.recent-pictures{display:none}}
.social-jump{flex:1;min-width:0}
@media(max-width:500px){
  .social-rule{padding:10px 8px}
  .social-rule span{display:none}
  .social-filter{gap:2px;padding-inline:10px}
  .social-filter button{font-size:12px;padding:5px 7px}
}
</style>
