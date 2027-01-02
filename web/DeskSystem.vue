<script setup>
import {ref,computed,onMounted} from 'vue'
import {ChevronUp,ChevronDown,UserPlus,ShieldCheck,RefreshCw,Upload,Download,Puzzle} from 'lucide-vue-next'
import {tr} from './language'
import {pref,palette,saveLayout} from './desktopLayout'
import {uid,portable,importLayout} from './dailyDesk'
const props=defineProps({usage:Object,prefs:Object,data:Object,entries:Array,sites:Array,resources:Array,desktop:Boolean,conflicts:Array,catalog:Array,native:Function,api:Function,page:String,update:Function,busy:Boolean})
const emit=defineEmits(['error','refresh','note','extensions','site-order'])
const platform=ref('instagram'),label=ref(''),saving=ref(false),incoming=ref(null),q=ref(''),duration=ref(60)
const profiles=computed(()=>({study:tr('上課','Class'),work:tr('工作','Work'),game:tr('遊戲','Game'),quiet:tr('全靜音','Quiet')}))
const labelOf=id=>props.sites.find(s=>s.id===id)?.name||id
const current=computed(()=>props.entries.filter(e=>e.enabled&&e.kind!=='web'))
const folder=ref(''),local=ref([])
async function scan(){
 saving.value=true
 try{
  const result=await props.api('extensions',{op:'localMarket',folder:folder.value.trim()})
  local.value=result.catalog
  emit('note',tr('已檢視 '+result.catalog.length+' 個本機套件，略過 '+result.skipped+' 個資料夾。','Found '+result.catalog.length+' packages, skipped '+result.skipped+' folders.'))
 }catch(e){emit('error',e.message)}finally{saving.value=false}
}
const listings=computed(()=>[...local.value,...props.catalog,...props.entries.filter(e=>e.kind!=='web'&&![...local.value,...props.catalog].some(c=>c.id===e.id))]
 .filter(e=>(e.name+' '+e.kind+' '+e.description).toLowerCase().includes(q.value.toLowerCase())))
const installed=e=>props.entries.find(x=>x.id===e.id)
const download=ref('')
const edit=values=>props.update(d=>Object.assign(d.prefs,values))
function focus(id){
 edit({focus:id,until:id&&duration.value?Date.now()+duration.value*60000:0})
}
function move(i,step){
 const order=props.sites.map(s=>s.id),[site]=order.splice(i,1)
 order.splice(i+step,0,site)
 edit({order}).then(ok=>{if(ok)emit('site-order',order)})
}
async function account(){
 if(!label.value.trim()||saving.value)return
 saving.value=true
 try{
  await props.api('extensions',{op:'addAccount',platform:platform.value,label:label.value.trim(),confirmed:true})
  label.value='';emit('refresh');emit('note',tr('已加入側欄，請在新分頁登入','Added. Sign in from the sidebar.'))
 }catch(e){emit('error',e.message)}finally{saving.value=false}
}
function prepare(){
 download.value='data:application/json;charset=utf-8,'+encodeURIComponent(JSON.stringify(portable(props.data,pref.value,props.entries),null,2))
}
async function read(e){
 const f=e.target.files[0];e.target.value='';incoming.value=null
 if(!f)return
 try{if(f.size>600000)throw Error('Too large');incoming.value=importLayout(JSON.parse(await f.text()))}catch(err){emit('error',err.message)}
}
async function apply(){
 const f=incoming.value
 if(!f)return
 const ok=await props.update(d=>{
  Object.assign(d.prefs,f.prefs)
  for(const name of f.spaces)if(!d.spaces.some(s=>s.name===name))d.spaces.push({id:uid(),name,note:''})
  for(const r of f.recipes)if(!d.recipes.some(a=>a.name===r.name&&a.instruction===r.instruction))d.recipes.push(r)
 })
 if(ok){
  if(!saveLayout({...pref.value,tint:Object.hasOwn(palette,f.tint)?f.tint:pref.value.tint,dense:f.dense}))emit('error',tr('外觀無法儲存','Cannot save appearance'))
  emit('note',tr('已合併設定。擴充請逐一核對後加入。','Preferences merged. Review extensions individually.'))
  incoming.value.applied=true
 }
}
onMounted(()=>{if(props.page==='market')props.native('resources')})
</script>
<template>
 <fieldset v-if="page==='prefs'" class="d-stack" :disabled="busy">
  <h2>{{tr('偏好設定','Preferences')}}</h2>
  <section class="d-card d-stack">
   <h3>{{tr('專注模式','Focus')}}</h3>
   <small>{{tr('上課、工作與遊戲只提示已加星號的對話。全靜音會隱藏所有 NovaHub 新訊提示。','Only starred chats can interrupt class, work and games. Quiet suppresses all NovaHub alerts.')}}</small>
   <div class="d-line d-wrap"><select v-model.number="duration"><option v-for="t in [30,60,120,0]" :key="t" :value="t">{{t?t+' min':tr('手動關閉','Until off')}}</option></select>
    <button v-for="(n,k) in profiles" :key="k" :data-focus="k" :aria-pressed="prefs.focus===k&&(!prefs.until||prefs.until>Date.now())" @click="focus(k)">{{n}}</button>
    <button @click="focus('')">{{tr('關閉','Off')}}</button>
   </div>
   <small v-if="prefs.until>Date.now()">{{tr('結束時間','Ends')}} {{new Date(prefs.until).toLocaleTimeString()}}</small>
  </section>
  <section class="d-card d-stack" v-if="desktop">
   <h3>{{tr('全域快捷鍵','Global shortcuts')}}</h3>
   <div class="d-line"><label>{{tr('快速呼叫','Quick find')}}</label><select :value="prefs.hotkey||'K'" @change="edit({hotkey:$event.target.value})">
    <option v-for="key in ['K','J','N','Space','off']" :key="key" :value="key">{{key==='off'?tr('停用全域快捷鍵','Disable all'):'Ctrl + Alt + '+key}}</option></select></div>
   <small>Ctrl + Alt + P　{{tr('隱私遮罩','Privacy')}}　·　M　{{tr('迷你置頂','Mini')}}　·　U　{{tr('下一則未讀','Next unread')}}　·　B　{{tr('收藏','Save')}}　·　.　{{tr('切換網站','Switch site')}}</small>
   <small v-if="conflicts.length" role="alert">{{tr('這些按鍵被占用，改用視窗內 Ctrl+Shift+K。','Keys unavailable. Use Ctrl+Shift+K in NovaHub.')}} {{conflicts.join(', ')}}</small>
  </section>
  <section class="d-card d-stack">
   <h3>{{tr('顯示與側欄','Display and sidebar')}}</h3>
   <div class="d-line d-wrap">
    <select :value="prefs.font||''" @change="edit({font:$event.target.value})"><option value="">{{tr('預設字體','Default font')}}</option><option value="system">System UI</option><option value="jhenghei">微軟正黑體</option><option value="serif">Serif</option></select>
    <select :value="prefs.scale||100" @change="edit({scale:+$event.target.value})"><option v-for="n in [90,100,110,120]" :key="n" :value="n">{{n}}%</option></select>
    <label><input type="checkbox" :checked="prefs.compact" @change="edit({compact:$event.target.checked})">{{tr('緊湊間距','Compact')}}</label>
   </div>
   <div class="d-line"><button v-for="(value,key) in palette" class="d-swatch" :title="key" :key="key" :style="{background:value}" :aria-pressed="pref.tint===key" @click="saveLayout({...pref,tint:key})"></button></div>
   <div class="d-line" v-for="(s,i) in sites" :key="s.id"><span class="d-fill">{{s.name}}</span><button :disabled="i===0" @click="move(i,-1)"><ChevronUp/></button><button :disabled="i===sites.length-1" @click="move(i,1)"><ChevronDown/></button></div>
  </section>
  <section class="d-card d-stack">
   <h3>{{tr('搬移工作區設定','Portable workspace settings')}}</h3>
   <small>{{tr('包含主題名稱、配色、字體、快捷鍵、擴充清單、網站網域及自訂提示詞。檔案未加密，請檢查範本中的私人內容。不含訊息、聯絡人、帳號與登入。','Plain JSON includes space names, appearance, hotkeys, extension IDs, site domains and recipe text. Check for sensitive prompts. No chats, contacts or sessions.')}}</small>
   <div class="d-line d-wrap">
    <button @click="prepare"><Download/>{{tr('準備匯出','Prepare export')}}</button>
    <a v-if="download" :href="download" download="novahub-layout.json">{{tr('下載設定','Download')}}</a>
    <label class="d-upload"><Upload/>{{tr('匯入設定','Import')}}<input type="file" accept=".json" hidden @change="read"></label>
   </div>
   <template v-if="incoming">
    <p>{{incoming.spaces.length}} Spaces · {{incoming.recipes.length}} {{tr('個自訂範本','recipes')}} · {{incoming.prefs.scale}}% · {{incoming.prefs.hotkey}}</p>
    <small>{{tr('只合併分類及範本，更新顯示和快捷鍵。外部擴充需自行選取來源並審核。','Merge spaces and recipes. Apply appearance and shortcuts. Review each package separately.')}}</small>
    <button v-if="!incoming.applied" class="d-primary" @click="apply">{{tr('確認還原設定','Restore settings')}}</button>
    <small v-if="incoming.websites.length">{{tr('需自行重新加入的網站','Re-add manually')}} · {{incoming.websites.join(' · ')}}</small>
    <div v-for="id in [...incoming.extensions,...incoming.manual]" :key="id" class="d-line"><small class="d-fill">{{id}}</small>
     <button @click="emit('extensions',catalog.find(e=>e.id===id)?.location||'')">{{tr('核對擴充','Review')}}</button></div>
   </template>
  </section>
 </fieldset>
 <fieldset v-else class="d-stack" :disabled="busy||saving">
  <div class="d-line"><h2 class="d-fill">{{tr('擴充市集','Extension catalog')}}</h2><button @click="emit('extensions','')"><Puzzle/>{{tr('管理與加入本機套件','Manage packages')}}</button></div>
  <small>{{tr('本機目錄 · 內建網站、離線範例及已加入的社群套件。更新前先核對來源與權限。','Local catalog of bundled sites, offline samples and installed packages. Review changes before updating.')}}</small>
  <form class="d-line" @submit.prevent="scan">
   <input class="d-fill d-scan-path" v-model="folder" :placeholder="tr('本機擴充目錄路徑，每個套件一個子資料夾','Local package directory, one subfolder per extension')">
   <button :disabled="!folder.trim()" class="d-scan">{{tr('瀏覽目錄','Browse folder')}}</button>
  </form>
  <input type="search" v-model="q" :placeholder="tr('搜尋通訊平台與 Agent','Search platforms and agents')">
  <div class="d-grid">
   <section v-for="e in listings" :key="e.location||e.id" class="d-card d-stack">
    <div class="d-line"><strong class="d-fill">{{e.name}}</strong><small>{{e.version}}</small></div>
    <small v-if="local.includes(e)">{{e.location}}</small><small>{{e.description}}</small><small>{{e.capabilities.join(' · ')}}</small>
    <button :data-market="e.id" @click="emit('extensions',installed(e)&&!local.includes(e)?{id:e.id,instance:installed(e).instance}:e.location)"><ShieldCheck/>{{installed(e)?tr('檢查本機更新','Check source'):tr('檢視並加入','Review')}}</button>
   </section>
  </div>
  <template v-if="desktop">
   <section class="d-card d-stack">
    <h3>{{tr('加入另一個帳號','Add another account')}}</h3>
    <small>{{tr('新增獨立網站登入，僅在該分頁讀寫。不合併原平台的收件匣或同步設定。','Each account has a separate web profile. No automatic inbox merge or sync.')}}</small>
    <div class="d-line d-wrap">
     <select v-model="platform" class="d-platform"><option v-for="s in ['instagram','messenger','threads','discord','telegram']" :key="s" :value="s">{{s}}</option></select>
     <input maxlength="24" class="d-fill d-account" v-model="label" :placeholder="tr('帳號別名，例如 工作','Label, e.g. Work')">
     <button class="d-primary d-add-account" :disabled="!label.trim()" @click="account"><UserPlus/>{{tr('加入','Add')}}</button>
    </div>
   </section>
   <section class="d-card d-stack">
    <div class="d-line"><h3 class="d-fill">{{tr('網頁資源','Web resources')}}</h3><button @click="native('resources')"><RefreshCw/></button></div>
    <small>{{tr('估算值為各網站 WebView2 行程的工作集總和。請先切換或收合再休眠，網站連線可能暫停。','Estimated working sets per site. Switch away before sleeping. Connections may pause.')}}</small>
    <div class="d-line" v-for="r in resources" :key="r.site"><strong class="d-fill">{{labelOf(r.site)}}</strong><small>{{r.mb?r.mb+' MiB':'—'}}</small>
     <button :disabled="!r.available" @click="native('sleep:'+r.site)">{{r.suspended?tr('喚醒','Wake'):tr('休眠','Sleep')}}</button></div>
    <small v-if="!resources.length">{{tr('目前沒有開啟的網站。','No open tabs.')}}</small>
    <small>{{tr('可執行擴充僅於請求時啟動，沒有常駐工作程序。已啟用','Code extensions run per request. Enabled')}} {{current.length}}</small>
    <div v-for="e in current" :key="e.id" class="d-line"><strong class="d-fill">{{e.name}}</strong>
     <small>{{usage[e.instance]?usage[e.instance].count+' × · '+tr('上次執行','last run')+' '+usage[e.instance].lastMs+' ms':tr('本次啟動尚未執行','Idle this session')}}</small>
    </div>
   </section>
  </template>
 </fieldset>
</template>
