<script setup>
import {ref,onMounted} from 'vue'
import {h,t,request,errText,close,editAgent,sync,toast} from './hub.js'
import {Plus,Network,CircleCheck,ChevronRight,ShieldCheck,Cable,Trash2,RefreshCw} from 'lucide-vue-next'
const items=ref([]),endpoints=ref([]),form=ref(null),busy=ref(false),models=ref([]),report=ref('')
async function run(op='providers',data={}){
  h.error='';busy.value=true;report.value=''
  try{
    const r=await request({op,...data})
    if(r.models){
      models.value=r.models.filter(v=>typeof v==='string')
      report.value=t('已連線，找到 ','Connected · ')+models.value.length+t(' 個模型',' models')
    }else{
      items.value=r.items;endpoints.value=r.endpoints;h.providers=r.items
      if(op!=='providers'){
        await sync(h.space.id,true)
        form.value=null;toast(t('連線設定已更新','Connections saved'))
      }
    }
  }catch(e){h.error=errText(e.message)}finally{busy.value=false}
}
function edit(p){
  h.error='';report.value='';models.value=[]
  form.value={...(p||{name:'',model:'',endpoint:'openai'}),secret:'',clear:false}
}
function remove(){
  if(confirm(t('刪除此連接器與伺服器上的金鑰？','Delete connection and stored key?')))run('deleteProvider',{id:form.value.id,revision:form.value.revision})
}
function add(p){
  editAgent({name:'',behavior:'model',icon:'nova',description:'',provider:p.id})
}
onMounted(()=>run())
</script>
<template>
<div class="flow" v-if="!form">
  <small>{{t('選擇連接器、指定模型，再把這組設定指派給助手。金鑰只留在伺服器，不會放進範本。','Choose a connector and model for your agents. Server keys never go in templates.')}}</small>
  <div v-for="p in items" :key="p.id" class="providerRow"><button class="result" @click="edit(p)"><Cable :size="19"/><div class="fill"><b>{{p.name}}</b><small>{{p.model}}</small></div><ChevronRight :size="16"/></button>
    <button class="softLink" @click="add(p)" v-if="h.owner"><Plus :size="15"/>{{t('建助手','Agent')}}</button>
  </div>
  <div v-if="h.model" class="result">ENV · {{h.model}}</div>
  <button :disabled="busy" class="primary" @click="edit()"><Plus :size="16"/>{{t('新增連接器','Add connection')}}</button>
  <button v-if="h.native" class="secondary" @click="close();h.modal='native'"><img src="/orbit.svg" width="19">{{t('私人工作區','Private workspace')}}</button>
</div>
<form v-else class="flow" @submit.prevent="run('saveProvider',form)">
  <label>{{t('連線名稱','Connection name')}}<input required v-model="form.name" maxlength="36" :placeholder="t('例如：我的本機模型','Local model')"></label>
  <label>{{t('連接器','Connector')}}<select v-model="form.endpoint" @change="form.secret='';models=[];report=''"><option v-for="e in endpoints" :key="e.id" :value="e.id">{{e.name}}</option></select></label>
  <small class="endpoint">{{endpoints.find(e=>e.id===form.endpoint)?.url}}</small>
  <label>{{t('模型 ID','Model ID')}}<input required v-model="form.model" list="model-ids" maxlength="160" :placeholder="form.endpoint==='ollama'?'llama3.2':t('輸入服務提供的完整模型名稱','Exact model ID')"></label>
  <datalist id="model-ids"><option v-for="m in models" :value="m"/></datalist>
  <label>API Key<input type="password" autocomplete="new-password" v-model="form.secret" :placeholder="form.protected?t('留空沿用同一端點的金鑰','Blank keeps the key for the same endpoint'):t('本機服務可留空','Optional for local endpoints')"></label>
  <label class="checkLine" v-if="form.protected">{{t('清除舊金鑰','Clear stored key')}}<input type="checkbox" v-model="form.clear"></label>
  <small>{{t('此版將金鑰存入本機 SQLite，未額外加密。請勿分享資料庫。測試只向已儲存的端點查模型清單。','Keys are stored in local SQLite without additional encryption. Keep the database private. Test lists models on the saved connection.')}}</small>
  <div v-if="form.id" class="copyLine"><button class="secondary" type="button" :disabled="busy" @click="run('probeProvider',{id:form.id})"><RefreshCw :size="15"/>{{t('測試已儲存的連線','Test saved connection')}}</button><button type="button" class="icon" @click="remove" title="Delete"><Trash2/></button></div>
  <p v-if="report" class="notice">{{report}}</p>
  <div class="buttons"><button type="button" class="secondary" @click="form=null;h.error=''">{{t('返回','Back')}}</button><button class="primary" :disabled="busy">{{t('儲存連線','Save connection')}}</button></div>
</form>
</template>
