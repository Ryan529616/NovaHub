import {validGrid, defaults} from './grid.js'
import {reactive, nextTick, watch} from 'vue'

export const embedded=typeof __HUB_OWNER_BUILD__!=='undefined' && __HUB_OWNER_BUILD__
const params=new URLSearchParams(embedded?'':location.hash.slice(1))
const tabID=embedded?crypto.randomUUID():''
const uiRoot=()=>embedded?document.querySelector('#community-host')?.shadowRoot:document
const invite=params.get('invite')
if(params.has('owner')) {
  localStorage.setItem('community.owner',params.get('owner'))
  sessionStorage.removeItem('community.guest')
}
if(invite || params.has('owner')) history.replaceState(null,'',location.pathname)
const stored = k=>localStorage.getItem('community.'+k)
const persist=(k,v)=>localStorage.setItem('community.'+k,v)
const tr=(a,b)=>h.en?b:a
export const colors={iris:'#6955e8',sea:'#108179',sun:'#cb5b2d',rose:'#cc4578',blue:'#2770ce',grape:'#9342c2'}
export const swatches={orbit:['#211D49','#58469A','#A579CD','#F08B90','#FFD49F'],lake:['#153C50','#367B88','#53989C','#9ED8CC','#FFE2AA']}
export const templates={chat:['聊天室','Chat','iris',['pins','poll','people']],board:['任務看板','Board','sea',['people','pins','poll']],feed:['動態牆','Feed','sun',['poll','people','pins']]}
export const preset=view=>({view,color:templates[view][2],side:'right',panels:[...templates[view][3]],compact:false})
export const copyObj=v=>JSON.parse(JSON.stringify(v))
export const emoji=['💜','🔥','🙌','👍','😂','✨']
export const h=reactive({
  embedded,active:!embedded,
  native:false,privateAgents:{},providers:[],canvasEditing:false,fullWidget:'',
  en:stored('language')==='en',dark:stored('dark')==='true',token:sessionStorage.getItem('community.guest')||stored('owner'),
  invite,me:null,space:null,spaces:[],people:[],channel:'',model:'',modal:invite?'join':'',form:{},error:'',busy:false,
  drawer:'',editor:null,preview:null,toast:'',network:false,loading:true,reply:null,image:'',draft:'',highlight:'',working:false,
  reaction:'',hidePanels:false,lightbox:'',filter:'',unread:0,drafts:{},jump:0,
  get room(){return this.space?.channels.find(c=>c.id===this.channel)||this.space?.channels[0]},
  get layout(){return this.editor?.layout||this.space?.layout||preset('chat')},
  get users(){return [...this.people,...(this.space?.examples||[]),...(this.space?.agents||[])]},
  get owner(){return !!this.me?.owner},
  get operator(){return !!this.me?.operator},
  get admin(){return this.owner||this.me?.role==='admin'},
  get mod(){return this.admin||this.me?.role==='moderator'},
  get readonly(){return this.me?.role==='reader'},
  get canvas(){return !!this.layout.canvas},
  get chatKey(){return this.space?.id+':'+this.channel}
})
watch(()=>h.dark,v=>persist('dark',String(v)))
watch(()=>h.en,v=>{persist('language',v?'en':'zh');if(!embedded)document.documentElement.lang=v?'en':'zh-Hant'},{immediate:true})
export const t=tr
export const who=id=>h.users.find(x=>x.id===id)||{name:tr('已離開的成員','Former member'),icon:'guest'}
export const timeText=time=>new Date(time).toLocaleTimeString('en-GB',{hour:'2-digit',minute:'2-digit'})
export const isBot=a=>!!a.behavior
export const mentionParts=str=>str.split(/([@＠][\w\u3400-\u9fff-]+)/g)
export const iconSrc=key=>(embedded?'/assets/':'/')+key+'-art.svg'
export async function photoSrc(image) {
  if(typeof image==='string')return iconSrc(image)
  const jpeg=image.jpeg||(await request({op:'media',space:h.space.id,id:image.id})).jpeg
  return 'data:image/jpeg;base64,'+jpeg
}
let timer
export function toast(msg){h.toast=msg;clearTimeout(timer);timer=setTimeout(()=>h.toast='',3000)}
export async function copy(value){
  try {await navigator.clipboard.writeText(value);toast(tr('已複製','Copied'))}
  catch {toast(tr('瀏覽器未允許複製，請手動選取','Select and copy manually'))}
}
export function close(){
  h.modal='';h.drawer='';h.error='';h.reaction='';h.form={}
}
export function open(kind,data={}){
  close();h.form=data;h.modal=kind
}
export function errText(key){
  const e={
    login:['帳號或密碼有誤','Check your login details'],taken:['帳號已使用','Handle taken'],slow:['請兩分鐘後重試','Try again in two minutes'],
    handle:['帳號需 3–32 個英數字或 . _ -，開頭為英數字','Use 3–32 letters, digits, periods, underscores or hyphens'],
    passphrase:['密碼長度須為 10–256 字元','Use a password of 10–256 characters'],register:['請先設定永久帳號','Create a login first'],
    friend:['沒有這個帳號或不能加自己','Account unavailable'],already:['已送過邀請或已經是好友','Already connected or pending'],
    inuse:['請先修改使用此連線的助手','Change the agents using this connection first'],
    secret:['請提供 API 金鑰','API key required'],probe:['無法讀取模型清單，請檢查服務與權限','Could not list models. Check access.'],
    hubOffline:['私人工作區未連線，請重新開啟 Agent Hub','Private workspace is unavailable. Restart Agent Hub.'],
    hubRejected:['私人工作區 未接受這次操作，請更新資料後確認','Private workspace rejected this action. Refresh to check.'],
    hubUnknown:['無法確認投遞，請先到私人工作區 查看，避免重送','Delivery unclear. Check the private workspace before retrying.'],
    passive:['這個頻道只保存資料，請使用交叉討論頻道','This channel does not deliver messages. Choose a discussion channel.'],
    invalid:['請確認欄位格式及長度','Check the values and their lengths'],
    denied:['目前沒有這項權限。訪客使用助手需要房主允許。','Not allowed. Guest access to assistants requires owner approval.'],
    name:['名稱重複或格式錯誤','Duplicate or invalid name'],
    limit:['已達此預覽版的數量上限','Preview limit reached'],
    missing:['內容已不存在','This item is no longer available'],
    expired:['邀請已過期或已使用，請向房主索取新連結。','Invite expired or used. Request a fresh link.'],
    conflict:['內容已被更新，請關閉後再試。','Content changed. Close and retry.'],
    model:['尚未開放模型或缺少送出確認','Model unavailable or confirmation required'],
    model_failed:['訊息已送出，模型未能回覆。請檢查模型設定。','Message sent. Check the model connection.'],
    auth:['此連線已失效，請重新加入。','Access expired. Please rejoin.'],
    claimed:['這個空間已有房主，請用原瀏覽器或邀請連結開啟。','Use the original browser or an invitation link.'],
    busy:['資料庫忙碌，請稍後再試。','Database busy. Please retry.']
  }
  return (e[key]||['連不上社群服務，請確認服務已啟動。','Cannot connect to the community server.'])[Number(h.en)]
}
export async function request(data){
  const auth=embedded?{'X-Agent-Hub':'1','X-Community-Window':tabID}:{Authorization:'Bearer '+(h.token||'')}
  const res=await fetch(embedded?'/hub/community':'/api',{method:'POST',headers:{'Content-Type':'application/json',...auth},body:JSON.stringify(data)})
  const result=await res.json()
  if(!res.ok)throw Error(result.error)
  return result
}
let seq=0
export async function sync(space=h.space?.id,full=false,preferred=''){
  const ticket=++seq
  const res=await request({op:'sync',space,rev:full?0:h.space?.rev})
  if(ticket!==seq)return
  h.network=false
  if(res.unchanged)return
  if(!res.space){
    if(h.space)close()
    Object.assign(h,{me:res.user,space:null,spaces:[],people:[],native:false,editor:null,loading:false})
    return
  }
  const changed=h.space?.id!==res.space.id
  h.native=!!res.native;h.providers=res.providers||[]
  if(changed||!['owner','admin'].includes(res.user.role)){h.canvasEditing=false;h.editor=null}
  if(changed)h.fullWidget=''
  if(changed){h.editor=null;h.drawer='';h.hidePanels=false}
  h.me=res.user;h.space=res.space;h.spaces=res.spaces;h.people=res.people;h.model=res.model
  const last=sessionStorage.getItem('community.room.'+h.space.id)
  if(changed||preferred) selectRoom(preferred || res.space.channels.find(c=>c.id===last)?.id || res.space.channels[0].id,true)
}
export async function switchSpace(id){
  if(h.busy){toast(t('儲存中，請稍候。','Saving changes. Please wait.'));return}
  remember();close()
  try{await sync(id,true)}catch(e){toast(errText(e.message))}
}
export async function start(){
  if(invite){h.loading=false;return}
  try {
    if(!embedded&&!h.token) {
      const x=await request({op:'bootstrap'})
      persist('owner',x.token);h.token=x.token
    }
    await sync(undefined,true)
  }catch(e){if(['auth','claimed','denied'].includes(e.message))open('login',{});else h.error=errText(e.message)}
  finally{h.loading=false}
}
setInterval(async()=>{
  if(!h.active||!h.me||h.busy||document.hidden||h.modal==='login'||h.modal==='join')return
  try{await sync()}catch(e){
    h.network=true
    if(e.message==='auth'){clearUser();open('login')}
    else if(e.message==='denied'){close();h.space=null;await sync(null,true).catch(()=>{})}
  }
},1800)
export async function act(op,detail={},done){
  if(h.busy){toast(t('上一個操作仍在處理，請稍後再試。','Please wait for the previous action.'));return}
  h.busy=true;h.error=''
  const id=h.space?.id
  try{
    const r=await request({op,space:id,channel:h.room?.id,...detail})
    if(op==='join'){clearUser();h.token=r.token;sessionStorage.setItem('community.guest',r.token);h.invite=null}
    await sync(r.space||id,true,r.channel)
    if(done)done(r)
    if(r.error)toast(errText(r.error))
    return r
  }catch(e){
    if(h.modal)h.error=errText(e.message)
    else toast(errText(e.message))
  }finally{h.busy=false}
}
function remember(){
  if(h.channel)h.drafts[h.chatKey]={draft:h.draft,image:h.image,reply:h.reply}
}
export function selectRoom(id,skip=false){
  if(!skip&&h.busy)return
  if(!skip)remember()
  h.channel=id;h.drawer='';h.reaction='';h.highlight=''
  sessionStorage.setItem('community.room.'+h.space.id,id)
  const saved=h.drafts[h.chatKey]||{}
  h.draft=saved.draft||'';h.image=saved.image||'';h.reply=saved.reply||null;h.jump++
}
export function focusComposer(){
  nextTick(()=>uiRoot()?.querySelector('#compose')?.focus())
}
export function mention(a){
  h.drawer=''
  if(h.canvas && !h.layout.canvas.some(r=>r.key==='stream'))h.fullWidget='stream'
  h.draft=h.draft.replace(/[@＠][\w\u3400-\u9fff-]*$/,'')
  if(h.draft&&!h.draft.endsWith(' '))h.draft+=' '
  h.draft+='@'+a.name+' '
  focusComposer()
}
let nonce, previous
export function privateHub(agent,text){
  const key=agent.toLowerCase()==='gemini'?'neon':agent.toLowerCase()
  open('native',{tab:['dot','duet','muse'].includes(key)?'dm':'group',agent:key,text,original:text?h.draft:null})
}
export async function send(confirm=''){
  if(h.busy||(!h.draft.trim()&&!h.image))return
  const body=h.draft.trim()
  const nativeMatch=h.native&&body.match(/^[@＠](codex|claude|neon|gemini|dot|duet|muse)(?=\s|$)/i)
  if(nativeMatch){
    privateHub(nativeMatch[1],body.slice(nativeMatch[0].length).trim())
    return
  }
  const target=h.space.agents.find(a=>a.behavior==='model'&&mentionParts(body).some(s=>/^[@＠]/.test(s)&&s.slice(1).toLowerCase()===a.name.toLowerCase()))
  if(target&&!confirm&&h.operator){open('confirm',{target,config:h.providers.find(p=>p.id===target.provider)});return}
  const fields={body,image:h.image,parent:h.reply?.id,lang:h.en?'en':'zh',confirm,
    provider:h.form.target?.provider,revision:h.form.config?.revision,prompt:h.form.target?.description}
  const key=JSON.stringify([h.chatKey,fields])
  if(key!==previous){nonce=crypto.randomUUID();previous=key}
  close();h.working=!!target
  await act('message',{...fields,nonce},()=>{
    previous=null
    if(h.draft.trim()===body)h.draft=''
    h.image='';h.reply=null;h.jump++
  })
  h.working=false;focusComposer()
}
export function locate(m,channel=h.room.id){
  close()
  if(h.canvas && !h.layout.canvas.some(r=>r.key==='stream'))h.fullWidget='stream'
  if(channel!==h.channel)selectRoom(channel)
  h.highlight=m.id
  nextTick(()=>{uiRoot()?.getElementById('m-'+m.id)?.scrollIntoView({block:'center'});setTimeout(()=>{if(h.highlight===m.id)h.highlight=''},1800)})
}
export function react(m,e){
  h.reaction=''
  act('react',{message:m.id,emoji:e})
}
export function edit(){
  close();h.hidePanels=false
  h.canvasEditing=false
  h.editor={name:h.space.name,layout:copyObj(h.space.layout),base:copyObj(h.space.layout)}
}
export function editAgent(a){
  open('agent',a?copyObj(a):{name:'',icon:'nova',description:'',behavior:'brief'})
}
export function makeInvite(){
  open('invite',{link:''})
  act('invite',{},r=>{if(h.modal==='invite')h.form.link=location.origin+'/#invite='+r.code})
}
export function switchTemplate(view){h.editor.layout=preset(view)}
export function exportTheme(){
  const data={schema:'agenthub.layout.v1',name:h.editor.name,layout:h.editor.layout}
  const url=URL.createObjectURL(new Blob([JSON.stringify(data,null,2)],{type:'application/json'}))
  const a=document.createElement('a');a.href=url;a.download='agent-hub-layout.json';a.click();setTimeout(()=>URL.revokeObjectURL(url),5000)
}
export async function importTheme(event){
  const el=event.target
  try{
    const file=el.files[0];if(!file||file.size>10000)throw Error()
    const obj=JSON.parse(await file.text()),l=obj.layout
    if(obj.schema!=='agenthub.layout.v1'||!Object.hasOwn(templates,l.view)||!Object.hasOwn(colors,l.color)||
      !['left','right'].includes(l.side)||!Array.isArray(l.panels)||new Set(l.panels).size!==l.panels.length||
      !l.panels.every(x=>['pins','poll','people'].includes(x))||typeof obj.name!=='string'||obj.name.length>28||!obj.name.trim())throw Error()
    if(l.canvas&&!validGrid(l.canvas))throw Error()
    h.editor.name=obj.name
    h.editor.layout={view:l.view,color:l.color,panels:l.panels,side:l.side,compact:!!l.compact,...(l.canvas?{canvas:l.canvas}:{})}
  }catch{toast(tr('請選擇有效的空間版面檔','Select a valid layout file'))}
  finally{el.value=''}
}

function clearUser(){
  seq++
  Object.assign(h,{me:null,space:null,spaces:[],people:[],drafts:{},draft:'',image:'',reply:null,
    editor:null,fullWidget:'',canvasEditing:false,token:null,native:false,providers:[],channel:'',error:'',form:{}})
}
export async function authenticate(action,fields={}){
  if(h.busy)return
  h.busy=true;h.error=''
  try{
    const r=await request({op:action,...fields})
    if(embedded){await sync(h.space?.id,true);close();return}
    const tab=sessionStorage.getItem('community.guest')===h.token
    if(action==='logout'){
      if(h.token===stored('owner'))localStorage.removeItem('community.owner')
      sessionStorage.removeItem('community.guest');clearUser();open('login');return
    }
    if(action==='register'&&!tab)persist('owner',r.token)
    else sessionStorage.setItem('community.guest',r.token)
    const sid=action==='register'?h.space?.id:r.space
    clearUser();h.token=r.token;h.invite=null
    await sync(sid,true);close()
  }catch(e){h.error=errText(e.message)}finally{h.busy=false}
}
export function design(){
  if(!h.admin)return
  if(!h.editor)edit()
  h.drawer='';h.fullWidget=''
  if(!h.editor.layout.canvas)h.editor.layout.canvas=defaults(h.layout.view)
  h.canvasEditing=true
}
export function finishDesign(){
  act('layout',h.editor,()=>{h.fullWidget='';h.editor=null;h.canvasEditing=false;toast(t('版面已儲存','Layout saved'))})
}
export const roles=()=>({owner:t('房主','Owner'),admin:t('管理員','Admin'),moderator:t('版主','Moderator'),member:t('成員','Member'),reader:t('唯讀','Reader')})
