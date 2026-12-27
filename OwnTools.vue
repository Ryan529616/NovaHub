<script setup>
import {computed,nextTick,onMounted,ref} from 'vue'
import {ChevronDown,Globe,Pencil,Trash2,RefreshCw,SquareTerminal} from 'lucide-vue-next'
// The same servers, seen from one of two sides: the tools they give the agents, or the pages they add.
const props=defineProps({api:Function,pages:Boolean})
const servers=ref(null),info=ref(''),opened=ref(''),removing=ref(''),text=ref(''),found=ref([]),busy=ref(''),error=ref(''),editing=ref(''),note=ref('')
async function call(op,data={},what=op){
  if(busy.value)return null
  busy.value=what;error.value=info.value=''
  try{const r=await props.api('setup',{op:'tools-'+op,...data});if(r.servers)servers.value=r.servers;return r}
  catch(e){error.value=e.name==='TimeoutError'?'太久沒有回應，請再試一次':e.message;return null}
  finally{busy.value=''}
}
// The Hub cannot check what an add-on reads or changes, so it says whose words these are.
const scope=x=>[['作者說它會讀取',x.reads],['作者說它會改動',x.changes]].filter(v=>v[1]?.length)
const on=list=>list.filter(t=>t.on).length
const listed=computed(()=>servers.value?.filter(s=>props.pages?s.pages.length:s.tools.length||!s.pages.length))
const summary=s=>props.pages?s.pages.length>1?'顯示 '+on(s.pages)+' / '+s.pages.length+' 個頁面':s.pages[0].on?'顯示在左側':'沒有顯示':'開啟 '+on(s.tools)+' / '+s.tools.length+' 個工具'
async function read(){const r=await call('read',{text:text.value});if(r)found.value=r.found.map(x=>({...x,problem:''}))}
async function add(){
  const known=new Set(servers.value.map(s=>s.id)),r=await call('add',{text:text.value,names:found.value.map(x=>x.name)})
  if(!r)return
  const failed=r.added.filter(x=>x.problem)
  // What connected is in the list now. Only what failed stays here, with its reason.
  if(!failed.length){text.value='';found.value=[]}
  else error.value=failed.map(x=>(r.added.length>1?x.name+'：':'')+x.problem).join('\n')
  if(failed.length<r.added.length){
    if(failed.length){text.value='';found.value=[]}
    const made=servers.value.filter(s=>!known.has(s.id));opened.value=made.length===1?made[0].id:''
    const other=made.filter(s=>!listed.value.includes(s)).map(s=>s.name).join('、')
    if(other)info.value=props.pages?other+' 接上了，但沒有頁面。它的工具在「工具 → 自己接的工具」。':other+' 接上了，它只有頁面，可以在「頁面」管理。'
    await nextTick();document.querySelector('.own [aria-expanded=true]')?.scrollIntoView({block:'nearest'})
  }
}
const show=(s,p)=>call('page',{server:s.id,page:p.tool,on:!p.on})
const flip=(s,t,key)=>call('switch',{server:s.id,tool:t.name,key,value:!t[key]})
function edit(s,t){const key=s.id+'.'+t.name;editing.value=editing.value===key?'':key;note.value=t.note||t.about}
async function save(s,t){
  const said=note.value.trim()
  if(await call('switch',{server:s.id,tool:t.name,key:'note',value:said===t.about?'':said}))editing.value=''
}
async function remove(s){
  if(removing.value!==s.id){removing.value=s.id;return}
  removing.value='';await call('remove',{server:s.id})
}
function open(s){opened.value=opened.value===s.id?'':s.id;removing.value=editing.value=''}
onMounted(()=>call('list'))
</script>
<template>
<section class="own">
  <article v-for="s in listed" :key="s.id" :class="{open:opened===s.id}">
    <button type="button" class="head" :aria-expanded="opened===s.id" @click="open(s)">
      <component :is="s.url?Globe:SquareTerminal"/><span><b>{{s.name}}</b><small :class="{bad:s.problem}">{{s.problem||summary(s)}}</small></span><ChevronDown class="turn"/>
    </button>
    <div v-if="opened===s.id" class="inside">
      <code>{{s.run||s.url}}</code>
      <small v-if="s.keys.length">會交給它：{{s.keys.join('、')}}</small>
      <div v-for="[label,list] in scope(s)" :key="label" class="scope"><small>{{label}}</small><ul><li v-for="line in list" :key="line">{{line}}</li></ul></div>
      <template v-if="pages"><div v-for="x in s.pages" :key="x.tool" class="tool" :class="{off:!x.on}">
        <label><input type="checkbox" :checked="x.on" :disabled="!!busy" @change="show(s,x)"><span><b>{{s.pages.length>1&&x.title||s.name}}</b><small>{{x.about}}</small><small v-if="x.sites.length">頁面會連到 {{x.sites.join('、')}}</small></span></label>
      </div></template>
      <template v-else><div v-for="t in s.tools" :key="t.name" class="tool" :class="{off:!t.on}">
        <label><input type="checkbox" :checked="t.on" :disabled="!!busy" @change="flip(s,t,'on')"><span><b>{{t.title||t.name}}</b><small v-if="editing!==s.id+'.'+t.name">{{t.note||t.about}}</small></span>
          <button type="button" class="pen" title="改寫給 AI 看的說明" :aria-label="'改寫 '+(t.title||t.name)+' 的說明'" @click.prevent="edit(s,t)"><Pencil/></button></label>
        <div v-if="editing===s.id+'.'+t.name" class="note">
          <textarea v-model="note" rows="3" maxlength="320" aria-label="給 AI 看的說明"></textarea>
          <div class="acts"><button type="button" class="flat" :disabled="!!busy" @click="save(s,t)">儲存</button><button v-if="t.note" type="button" class="flat" :disabled="!!busy" @click="note='';save(s,t)">用原本的說明</button></div>
        </div>
        <label v-if="!t.reads&&t.on" class="ask"><input type="checkbox" :checked="t.asks" :disabled="!!busy" @change="flip(s,t,'asks')">每次先問<em>{{t.writes?'可能會改動資料':'沒有標示會不會改動資料'}}</em></label>
      </div></template>
      <div class="acts">
        <button type="button" class="flat" :disabled="!!busy" @click="call('again',{server:s.id})"><RefreshCw/>{{busy==='again'?'讀取中…':'重新讀取'}}</button>
        <button type="button" class="flat danger" :disabled="!!busy" @click="remove(s)"><Trash2/>{{removing!==s.id?'移除':pages&&s.tools.length?'連工具一起移除？':!pages&&s.pages.length?'連頁面一起移除？':'確定移除？'}}</button>
      </div>
    </div>
  </article>
  <form v-if="servers" @submit.prevent="found.length?add():read()">
    <label for="own-text"><b>{{pages?'加入頁面':'接上新的工具'}}</b></label>
    <p v-if="pages">貼上擴充資料夾的位置，或 MCP Apps 伺服器的網址、啟動指令。</p>
    <p v-else>貼上 MCP 伺服器的網址、啟動指令，或說明文件裡的 mcpServers 設定。</p>
    <textarea id="own-text" v-model="text" rows="4" spellcheck="false" :disabled="!!busy" :placeholder="pages?'D:\\Pages\\my-page':'https://example.com/mcp'" @input="found=[]"></textarea>
    <div v-for="(x,i) in found" :key="i" class="card">
      <label>名稱<input v-model="x.name" maxlength="24" required></label>
      <p v-if="x.about">{{x.about}}</p>
      <small>{{x.url?'會連到':'會在這台電腦上執行'}}</small><code>{{x.run||x.url}}</code>
      <small v-if="x.keys.length">會交給它：{{x.keys.join('、')}}</small>
      <div v-for="[label,list] in scope(x)" :key="label" class="scope"><small>{{label}}</small><ul><li v-for="line in list" :key="line">{{line}}</li></ul></div>
    </div>
    <p v-if="found.some(x=>x.run)" class="risk">它會用你的 Windows 帳號執行，你能開的檔案它都能讀寫。只接你信任的程式。</p>
    <div class="acts"><button type="submit" class="primary" :disabled="!!busy||!text.trim()">{{busy==='add'?'連接中…':busy==='read'?'讀取中…':found.length?pages?'加入':'接上':'下一步'}}</button></div>
  </form>
  <p v-if="info" class="info" role="status">{{info}}</p>
  <div v-if="error" class="warn" role="alert">{{error}}</div>
</section>
</template>
<style scoped>
.own{font-size:13.5px;line-height:1.55;color:var(--ink)}
article{border:1px solid var(--border);border-radius:12px;margin-bottom:8px;overflow:hidden}
.head{display:flex;align-items:center;gap:11px;width:100%;padding:11px 13px;text-align:left}
.head:hover{background:var(--hover)}
.head>span{flex:1;min-width:0}.head svg{flex:none;width:18px;height:18px;color:var(--muted)}
.open .turn{transform:rotate(180deg)}
.own b{font-weight:600}.own small{display:block;color:var(--muted);font-size:12.5px;overflow-wrap:anywhere}.own small.bad{color:#b5402b}
.inside{padding:2px 13px 12px}
.own code{display:block;margin:4px 0 8px;padding:8px 10px;border-radius:9px;background:var(--input);color:var(--ink);font-size:12px;line-height:1.5;overflow-wrap:anywhere;max-height:110px;overflow:auto}
.tool{padding:9px 0;border-top:1px solid var(--border)}
.tool label{display:flex;align-items:flex-start;gap:10px;margin:0;font-weight:400;cursor:pointer}
.tool label>span{flex:1;min-width:0}.tool input{flex:none;width:16px;height:16px;margin:3px 0 0;accent-color:var(--blue)}
.tool span small{display:-webkit-box;-webkit-line-clamp:2;-webkit-box-orient:vertical;overflow:hidden}
.tool.off b{color:var(--muted)}
.pen{flex:none;padding:5px;border-radius:8px;color:var(--muted)}.pen:hover{background:var(--hover);color:var(--ink)}.pen svg{display:block;width:14px;height:14px}
.note{margin:6px 0 2px 26px}.note textarea{font:inherit;font-size:13px}.note .acts{margin-top:6px}
.tool .ask{margin:6px 0 0 26px;font-size:12.5px;align-items:center;gap:7px}.tool .ask input{margin:0;width:14px;height:14px}
em{font-style:normal;color:var(--muted)}
.card p{margin:0 0 8px;color:var(--ink)}
.own .scope{margin:8px 0}.own .scope ul{margin:2px 0 0;padding-left:18px;font-size:12.5px}.own .scope li{overflow-wrap:anywhere}
.info{margin-top:10px;color:var(--ink)}
.acts{display:flex;flex-wrap:wrap;gap:8px;margin-top:10px}
.acts .flat{display:inline-flex;align-items:center;gap:6px;padding:7px 12px;font-size:13px;color:var(--blue);background:var(--light);font-weight:550}
.acts .flat svg{width:15px;height:15px}.acts .danger{color:#b5402b;background:none}
form{margin-top:16px}form p{margin:2px 0 8px;font-size:13px}form .risk{color:var(--ink);margin:10px 0 0}
textarea{width:100%;resize:vertical;padding:10px 11px;border:1px solid var(--border);border-radius:10px;background:var(--input);color:var(--ink);font:12.5px/1.55 ui-monospace,Consolas,monospace;overflow-wrap:anywhere}
.card{margin-top:10px;padding:11px 13px;border:1px solid var(--border);border-radius:12px}
.card label{display:flex;align-items:center;gap:10px;margin:0 0 8px;font-weight:600}.own .card input{flex:1;min-width:0;margin:0}
.warn{white-space:pre-line;overflow-wrap:anywhere;margin-top:10px}
</style>
