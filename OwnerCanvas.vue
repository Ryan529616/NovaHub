<script setup>
import {computed,ref,onMounted,onUnmounted,nextTick,watch} from 'vue'
import {Check,ChevronRight,GripHorizontal,PanelsTopLeft,MessagesSquare,Pin,Users,Orbit,Bell,Hash,FolderOpen,Plus,RotateCcw,X,Undo2,Redo2,Download,Upload,ArrowUpRight,Rows3,GalleryVerticalEnd,AlignJustify} from 'lucide-vue-next'
import Face from './Face.vue'
import LayoutChoices from './community/LayoutChoices.vue'
import {place,rect,pack,addBlock,clamp} from './community/grid'
import {palette,names,defaults,copy,valid,editing,appearance,draftLayout,saveLayout,cancel,fullChat,isLocal} from './desktopLayout'

const p=defineProps({room:Object,online:Boolean,channels:Array,rooms:Array,todo:Number,namesFor:Function,marks:Array})
const emit=defineEmits(['go','panel','people','mention','community','locate','feedback'])
const icons={stream:MessagesSquare,people:Users,agents:Orbit,pins:Pin,friends:Hash,poll:Bell,hub:GalleryVerticalEnd}
const narrow=window.matchMedia('(max-width: 1030px)')
const small=ref(narrow.matches)
const adapt=()=>{small.value=narrow.matches}
const active=computed(()=>editing.value||(!small.value&&!fullChat.value&&appearance.value.grid.length>0))
const grid=computed(()=>appearance.value.grid)
const chosen=ref('stream'),drag=ref(null),tray=ref(false),undo=ref([]),redo=ref([]),surface=ref(null),viewport=ref(null)
const focus=computed(()=>grid.value.find(r=>r.key===chosen.value)||grid.value[0])
const tints={iris:'鳶尾紫',blue:'湖水藍',sea:'松石綠',sun:'陶土橘',rose:'玫瑰紅',grape:'葡萄紫'}
const library=computed(()=>Object.keys(names).filter(k=>k!=='stream'&&(k!=='hub'||isLocal)))
const coords=v=>({gridColumn:(v.x+1)+' / span '+v.w,gridRow:(v.y+1)+' / span '+v.h})
const stream=computed(()=>grid.value.find(i=>i.key==='stream'))
const dms=computed(()=>p.rooms.filter(r=>r.kind==='dm'&&!r.archived))
function commit(next,previous=appearance.value){
  if(!editing.value||drag.value||!valid(next.grid)||JSON.stringify(next)===JSON.stringify(previous))return
  undo.value=[...undo.value.slice(-39),copy(previous)]
  redo.value=[];draftLayout.value=next
}
function push(g,old=grid.value){
  if(JSON.stringify(g)===JSON.stringify(old)&&!appearance.value.reset)return
  commit({...appearance.value,grid:g,reset:false},{...appearance.value,grid:old})
}
function preset(rows){
  push(rows);chosen.value='stream';tray.value=false
  viewport.value.scrollTop=0
}
function adjust(key,delta){
  const r=focus.value
  if(!r)return
  const limit=key==='w'?12-r.x:96-r.y
  push(place(grid.value,{...r,[key]:clamp(r[key]+delta,1,limit)}))
}
function step(a,b){
  if(a.length&&!drag.value){b.push(copy(appearance.value));draftLayout.value=a.pop();tray.value=false}
}
function start(e,r,size){
  if(drag.value||e.button!==0)return
  tray.value=false;chosen.value=r.key;e.preventDefault()
  const css=getComputedStyle(surface.value),gap=parseFloat(css.columnGap)
  drag.value={id:e.pointerId,r:{...r},size,old:copy(grid.value),x:e.clientX,y:e.clientY,
    left:viewport.value.scrollLeft,top:viewport.value.scrollTop,
    dy:parseFloat(css.gridAutoRows)+parseFloat(css.rowGap),dx:(surface.value.clientWidth+gap)/12}
  e.currentTarget.setPointerCapture(e.pointerId)
}
function motion(e){
  const d=drag.value
  if(!d||e.pointerId!==d.id||!editing.value)return
  const sc=viewport.value,box=sc.getBoundingClientRect()
  if(e.clientY>box.bottom-22)sc.scrollTop+=10
  if(e.clientY<box.top+22)sc.scrollTop-=10
  const dx=Math.round((e.clientX-d.x+sc.scrollLeft-d.left)/d.dx),dy=Math.round((e.clientY-d.y+sc.scrollTop-d.top)/d.dy)
  const item={...d.r}
  if(d.size){
    item.w=Math.min(item.w+dx,12-item.x);item.h=Math.min(item.h+dy,96-item.y)
  }else{item.x+=dx;item.y+=dy}
  const v=place(d.old,item)
  if(valid(v))draftLayout.value.grid=v
}
function end(e){
  if(!drag.value||drag.value.id!==e.pointerId)return
  const first=drag.value.old;drag.value=null
  if(!editing.value)return
  if(e.type==='pointercancel')draftLayout.value.grid=first
  else push(grid.value,first)
}
function arrows(e,v){
  const d={ArrowLeft:['x',-1],ArrowRight:['x',1],ArrowUp:['y',-1],ArrowDown:['y',1]}[e.key]
  if(!d)return
  e.preventDefault()
  const key=e.shiftKey?(d[0]==='x'?'w':'h'):d[0]
  push(place(grid.value,{...v,[key]:v[key]+d[1]}))
}
function add(k){
  const v=addBlock(grid.value,k)
  if(v===grid.value)return emit('feedback','請先整理畫布空間')
  push(v);chosen.value=k;tray.value=false
  nextTick(()=>surface.value.querySelector('[data-native="'+k+'"]')?.scrollIntoView({block:'nearest'}))
}
function resetEdit(){undo.value=[];redo.value=[];tray.value=false;chosen.value='stream';drag.value=null}
watch(editing,isEditing=>{if(!isEditing)resetEdit()})
function save(){
  const {grid:items,dense,tint,reset}=appearance.value
  if(saveLayout({grid:reset?[]:items,dense,tint})){
    resetEdit()
    emit('feedback',small.value?'已儲存，放寬視窗後會顯示元件':'已儲存這台裝置的排版')
  }
  else emit('feedback','無法儲存，請先匯出版面')
}
function download(){
  const {grid,tint,dense}=appearance.value
  const file=new Blob([JSON.stringify({schema:'agenthub.desktop.v1',grid,tint,dense},null,2)],{type:'application/json'})
  const url=URL.createObjectURL(file),link=document.createElement('a')
  link.href=url;link.download='Agent-Hub-Desktop.json';link.click();setTimeout(()=>URL.revokeObjectURL(url),3000)
}
async function load(e){
  const file=e.target.files[0];e.target.value=''
  if(!file)return
  const initial=draftLayout.value
  try{
    if(file.size>12000)throw Error()
    const obj=JSON.parse(await file.text())
    if(draftLayout.value!==initial)return
    if(!editing.value||obj.schema!=='agenthub.desktop.v1'||!valid(obj.grid)||!Object.hasOwn(palette,obj.tint))throw Error()
    commit({grid:obj.grid,tint:obj.tint,dense:!!obj.dense});chosen.value='stream';viewport.value.scrollTop=0
  }catch{emit('feedback','請選擇正確的桌面排版檔')}
}
function layoutKeys(e){
  if(!editing.value||!(e.ctrlKey||e.metaKey)||drag.value||e.isComposing)return
  const key=e.key.toLowerCase()
  if(key==='z'||key==='y'){
    e.preventDefault()
    if(e.shiftKey||key==='y')step(redo.value,undo.value)
    else step(undo.value,redo.value)
  }
}
onMounted(()=>{
  window.addEventListener('keydown',layoutKeys)
  narrow.addEventListener('change',adapt)
  window.addEventListener('pointermove',motion)
  window.addEventListener('pointerup',end)
  window.addEventListener('pointercancel',end)
})
onUnmounted(()=>{
  window.removeEventListener('keydown',layoutKeys)
  narrow.removeEventListener('change',adapt)
  window.removeEventListener('pointermove',motion)
  window.removeEventListener('pointerup',end)
  window.removeEventListener('pointercancel',end)
})
</script>
<template>
<div class="owner-desk" :class="{tiled:active,arrange:editing}">
  <div v-if="editing" class="desk-controls">
    <div class="desk-actions">
      <strong><PanelsTopLeft/>自由排版</strong>
      <button class="desk-add" :aria-expanded="tray" @click="tray=!tray"><Plus/>加元件</button>
      <button title="復原" aria-keyshortcuts="Control+Z" :disabled="!undo.length" @click="step(undo,redo)"><Undo2/></button>
      <button title="重做" aria-keyshortcuts="Control+Shift+Z" :disabled="!redo.length" @click="step(redo,undo)"><Redo2/></button>
      <button title="收緊間距" @click="push(pack(grid))"><Rows3/></button>
      <span class="d-spacer"></span>
      <button class="desk-cancel" @click="cancel()">取消</button>
      <button class="desk-primary" :disabled="!!drag" @click="save"><Check/>儲存版面</button>
    </div>
    <div class="desk-library" v-if="tray">
      <button v-for="key in library" :key="key" :disabled="grid.some(x=>x.key===key)" @click="add(key)"><component :is="icons[key]"/>{{names[key]}}<Check v-if="grid.some(x=>x.key===key)"/></button>
      <button @click="preset(defaults())">常用配置</button>
    </div>
  </div>
  <div class="desk-properties" v-if="editing" @click="tray=false">
    <section class="desk-starters">
      <h3>版面配置</h3>
      <LayoutChoices :grid="grid" @select="preset"/>
    </section>
    <section class="desk-looks">
      <h3>主題色 <span>{{tints[appearance.tint]}}</span></h3>
      <div class="desk-colors"><button v-for="(color,id) in palette" :key="id" :aria-label="id" :title="tints[id]" :style="{background:color}" :aria-pressed="appearance.tint===id" @click="commit({...appearance,tint:id})"><Check v-if="appearance.tint===id"/></button></div>
      <button class="dense-switch" title="緊湊訊息" :aria-pressed="appearance.dense" @click="commit({...appearance,dense:!appearance.dense})"><AlignJustify/>緊湊訊息<i/></button>
    </section>
    <section class="desk-size" v-if="focus">
      <h3>元件尺寸 <span>{{names[focus.key]}}</span></h3>
      <div>
        <label v-for="(label,key) in {w:'寬',h:'高'}" :key="key"><span>{{label}}</span>
         <button :aria-label="'縮小'+label" @click="adjust(key,-1)">−</button><b>{{focus[key]}}</b>
         <button :aria-label="'增加'+label" @click="adjust(key,1)">+</button>
        </label>
      </div>
    </section>
    <div class="desk-actions desk-files">
      <button title="匯入桌面排版" @click="$refs.upload.click()"><Upload/>匯入</button>
      <button title="匯出桌面排版" @click="download"><Download/>匯出</button>
      <input type="file" accept=".json" hidden ref="upload" @change="load">
      <button title="還原預設色彩與排版，儲存後套用" aria-label="還原預設" @click="commit({grid:[rect('stream',0,0,12,12)],dense:false,tint:'iris',reset:true});chosen='stream'"><RotateCcw/></button>
    </div>
  </div>
  <div ref="viewport" class="desk-scroll" @click="tray=false">
    <div class="owner-grid" ref="surface">
      <div class="desk-tile original-flow" data-native="stream" :class="{selected:focus?.key==='stream'}" @pointerdown="editing&&(chosen='stream')" :style="active?coords(stream):null">
        <div v-if="editing" tabindex="0" class="desk-grip" @pointerdown="start($event,stream,false)" @keydown="arrows($event,stream)"><GripHorizontal/>對話<small>{{stream.w}} × {{stream.h}}</small></div>
        <div class="native-cell" :inert="editing"><slot/></div>
        <button v-if="editing" class="corner" title="縮放對話" @pointerdown="start($event,stream,true)"></button>
      </div>
      <template v-if="active">
        <div v-for="tile in grid.filter(r=>r.key!=='stream')" :key="tile.key" class="desk-tile" :class="{selected:focus?.key===tile.key}" @pointerdown="editing&&(chosen=tile.key)" :style="coords(tile)" :data-native="tile.key">
          <div v-if="editing" class="desk-grip" tabindex="0" @pointerdown="start($event,tile,false)" @keydown="arrows($event,tile)">
            <GripHorizontal/>{{names[tile.key]}}<small>{{tile.w}} × {{tile.h}}</small>
            <button :title="'移除'+names[tile.key]" @pointerdown.stop @click.stop="push(grid.filter(v=>v.key!==tile.key))"><X/></button>
          </div>
          <div class="mini-content" :inert="editing">
            <h3><component :is="icons[tile.key]"/>{{names[tile.key]}}</h3>
            <template v-if="tile.key==='agents'">
              <button v-for="r in dms" :key="r.id" @click="emit('go',r.id)"><Face :who="r.id"/><span class="crop">{{r.name}}</span><b v-if="r.unread">{{r.unread}}</b><ChevronRight v-else/></button>
            </template>
            <template v-if="tile.key==='people'">
              <button v-for="a in room?.members||[]" :key="a" @click="emit('mention',a)"><Face :who="a"/><span class="crop">{{namesFor(a)}}</span><small>{{room.kind==='group'?'提及':'開啟'}}</small></button>
              <button v-if="online&&room?.kind==='group'" @click="emit('people')"><Users/>成員與邀請</button>
              <p v-if="!room?.members.length">尚無 AI 成員</p>
            </template>
            <template v-if="tile.key==='pins'">
              <button v-for="m in marks.slice(-3)" :key="m.id" @click="emit('locate',m.id)"><Pin/><span class="crop">{{m.body||'附件'}}</span></button>
              <button @click="emit('panel','pinned')"><Pin/>所有釘選</button>
              <button @click="emit('panel','files')"><FolderOpen/>聊天室檔案</button>
              <button @click="emit('panel','saved')"><GalleryVerticalEnd/>收藏</button>
            </template>
            <template v-if="tile.key==='friends'">
              <button v-for="r in channels" :key="r.id" @click="emit('go',r.id)"><Hash/><span class="crop">{{r.name}}</span><small v-if="r.roundLimit>1">{{r.roundLimit}} 輪</small></button>
              <p v-if="!channels.length">尚無共享頻道</p>
            </template>
            <template v-if="tile.key==='poll'">
              <button @click="emit('panel','inbox')"><Bell/>待處理<b>{{todo}}</b></button>
              <button @click="emit('panel','health')"><Orbit/>連線狀態</button>
            </template>
            <template v-if="tile.key==='hub'&&isLocal">
              <button @click="emit('community','')"><Users/>我的社群</button>
              <button @click="emit('community','providers')"><Orbit/>模型與連接器</button>
              <button @click="emit('community','friends')"><MessagesSquare/>好友與私訊</button>
            </template>
          </div>
          <button v-if="editing" class="corner" :title="'縮放'+names[tile.key]" @pointerdown="start($event,tile,true)"></button>
        </div>
      </template>
    </div>
  </div>
</div>
</template>
