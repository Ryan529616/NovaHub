<script setup>
import {english,tr,setEnglish} from './language'
import {onMounted,onUnmounted,ref,watch} from 'vue'
import Notice from './Notice.vue'
import Coders from './Coders.vue'
import PictureChoice from './PictureChoice.vue'
import {useSetup,readyCoders} from './setup'
// The same page twice: once before the first chat, later under settings to change a choice.
const props=defineProps({api:Function,first:Boolean,beat:Number})
const emit=defineEmits(['done','changed'])
const {view,busy,error,load,act}=useSetup(props.api)
const name=ref(''),saved=ref(''),loaded=ref(false)
let editingName=false
watch(view,v=>{
  if(!v||loaded.value)return
  loaded.value=true;saved.value=v.settings.name
  // Checking installed clients can finish after the owner starts typing.
  if(!editingName)name.value=saved.value
})
async function decide(kind,on){
  if(!await act({op:'settings',[on?'agree':'withdraw']:kind}))return
  if(kind==='social')window.chrome?.webview?.postMessage?.('social:consent')
  emit('changed')
}
async function rename(){
  if(await act({op:'settings',name:name.value.trim()})){saved.value=name.value.trim();emit('changed')}
}
async function start(){
  if(!view.value||busy.value)return
  if(await act({op:'settings',name:name.value.trim(),ready:true}))emit('done',readyCoders(view.value.programs))
}
const back=()=>load(true)
watch(()=>props.beat,()=>load())
onMounted(()=>{load();window.addEventListener('focus',back)})
onUnmounted(()=>window.removeEventListener('focus',back))
</script>
<template>
  <form class="welcome" @submit.prevent="first?start():rename()">
    <button v-if="first" type="button" class="language" @click="setEnglish(!english)">{{english?'繁體中文':'English'}}</button>
    <div v-if="first" class="hello"><img src="/orbit.svg" alt=""><h1>NovaHub</h1><p>{{tr('看完朋友的來訊，回到剛才的工作。','Catch up with friends. Come back to your work.')}}</p></div>
    <label class="name">{{tr('AI 和朋友怎麼稱呼你','Your display name')}}
      <span><input v-model="name" @input="editingName=true" maxlength="24" autocomplete="off" :placeholder="tr('選填','Optional')"><button v-if="!first" class="flat" :disabled="busy||!view||name.trim()===saved">{{tr('儲存','Save')}}</button></span>
    </label>
    <PictureChoice v-if="!first" who="me" name="你" :act="act" :busy="busy" @changed="emit('changed')"/>
    <h3>{{tr('選用功能','Optional connections')}}</h3>
    <Notice v-for="kind in ['social','direct']" :key="kind" :kind="kind" :on="!!view?.settings.agreed[kind]" :busy="busy||!view"
      @agree="decide(kind,true)" @withdraw="decide(kind,false)"/>
    <p v-if="view?.programs.webview===false" class="missing">{{tr('選用功能需要','Optional connections require')}} <a href="https://developer.microsoft.com/microsoft-edge/webview2/" target="_blank" rel="noreferrer">Microsoft Edge WebView2</a>{{tr('，這台電腦還沒有。','. It is missing on this PC.')}}</p>
    <h3>{{tr('這台電腦上的 AI','AI on this PC')}}</h3>
    <Coders :programs="view?.programs" :busy="busy" @login="a=>act({op:'login',agent:a})" @check="load(true)"/>
    <div v-if="error" class="warn" role="alert">{{error}}</div>
    <div v-if="first" class="begin"><button class="primary start" :disabled="busy||!view">{{tr('開始使用','Get started')}}</button><p>{{tr('之後都能在「設定與工具」更改。','Change these choices anytime in Settings and tools.')}}</p></div>
  </form>
</template>
<style scoped>
/* The first start puts its Back button at the top left. */
.language{display:flex;margin:-6px -9px 0 auto;padding:7px 9px;font-size:13px;font-weight:550;color:var(--blue)}
.language:hover{background:var(--input)}
.hello{text-align:center;margin-bottom:22px}
.hello img{width:52px;height:52px}
.hello h1{font-size:22px;margin:10px 0 0;letter-spacing:-.4px}
.hello p{margin:5px 0 0}
h3{font-size:15px;margin:22px 0 4px}
.name{font-size:13px}
.name span{display:flex;align-items:center;gap:8px;margin-top:7px}
.welcome .name input{margin:0;flex:1;min-width:0}
.name .flat{flex:none;color:var(--blue);background:var(--light);font-weight:550;padding:10px 14px}
.missing a{color:var(--blue)}
.begin{position:sticky;bottom:-24px;margin:20px -24px -24px;padding:13px 24px 16px;background:var(--paper);border-top:1px solid var(--line)}
.start{width:100%;justify-content:center;padding:12px;font-size:15px}
.begin p{text-align:center;font-size:13px;margin:8px 0 0}
</style>
