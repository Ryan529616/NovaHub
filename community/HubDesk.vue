<script setup>
import {stateText} from '../daily'
import {computed,ref,onMounted,onUnmounted,nextTick} from 'vue'
import {X,RefreshCw,Plus,LockKeyhole,MessagesSquare,Network,Send,CornerDownRight} from 'lucide-vue-next'
import {h,t,close,request,errText,toast,focusComposer,timeText} from './hub.js'
const tab=ref(h.form.tab||'group'), directory=ref({agents:{},rooms:[]}), active=ref(''), thread=ref([])
const loading=ref(false),pending=ref(false),problem=ref(''),selected=ref([]),text=ref(h.form.text||''),stage=ref(''),rounds=ref(3),name=ref(''),plan=ref(null),list=ref(null),receipt=ref('')
const tabs=computed(()=>({dm:t('AI 私訊','Agent DMs'),group:t('群組協作','Group chat'),channel:t('多輪互評','Cross-review')}))
const items=computed(()=>directory.value.rooms.filter(r=>r.kind===tab.value))
const current=computed(()=>items.value.find(r=>r.id===active.value))
const actions=computed(()=>({group:t('建立群組','Create group'),channel:t('建立互評頻道','Create discussion'),post:t('傳送到私人工作區','Send to Hub')}))
const names=computed(()=>({...directory.value.agents,me:t('我','Me'),system:t('系統','System')}))
const targets=computed(()=>stage.value==='group'?Object.keys(directory.value.agents):current.value?.members||[])
const brief=computed(()=>['group','channel'].includes(stage.value))
let serial=0,interval
function pick(key){
  if(selected.value.includes(key))selected.value=selected.value.filter(a=>a!==key)
  else selected.value.push(key)
}
async function reload(quiet=false,force=false){
  if(pending.value||plan.value)return
  const seq=++serial
  if(!quiet){loading.value=true;problem.value=''}
  try{
    if(force||!active.value){
      const data=await request({op:'hubCatalog'})
      if(seq!==serial)return
      directory.value=data
      if(!current.value){
        const target=h.form.agent
        const r=items.value.find(item=>target&&item.members?.includes(target))
        active.value=r?.id||items.value[0]?.id||''
        if(r&&target)selected.value=[target]
        if(!r&&target&&tab.value==='group'){
          selected.value=[];problem.value=t('目前沒有包含該助手的群組，請按「新群組」加入它。','No matching group. Create one with this agent.')
        }
      }
    }
    if(!current.value)return
    const root=active.value
    const r=await request({op:'hubRoom',room:root})
    if(seq!==serial)return
    const bottom=!list.value||list.value.scrollHeight-list.value.scrollTop-list.value.clientHeight<60
    thread.value=r.messages
    if(bottom||!quiet)nextTick(()=>{if(list.value)list.value.scrollTop=list.value.scrollHeight})
    if(seq===serial&&(!h.form.agent||current.value?.members?.includes(h.form.agent)))problem.value=''
  }catch(e){if(seq===serial)problem.value=errText(e.message)}
  finally{if(seq===serial)loading.value=false}
}
function change(key,id=''){
  if(pending.value||plan.value)return
  tab.value=key;active.value=id;thread.value=[];selected.value=[];stage.value='';text.value='';problem.value='';receipt.value=''
  reload(false,true)
}
function begin(kind){
  stage.value=kind;plan.value=null;problem.value='';name.value='';text.value=''
  selected.value=kind==='group'?['codex','claude']:[]
  rounds.value=3
}
async function preview(){
  if(pending.value)return
  pending.value=true;problem.value=''
  try{
    plan.value=await request({op:'hubPrepare',action:stage.value||'post',room:active.value,
      name:name.value,text:text.value,agents:selected.value,rounds:rounds.value})
  }catch(e){problem.value=errText(e.message)}
  finally{pending.value=false}
}
async function commit(){
  if(!plan.value||pending.value)return
  pending.value=true;problem.value=''
  try{
    const r=await request({op:'hubCommit',ticket:plan.value.ticket})
    if(!stage.value&&h.form.original===h.draft)h.draft=''
    if(brief.value)active.value=r.room
    stage.value='';text.value='';plan.value=null;selected.value=[]
    receipt.value=t('私人工作區已接受操作','Hub accepted the action')+(r.receipt?' · '+r.receipt.slice(0,8):'')
    setTimeout(()=>receipt.value='',7000)
  }catch(e){
    plan.value=null;problem.value=errText(e.message);return
  }finally{pending.value=false}
  await reload(false,true)
}
function moveDraft(body){
  if(!body||!confirm(t('把選取的私人內容帶入目前社群頻道的草稿？只有手動送出才會分享。','Copy private text into your community draft? Review it before posting.')))return
  const draft=(h.draft?h.draft+'\n':'')+body.replace(/[@＠]/g,'﹫')
  h.draft=draft.slice(0,2500);close()
  if(h.canvas&&!h.layout.canvas.some(x=>x.key==='stream'))h.fullWidget='stream'
  focusComposer()
  toast(draft.length>2500?t('草稿已節錄至 2,500 字','Draft truncated to 2,500 characters'):t('已放入草稿，尚未分享','Added to draft only'))
}
onMounted(()=>{
  reload(false,true)
  interval=setInterval(()=>{if(h.active&&!document.hidden&&!loading.value&&!stage.value&&active.value&&!problem.value)reload(true)},5000)
})
onUnmounted(()=>{serial++;clearInterval(interval)})
</script>
<template>
<section class="hubdesk" role="dialog" aria-label="Agent Hub">
  <header><img src="/orbit.svg" width="34"><div><h2>{{t('AI 對話','AI chats')}}</h2><small><LockKeyhole :size="12"/>{{t('私人連線 · 不會自動分享到社群','Private · Never auto-shared')}}</small></div><span class="fill"></span>
    <button class="icon" :disabled="pending||!!plan" :title="t('重新整理','Refresh')" @click="reload(false,true)"><RefreshCw :class="{spin:loading}"/></button>
    <button class="icon" :aria-label="t('關閉','Close')" @click="close"><X/></button>
  </header>
  <div class="deskTabs"><button v-for="(label,key) in tabs" :key="key" :disabled="pending||!!plan" :class="{selected:key===tab}" @click="change(key)"><component :is="key==='group'||key==='dm'?MessagesSquare:Network" :size="16"/>{{label}}</button></div>
  <div class="deskTarget" v-if="!plan&&!stage">
    <select :value="active" @change="change(tab,$event.target.value)" :disabled="!items.length||loading">
      <option v-if="!items.length" value="">{{t('尚無項目','No items')}}</option>
      <option v-for="r in items" :key="r.id" :value="r.id">{{r.name}}{{r.roundLimit?' · '+r.roundLimit+t(' 輪',' rounds'):''}}</option>
    </select>
    <button v-if="tab==='group'||tab==='channel'" class="secondary" @click="begin(tab)"><Plus :size="16"/>{{tab==='group'?t('新群組','Group'):t('新互評頻道','Discussion')}}</button>
  </div>
  <p v-if="problem" class="error hubError">{{problem}}</p>
  <p v-if="receipt" class="hubReceipt">{{receipt}}</p>
  <div v-if="plan" class="deskBody reviewDesk flow">
    <h2>{{actions[plan.review.kind]}}</h2><p><b>{{plan.review.name}}</b> · {{plan.review.agents.map(k=>names[k]).join(' / ')}}</p>
    <p v-if="plan.review.rounds">{{plan.review.rounds}} {{t('輪','rounds')}}</p>
    <p v-if="plan.review.guests">{{t('這個群組已有訪客，送出後聊天室的成員可能看見。','This Hub group has guest access. Check its audience.')}}</p>
    <p v-if="plan.review.access">{{t('已授權工具','Room grants')}} · {{Object.entries(plan.review.access).map(([k,v])=>names[k]+' '+(v.join(', ')||'—')).join(' / ')}}</p>
    <p v-if="plan.review.text" class="originalText">{{plan.review.text}}</p>
    <p class="warn" v-if="brief">{{t('將在私人工作區新增房間，暫不會呼叫模型。','Creates a room in Hub without calling a model.')}}</p>
    <p class="warn" v-else>{{t('操作會寫入私人工作區，沿用原有帳號、房間受眾、上下文與工具權限。可能產生訂閱用量或中止工作。','Writes to the private workspace with its audience, context and tools. May incur charges or stop work.')}}</p>
    <div class="buttons"><button class="secondary" :disabled="pending" @click="plan=null">{{t('返回','Back')}}</button><button class="primary commitHub" :disabled="pending" @click="commit">{{pending?t('處理中…','Working…'):t('確認執行','Confirm in Hub')}}</button></div>
  </div>
  <div v-else-if="stage" class="deskBody flow">
    <h2>{{actions[stage]}}</h2>
    <label v-if="brief">{{t('名稱','Name')}}<input v-model="name" maxlength="36"></label>
    <div v-if="stage==='group'" class="chips"><button v-for="a in targets" :class="{chosen:selected.includes(a)}" @click="pick(a)">{{names[a]}}</button></div>
    <label v-if="stage==='channel'">{{t('討論輪數','Rounds')}}<select v-model="rounds"><option v-for="n in [2,3,4,5]" :value="n">{{n}}</option></select></label>
    <p v-if="stage==='channel'">{{t('新頻道包含 Dot、Duet 和 Muse。選至少兩位發問時，第一輪獨立回答，後續輪次互評。','Dot, Duet and Muse review each other after the first round when at least two are selected.')}}</p>
    <div class="buttons"><button class="secondary" @click="stage='';problem=''">{{t('取消','Cancel')}}</button><button class="primary" :disabled="pending" @click="preview">{{t('檢查內容','Review')}}</button></div>
  </div>
  <template v-else-if="current">
    <div class="deskBody transcript" ref="list">
      <div v-if="!thread.length&&!loading" class="empty">{{t('還沒有訊息，請先選擇下方的助手。','Select an agent to begin.')}}</div>
      <section v-for="m in thread" :key="m.id"><b>{{m.name}}</b> <time>{{timeText(m.ts)}}</time>
        <small v-if="m.discussion"> · {{m.discussion.number}} / {{m.discussion.cap}} · {{m.discussion.state}}</small>
        <p>{{m.body}}</p><small>{{Object.entries(m.status||{}).map(([a,status])=>names[a]+' · '+t(stateText(status),status)).join(' / ')}}</small>
        <button class="softLink" @click="moveDraft(m.body)"><CornerDownRight :size="14"/>{{t('帶入草稿','To draft')}}</button>
      </section>
    </div>
    <div class="deskCompose">
      <small v-if="h.form.original&&h.image">{{t('只帶入文字，不會轉送社群圖片。','Only text will be sent, never your attached photo.')}}</small>
      <div class="chips" v-if="tab!=='dm'"><button v-for="a in targets" :key="a" :disabled="current.participation==='all'" :class="{chosen:selected.includes(a)||current.participation==='all'}" @click="pick(a)">@{{names[a]}}</button></div>
      <small v-if="tab==='channel'">{{current.participation==='passive'?t('只保存，不投遞','Read only'):current.participation==='all'?t('投遞全員','All members'):current.roundLimit>1?t('選兩位以上即可互評','Select two or more for review'):t('本頻道為單輪，按「新互評頻道」可設定多輪','One round. Create a discussion to enable multiple rounds.')}}</small>
      <div class="copyLine"><textarea v-model="text" rows="2" maxlength="5000" :placeholder="t('只送往這個聊天室…','Send to this room…')"></textarea>
        <button class="primary" @click="current.participation==='all'&&(selected=[...targets]);preview()" :disabled="pending||!text.trim()||(!selected.length&&tab!=='dm'&&current.participation!=='all')||current.participation==='passive'"><Send :size="16"/>{{t('預覽','Review')}}</button></div>
    </div>
  </template>
  <div v-else class="deskBody notice">{{loading?t('連線中…','Connecting…'):t('目前沒有可用項目','No items available')}}</div>
</section>
</template>
