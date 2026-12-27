<script setup>
import {computed,onMounted,onUnmounted,watch} from 'vue'
import Face from './Face.vue'
import Coders from './Coders.vue'
import PictureChoice from './PictureChoice.vue'
import {coders,notices,useSetup} from './setup'
import {isLocal} from './desktopLayout'
const props=defineProps({agent:String,agents:Object,names:Function,status:Function,api:Function,beat:Number})
const emit=defineEmits(['select','changed','history'])
const {view,busy,error,load,act}=useSetup(props.api)
const tabs=computed(()=>[...Object.keys(props.agents),...Object.keys(coders)])
const isCoder=computed(()=>Object.hasOwn(coders,props.agent))
const info=computed(()=>props.agents[props.agent]||{})
const line=computed(()=>(props.agent==='dot'?info.value.direct:info.value.native)||{})
const name=computed(()=>coders[props.agent]?.name||props.names(props.agent))
const state=computed(()=>props.status(props.agent))
const agreed=computed(()=>!!view.value?.settings.agreed.direct)
const signing=computed(()=>!!view.value?.signing.includes(props.agent))
// These states cannot heal by themselves: the hidden page shows another conversation than the one that was chosen.
const lost=computed(()=>line.value.enabled&&['wrong','missing_anchor','unpaired'].includes(line.value.background?line.value.worker:line.value.state)||line.value.state==='wrong')
const history=computed(()=>info.value.history||{})
const checks={partial:'最近一次有讀到對話',cache:'只有上次連線時留下的內容',closed:'沒有找到開著的官方 App',minimized:'官方 App 最小化時讀不到',
  other_view:'官方 App 目前不在這個對話',unsupported:'看不懂目前的畫面',no_view:'沒有找到可以核對的對話',unverified:'無法確認是同一個對話，沒有補入',
  busy:'正在收發訊息，稍後再檢查',changing:'畫面還在變動，稍後再檢查'}
const historyText=computed(()=>checks[history.value.state]||'還沒檢查')
async function change(data){if(await act({...data,agent:props.agent}))emit('changed')}
const reconnect=()=>change({op:'reconnect'})
async function agree(){if(await act({op:'settings',agree:'direct'}))emit('changed')}
const back=()=>load(isCoder.value)
watch(()=>[props.beat,props.agent],()=>{error.value='';load()})
onMounted(()=>{load();window.addEventListener('focus',back)})
onUnmounted(()=>window.removeEventListener('focus',back))
</script>
<template>
<div class="connection">
  <div class="tabs"><button v-for="a in tabs" :key="a" :class="{chosen:agent===a}" :aria-pressed="agent===a" :title="coders[a]?.name||names(a)" @click="emit('select',a)"><Face :who="a"/><span>{{a==='claude'?'Claude':coders[a]?.name||names(a)}}</span></button></div>
  <template v-if="isCoder">
    <Coders :only="agent" :programs="view?.programs" :busy="busy" @login="a=>act({op:'login',agent:a})" @check="load(true)"/>
    <p>在聊天室加入 {{name}}，再用 @{{agent==='claude'?'Claude':name}} 提問。它只看得到你給的內容，不會動到這台電腦上的檔案。</p>
  </template>
  <template v-else>
    <div class="state" :class="signing?'idle':state.tone" role="status">
      <i></i><span><b>{{signing?'等你登入':state.text}}</b><small v-if="signing">登入後打開你平常用的對話，再照視窗上方的說明完成。</small><small v-else-if="state.detail">{{state.detail}}</small></span>
      <button v-if="line.enabled&&!signing&&!lost" class="flat" :disabled="busy" @click="reconnect">重新連線</button>
    </div>
    <template v-if="view&&!agreed">
      <p>{{notices.direct.does}}</p>
      <p class="risk">{{notices.direct.risk}}</p>
      <p>{{notices.direct.keeps}}</p>
      <button v-if="isLocal" class="primary" :disabled="busy" @click="agree">我了解風險，開啟</button>
    </template>
    <template v-else-if="view&&!signing">
      <p v-if="line.enabled">以你的身分傳到 {{name}} 的私人對話，只能傳文字。每個聊天室共用同一段記憶。</p>
      <p v-else-if="isLocal">會開一個視窗讓你登入{{agent==='dot'?' ChatGPT':agent==='duet'?' Claude':' Muse'}}，並選擇要用哪個對話。</p>
      <div class="acts">
        <button v-if="isLocal&&(!line.enabled||lost)" class="primary" :disabled="busy" @click="change({op:'connect',...(lost||!line.paired?{fresh:true}:{})})">{{lost?'重新選擇對話':'登入並連接'}}</button>
        <button v-if="!line.enabled&&line.paired" class="flat" :disabled="busy" @click="reconnect">沿用上次的登入</button>
        <button v-if="line.enabled" class="flat" :disabled="busy" @click="change({op:'disconnect'})">中斷連接</button>
      </div>
    </template>
    <details v-if="line.enabled&&!signing"><summary>補入其他地方的對話</summary>
      <p>打開 Agent Hub、進入私訊時和每 5 分鐘檢查一次，把你在 {{name}} 官方 App 裡的問答補進來。不會送出任何訊息。</p>
      <p>{{historyText}}<template v-if="history.checked">，{{new Date(history.checked).toLocaleString('zh-TW',{month:'numeric',day:'numeric',hour:'2-digit',minute:'2-digit',hour12:false})}} 檢查。已補入 {{history.count||0}} 則<template v-if="history.held">，{{history.held}} 則待核對</template></template>。</p>
      <button class="flat" @click="emit('history',agent)">現在檢查</button>
    </details>
  </template>
  <p v-if="!isLocal">登入、選擇對話和換頭像，要在電腦上操作。</p>
  <PictureChoice v-else :who="agent" :name="name" :act="act" :busy="busy" :looks="agent==='dot'?view?.looks:null" @changed="emit('changed')"/>
  <div v-if="error" class="warn" role="alert">{{error}}</div>
</div>
</template>
<style scoped>
.connection .tabs button{min-width:0;flex-direction:column;gap:4px;padding:8px 2px;font-size:12.5px}
.tabs span{max-width:100%;overflow:hidden;text-overflow:ellipsis;white-space:nowrap}
.connection .state{display:flex;align-items:center;gap:10px;margin:14px 0 4px;padding:11px 13px;border-radius:12px;background:var(--input)}
.state span{flex:1;min-width:0;font-size:14px;overflow-wrap:anywhere}.state small{display:block;line-height:1.6}
.state i{flex:none;width:9px;height:9px;border-radius:50%;background:var(--faint)}
.state.ok i{background:#26ad85}.state.warn i{background:#e08a26}
.connection p{margin:11px 0}.connection .risk{color:var(--ink)}
.connection .flat{color:var(--blue);background:var(--light);font-weight:550;padding:8px 13px}
.acts{display:flex;flex-wrap:wrap;gap:8px;margin:4px 0 6px}
.coders{margin-top:14px}
details{border-top:1px solid var(--line);margin-top:14px}
summary{cursor:pointer;padding:11px 0;font-size:14px;font-weight:550}
details[open]{padding-bottom:6px}
</style>
