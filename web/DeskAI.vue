<script setup>
import {computed,ref,watch} from 'vue'
import {Save,Trash2,Share2,Copy,Sparkles,Plus,Download} from 'lucide-vue-next'
import {tr} from './language'
import {brands} from './extensionInbox'
import {inboxId} from './socialDisplay'
import {uid,linkOf,redact,reviewedPrompt,bodyOf,recipeFile,readRecipes,tokenOf} from './dailyDesk'
const props=defineProps({initial:Object,data:Object,entries:Array,destinations:Array,messages:Object,update:Function,api:Function,stage:Function,place:Function,busy:Boolean,space:String})
const emit=defineEmits(['error','note','busy','close','save','locate'])
const base=props.initial||{},m=base.m
const fields=ref(base.text||''),answer=ref(base.answer||''),request=ref(null)
const tab=ref(base.answer?'share':base.mode||'compose'),chosen=ref(''),name=ref(''),instruction=ref(''),provider=ref(''),tools=ref(false),output=ref('draft'),hint=ref('')
const recipient=ref(''),applyProfile=ref(false),tone=ref(''),sample=ref(''),thread=ref(m?inboxId(m):'')
const extra=ref([]),filter=ref(''),incoming=ref(null)
const defaults=computed(()=>[
 ['reply',tr('幫我回覆','Reply'),tr('請用自然的口吻擬一則簡短回覆。','Draft a short, natural reply.')],
 ['summary',tr('整理摘要','Summary'),tr('整理重點、待確認事項與約定，依照引文順序標出來源編號。','Summarize the quotes with dates and open questions. Reference quote numbers.')],
 ['gossip',tr('整理八卦','Recap'),tr('用朋友聊天的口吻整理人物與事件，區分事實和推測。','Recap casually. Separate facts from speculation.')],
 ['jp',tr('翻成日文','Japanese'),tr('翻成自然日文，保留語氣。','Translate into natural Japanese.')],
 ['plan',tr('找出約定','Plans'),tr('列出時間、地點、人物和待確認事項，不補寫缺漏。','Extract dates, places, people and uncertainties.')],
 ['tech',tr('解釋技術','Explain'),tr('解釋技術要點與常見誤解。','Explain technical points and pitfalls.')],
 ['verify',tr('查證線索','Fact-check'),tr('列出需要查證的主張與可用的公開來源，不要假稱已經查核。','Identify claims to verify and possible public sources. Never claim checks not performed.')],
 ['classify',tr('分類與標籤','Classify'),tr('建議三個簡短標籤，並整理一段摘要。','Suggest three tags and summarize.')],
 ['formal',tr('正式轉述','Formal'),tr('改寫成簡潔、正式的轉述。','Rewrite formally and briefly.')],
 ['voice',tr('我的語氣','My voice'),tr('根據我提供的偏好，寫成適合分享的訊息。','Use my provided preferences to draft a message.')],
 ['meme',tr('迷因轉傳','Humor'),tr('寫一句適合分享的幽默短句。','Make a playful one-liner.')],
 ['knowledge',tr('知識分享','Knowledge'),tr('整理為能獨立閱讀的小知識，保留原始出處。','Write a self-contained explanation and keep the source.')]
].map(([id,name,instruction])=>({id,name,instruction,output:id==='summary'?'summary':'draft'})))
const templates=computed(()=>[...defaults.value,...props.data.recipes])
const agents=computed(()=>props.entries.filter(e=>e.enabled&&e.kind==='agent'))
const extension=computed(()=>agents.value.find(e=>'ext/'+e.instance===provider.value))
const destination=computed(()=>props.destinations.find(d=>'room/'+d.room===provider.value))
const routes=computed(()=>props.messages.latest.filter(r=>!r.igPending&&r.title))
const route=computed(()=>routes.value.find(r=>inboxId(r)===thread.value))
const numbering=computed(()=>new Map(routes.value.map((r,i)=>[inboxId(r),i+1])))
const description=r=>(brands[r.source]||r.source)+' · '+r.title+' · #'+numbering.value.get(inboxId(r))+' · '+bodyOf(r).slice(0,32)
const target=computed(()=>props.messages.receipts.get(recipient.value))
const context=computed(()=>[applyProfile.value&&route.value?[tone.value,sample.value].filter(Boolean).join('\n'):'',
  ...props.messages.sorted.filter(r=>extra.value.includes(tokenOf(r))).map(r=>bodyOf(r))].filter(Boolean).join('\n'))
const prompt=computed(()=>reviewedPrompt(instruction.value,fields.value,context.value,tools.value))
const prior=computed(()=>(filter.value?props.messages.sorted.filter(r=>(r.title+' '+bodyOf(r)).toLowerCase().includes(filter.value.toLowerCase())):(props.messages.threads.get(thread.value)||[])).filter(r=>bodyOf(r)).slice(0,20))
function pick(id){
 const rec=templates.value.find(r=>r.id===id)||{}
 chosen.value=id;name.value=rec.name||'';instruction.value=rec.instruction||'';hint.value=rec.input||''
 tools.value=rec.tools==='1';output.value=rec.output||'draft';provider.value=rec.provider||''
}
pick(base.task||'reply')
watch(thread,id=>{
 const saved=props.data.profiles.find(p=>p.id===id)
 tone.value=saved?.tone||'';sample.value=saved?.sample||''
 applyProfile.value=false;extra.value=[];filter.value=''
},{immediate:true})
watch([prompt,provider],()=>{request.value=null})
async function profile(remove){
 const id=thread.value
 if(!id)return
 if(await props.update(d=>{
  d.profiles=d.profiles.filter(x=>x.id!==id)
  if(!remove)d.profiles.push({id,tone:tone.value,sample:sample.value})
 })){
  if(remove){tone.value=sample.value='';applyProfile.value=false}
  emit('note',tr('已更新對話偏好','Preferences updated'))
 }
}
async function saveRecipe(){
 const id=props.data.recipes.some(r=>r.id===chosen.value)?chosen.value:uid()
 const r={id,name:name.value.trim(),instruction:instruction.value,input:hint.value,output:output.value,provider:provider.value,tools:tools.value?'1':'0'}
 if(await props.update(d=>{d.recipes=[...d.recipes.filter(x=>x.id!==id),r]})){chosen.value=id;emit('note',tr('範本已儲存','Recipe saved'))}
}
async function run(){
 if(props.busy||request.value!==prompt.value||!fields.value.trim()||prompt.value.length>4000)return
 const d=destination.value,e=extension.value
 emit('busy',true)
 try{
  if(d){
   const problem=await props.stage({id:d.room,agent:d.agent,text:prompt.value,origin:{desk:true,thread:m?inboxId(m):'',key:m?.key||''}})
   if(problem)emit('error',problem)
   else{emit('busy',false);emit('close')}
  }else if(e){
   const r=await props.api('extensions',{op:'suggest',id:e.id,instance:e.instance,text:prompt.value,confirmed:true})
   if(r.instance!==e.instance||!r.suggestion?.trim())throw Error(tr('未取得可用回答','No answer'))
   answer.value=r.suggestion
   tab.value=output.value==='draft'?'share':'result'
  }
 }catch(e){emit('error',e.message)}finally{emit('busy',false);request.value=null}
}
function transform(kind){
 if(kind==='raw')answer.value=fields.value
 else if(kind==='link')answer.value=linkOf(fields.value)
 else if(kind==='anon')answer.value=redact(answer.value||fields.value,routes.value.map(x=>x.title))
 else{pick(kind);tab.value='compose'}
}
if(tab.value==='share'&&!answer.value)transform('raw')
if(m?.replySlot&&routes.value.some(r=>tokenOf(r)===tokenOf(m)))recipient.value=tokenOf(m)
async function copy(){
 try{await navigator.clipboard.writeText(answer.value);emit('note',tr('已複製，請核對對象後自行貼上','Copied. Verify the recipient before pasting.'))}
 catch{emit('error',tr('請手動複製草稿','Copy manually'))}
}
async function place(){
 const r=target.value
 if(!r?.replySlot||!answer.value.trim()||!confirm(tr('只放入以下對話的空白草稿？','Place in this empty draft?')+'\n'+description(r)+'\n\n'+answer.value))return
 emit('busy',true)
 const placed=await props.place({source:r.source,key:r.key,title:r.title,slot:r.replySlot},answer.value)
 emit('busy',false)
 if(placed)emit('close')
 else emit('error',tr('收件人已變更或草稿已有內容，沒有覆寫。','Recipient changed or draft occupied. Nothing overwritten.'))
}
async function read(e){
 const f=e.target.files[0];e.target.value='';if(!f)return
 try{if(f.size>500000)throw Error('File too large');incoming.value=readRecipes(JSON.parse(await f.text()))}catch(err){emit('error',err.message)}
}
const download=computed(()=>'data:application/json;charset=utf-8,'+encodeURIComponent(JSON.stringify(recipeFile(props.data.recipes),null,2)))
</script>
<template>
 <fieldset class="d-stack" :disabled="busy">
  <div class="d-line d-wrap"><h2 class="d-fill">{{tr('草稿編輯器','Draft studio')}}</h2>
   <button v-for="[id,label] in [['compose','Agent'],['share',tr('分享','Share')],['profile',tr('互動偏好','Context')]]" :key="id" :aria-pressed="tab===id" @click="tab=id;if(id==='share'&&!answer)transform('raw')">{{label}}</button>
  </div>
  <div v-if="base.sources?.length" class="d-line d-wrap"><small>{{tr('本機原文','Sources')}}</small>
   <button v-for="(source,i) in base.sources" :key="i" :disabled="!source" @click="emit('locate',source)">[{{i+1}}] {{source?.title||tr('收藏','Saved')}}</button>
  </div>
  <div v-if="tab==='profile'||tab==='compose'" class="d-stack">
   <template v-if="tab==='compose'">
    <div class="d-line"><select class="d-fill d-recipes" :value="chosen" @change="pick($event.target.value)"><option value="">{{tr('自訂範本','New recipe')}}</option><option v-for="r in templates" :key="r.id" :value="r.id">{{r.name}}</option></select>
     <button @click="pick('')"><Plus/>{{tr('新範本','New')}}</button></div>
    <textarea v-model="fields" rows="4" class="d-material" :placeholder="hint||tr('貼上想處理的內容…','Paste selected text…')"></textarea>
    <textarea v-model="instruction" rows="2" maxlength="1200" :placeholder="tr('要 Agent 做什麼？','Instruction')"></textarea>
    <select v-model="provider" class="d-agent"><option value="">{{tr('選擇私人 AI 或 Agent 擴充','Choose private AI or extension')}}</option>
     <option v-for="d in destinations" :key="d.room" :value="'room/'+d.room">{{d.name}} · {{tr('私人草稿','Private draft')}}</option>
     <option v-for="e in agents" :key="e.instance" :value="'ext/'+e.instance">{{e.name}} · {{e.sample?tr('離線範例','Offline sample'):tr('擴充','Extension')}}</option>
    </select>
    <details>
     <summary>{{tr('範本設定與匯入匯出','Recipe settings and files')}}</summary>
     <div class="d-stack">
      <input v-model="name" maxlength="60" :placeholder="tr('範本名稱','Recipe name')">
      <input v-model="hint" maxlength="100" :placeholder="tr('輸入內容提示','Input hint')">
      <select v-model="output"><option value="draft">{{tr('分享草稿','Draft')}}</option><option value="summary">{{tr('檢視摘要','Summary')}}</option><option value="save">{{tr('預覽後收藏','Review and save')}}</option></select>
      <label><input v-model="tools" type="checkbox">{{tr('提示 Agent 可依原有權限使用工具。此選項只修改提示詞，無法變更 Agent 權限。','Request tools within existing permissions. Prompt only, no access changes.')}}</label>
      <div class="d-line d-wrap"><button :disabled="!name.trim()||!instruction.trim()" @click="saveRecipe"><Save/>{{tr('保存範本','Save recipe')}}</button>
       <button v-if="data.recipes.some(r=>r.id===chosen)" @click="update(d=>d.recipes=d.recipes.filter(x=>x.id!==chosen)).then(ok=>ok&&pick('reply'))"><Trash2/></button>
       <a v-if="data.recipes.length" :href="download" download="novahub-recipes.json">{{tr('匯出自訂範本','Export recipes')}}</a>
       <label class="d-upload">{{tr('匯入 JSON','Import JSON')}}<input type="file" accept=".json" hidden @change="read"></label>
      </div>
      <p v-if="incoming">{{incoming.map(r=>r.name).join(' · ')}} <button @click="update(d=>d.recipes.push(...incoming)).then(ok=>{if(ok)incoming=null})">{{tr('加入並停用工具提示','Add without tools')}}</button></p>
     </div>
    </details>
   </template>
   <select v-model="thread"><option value="">{{tr('不套用對話偏好','No conversation preference')}}</option><option v-for="r in routes" :key="inboxId(r)" :value="inboxId(r)">{{description(r)}}</option></select>
   <template v-if="tab==='profile'">
    <small>{{tr('只套用至選定對話。每次請求仍需勾選要使用的偏好。','Per chat. Opt in for each prompt.')}}</small>
    <input v-model="tone" maxlength="500" :placeholder="tr('關係、語氣、語言，例如 好友，繁中，簡短','Relationship, tone and language')">
    <textarea v-model="sample" maxlength="1600" rows="4" :placeholder="tr('自己填寫的背景或語氣範例','Optional context or writing sample')"></textarea>
    <div class="d-line"><button :disabled="!thread" @click="profile(false)"><Save/>{{tr('保存偏好','Save context')}}</button><button :disabled="!thread" @click="profile(true)"><Trash2/>{{tr('清除','Clear')}}</button></div>
   </template>
   <template v-else>
    <label v-if="tone||sample"><input type="checkbox" v-model="applyProfile">{{tr('這次附上手動偏好','Include my preferences this time')}}</label>
    <details><summary>{{tr('選填其他對話引文','Add quotes from other chats')}} · {{extra.length}}</summary>
     <input v-model="filter" type="search" :placeholder="tr('搜尋所有來源','Search all sources')">
     <label v-for="r in prior" :key="tokenOf(r)" class="d-line"><input type="checkbox" v-model="extra" :value="tokenOf(r)"><small>{{description(r)}} · {{bodyOf(r).slice(0,120)}}</small></label>
    </details>
    <button class="d-primary d-review" :disabled="!fields.trim()||!instruction.trim()||(!destination&&!extension)" @click="request=prompt"><Sparkles/>{{tr('預覽完整請求','Preview request')}}</button>
    <template v-if="request">
     <pre class="d-copy">{{request}}</pre>
     <small>{{request.length}} / 4000 · {{destination?tr('只會放入私人輸入框。','Staged in the private composer only.'):tr('確認後會分享給所選擴充，內容可能傳到外部。','The extension can forward this text externally.')}}</small>
     <button class="d-primary d-run" :disabled="request.length>4000" @click="run">{{destination?tr('放入私人草稿','Stage draft'):tr('確認交給 ','Share with ')}}{{destination?.name||extension?.name}}</button>
    </template>
   </template>
  </div>
  <template v-else>
   <div class="d-line d-wrap" v-if="tab==='share'">
    <button @click="transform('raw')">{{tr('原文','Original')}}</button>
    <button :disabled="!linkOf(fields)" @click="transform('link')">{{tr('只留連結','Link only')}}</button>
    <button @click="transform('anon')">{{tr('遮蔽已知名稱與聯絡資料','Redact known names')}}</button>
    <button v-for="r in defaults.filter(r=>['summary','gossip','voice','formal','meme','knowledge'].includes(r.id))" :key="r.id" @click="transform(r.id)">{{r.name}}</button>
   </div>
   <textarea rows="6" class="d-output" v-model="answer"></textarea>
   <small>{{tr('請人工核對姓名和敏感資訊。遮蔽可能有遺漏。','Check sensitive details manually. Redaction may miss information.')}}</small>
   <div class="d-line"><button @click="copy" :disabled="!answer.trim()"><Copy/>{{tr('複製','Copy')}}</button>
    <button :class="{'d-primary':output==='save'}" :disabled="!answer.trim()" @click="emit('save',answer)"><Save/>{{tr('收藏結果','Save result')}}</button></div>
   <template v-if="tab==='share'">
    <select v-model="recipient" class="d-recipient"><option value="">{{tr('選擇有草稿功能的對話','Choose an eligible chat')}}</option>
     <option v-for="r in routes.filter(r=>r.replySlot&&r.direct)" :key="tokenOf(r)" :value="tokenOf(r)">{{description(r)}}</option>
    </select>
    <button class="d-primary d-place" :disabled="!target?.replySlot||!answer.trim()||answer.length>2000" @click="place"><Share2/>{{tr('核對後放入草稿','Review and stage')}}</button>
    <small>{{tr('其他網站請自行複製、貼上與送出。','Copy and paste manually on other sites.')}}</small>
   </template>
  </template>
 </fieldset>
</template>
