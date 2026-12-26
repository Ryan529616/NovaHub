<script setup>
import {computed,ref,onMounted,onUnmounted,nextTick} from 'vue'
import {Check,ChevronDown,ChevronRight,Contact,Focus,GripHorizontal,LayoutGrid,Maximize2,MessagesSquare,Minimize2,Orbit,Pin,Plus,Redo2,Rows3,Settings2,SlidersHorizontal,Sparkles,Trash2,Undo2,Users,Vote,X,Columns3,BringToFront,ArrowUpRight,Move,Maximize} from 'lucide-vue-next'
import {h,t,close,design,finishDesign,mention,open,toast,copyObj,colors} from './hub.js'
import {keys,minW,minH,defaults,place,bottom,pack,addBlock,clamp} from './grid.js'
import Widget from './Widget.vue'
import LayoutChoices from './LayoutChoices.vue'
import Board from './Board.vue'
import Avatar from './Avatar.vue'
import Conversation from './Conversation.vue'
const names=computed(()=>({stream:h.layout.view==='feed'?t('動態牆','Feed'):t('頻道對話','Conversation'),tasks:t('任務看板','Tasks'),hub:'Agent Hub',people:t('空間成員','Members'),pins:t('釘選訊息','Pinned'),poll:t('頻道投票','Poll'),agents:t('AI 夥伴','Assistants'),friends:t('好友與私訊','Friends')}))
const icons={stream:MessagesSquare,tasks:Columns3,hub:Orbit,people:Users,pins:Pin,poll:Vote,agents:Sparkles,friends:Contact}
const grid=computed(()=>h.layout.canvas||[])
const editing=computed(()=>h.canvasEditing)
const focus=ref(grid.value[0]?.key||'stream')
const current=computed(()=>grid.value.find(v=>v.key===focus.value)||grid.value[0])
const undo=ref([]),redo=ref([]),tray=ref(false),surface=ref(),scroller=ref(),drag=ref(null)
const list=computed(()=>{
  if(h.fullWidget&&!editing.value)return [{key:h.fullWidget,x:0,y:0,w:12,h:12}]
  return [...grid.value].sort((a,b)=>a.y-b.y||a.x-b.x)
})
function change(value,prev=grid.value){
  if(JSON.stringify(value)===JSON.stringify(prev))return
  undo.value=[...undo.value.slice(-39),copyObj(prev)];redo.value=[];h.editor.layout.canvas=value
}
function step(a,b){
  if(a.length){b.push(copyObj(grid.value));h.editor.layout.canvas=a.pop()}
}
function cancel(){h.editor=null;h.canvasEditing=false;h.fullWidget=''}
function add(k){
  const rows=addBlock(grid.value,k)
  if(rows===grid.value)return toast(t('請先整理畫布','Compact the grid first'))
  change(rows);focus.value=k;tray.value=false
  nextTick(()=>surface.value?.querySelector('[data-block="'+k+'"]')?.scrollIntoView({block:'nearest'}))
}
function adjust(item,key,val){
  const max={x:12-item.w,y:96-item.h,w:12-item.x,h:96-item.y}
  const min={x:0,y:0,w:minW(item.key),h:minH(item.key)}
  const n=clamp(Math.round(Number(val)||0),min[key],max[key])
  change(place(grid.value,{...item,[key]:n}))
}
function begin(e,r,type){
  if(!editing.value||e.button!==0||drag.value)return
  e.preventDefault()
  focus.value=r.key;tray.value=false
  const style=getComputedStyle(surface.value)
  const gap=parseFloat(style.columnGap)
  drag.value={id:e.pointerId,type,r:{...r},before:copyObj(grid.value),sx:e.clientX,sy:e.clientY,scroll:scroller.value.scrollTop,
    dx:(surface.value.clientWidth+gap)/12,dy:parseFloat(style.gridAutoRows)+parseFloat(style.rowGap)}
  e.currentTarget.setPointerCapture(e.pointerId)
}
function motion(e){
  const d=drag.value
  if(!d||e.pointerId!==d.id||!h.editor)return
  const s=scroller.value
  const edge=s.getBoundingClientRect()
  if(e.clientY>edge.bottom-32)s.scrollTop+=16
  if(e.clientY<edge.top+30)s.scrollTop-=16
  const dx=Math.round((e.clientX-d.sx)/d.dx),dy=Math.round((e.clientY-d.sy+s.scrollTop-d.scroll)/d.dy)
  const n={...d.r}
  if(d.type==='move'){n.x+=dx;n.y+=dy}
  else{n.w=Math.min(12-n.x,n.w+dx);n.h=Math.min(96-n.y,n.h+dy)}
  h.editor.layout.canvas=place(d.before,n)
}
function finish(e){
  if(!drag.value||e.pointerId!==drag.value.id)return
  const d=drag.value;drag.value=null
  if(!h.editor)return
  if(e.type==='pointercancel')h.editor.layout.canvas=d.before
  else change(grid.value,d.before)
}
function arrows(e,r){
  const diff={ArrowLeft:['x',-1],ArrowRight:['x',1],ArrowUp:['y',-1],ArrowDown:['y',1]}[e.key]
  if(!diff)return
  e.preventDefault()
  const prop=e.shiftKey?({x:'w',y:'h'})[diff[0]]:diff[0]
  adjust(r,prop,r[prop]+diff[1])
}
onMounted(()=>{
  window.addEventListener('pointermove',motion);window.addEventListener('pointerup',finish);window.addEventListener('pointercancel',finish)
})
onUnmounted(()=>{
  window.removeEventListener('pointermove',motion);window.removeEventListener('pointerup',finish);window.removeEventListener('pointercancel',finish)
})
</script>
<template>
<div class="studio" :class="{designing:editing,zoomed:h.fullWidget&&!editing}">
  <div class="studioBar" v-if="editing">
    <div class="tools">
      <button class="primary" @click="tray=!tray"><Plus :size="16"/>{{t('加元件','Widgets')}}<ChevronDown :size="13"/></button>
      <button class="icon" title="Undo" @click="step(undo,redo)" :disabled="!undo.length"><Undo2/></button>
      <button class="icon" title="Redo" @click="step(redo,undo)" :disabled="!redo.length"><Redo2/></button>
      <button class="icon" :title="t('收緊間距','Compact')" @click="change(pack(grid))"><Rows3/></button>
      <span class="fill"></span>
      <button class="secondary" @click="cancel">{{t('取消','Cancel')}}</button>
      <button class="primary" @click="finishDesign" :disabled="h.busy||!!drag"><Check :size="16"/>{{t('儲存版面','Save layout')}}</button>
    </div>
    <div class="geometry" v-if="current">
      <b>{{names[current.key]}}</b>
      <label v-for="(label,k) in {x:'X',y:'Y',w:t('寬','W'),h:t('高','H')}" :key="k">{{label}}<input type="number" :aria-label="'grid-'+k" min="0" :value="current[k]" @change="adjust(current,k,$event.target.value);$event.target.value=current[k]"></label>
      <button class="icon" title="Remove" :disabled="grid.length<2" @click="change(grid.filter(i=>i.key!==current.key))"><Trash2/></button>
      <span class="fill"></span>
      <div class="tints"><button v-for="(color,key) in colors" :key="key" :aria-label="key" :style="{background:color}" @click="h.layout.color=key"><Check v-if="h.layout.color===key" :size="13"/></button></div>
    </div>
    <div class="library" v-if="tray">
      <LayoutChoices community :grid="grid" :en="h.en" @select="rows=>{change(rows);focus='stream';tray=false;scroller.scrollTop=0}"/>
      <button v-for="key in keys" :key="key" :disabled="grid.some(v=>v.key===key)" @click="add(key)"><component :is="icons[key]" :size="17"/>{{names[key]}}<Check v-if="grid.some(v=>v.key===key)" :size="13"/></button>
      <button class="resetGrid" @click="change(defaults(h.layout.view));tray=false">{{t('還原預設排列','Default grid')}}</button>
    </div>
  </div>
  <div class="canvasScroll" ref="scroller" @click="tray=false">
    <div class="canvasGrid" ref="surface" :style="{'--depth':bottom(grid)}">
      <section v-for="r in list" :key="r.key" :data-block="r.key" class="tile" :class="{active:editing&&current.key===r.key,held:drag?.r.key===r.key}" :style="{gridColumn:(r.x+1)+' / span '+r.w,gridRow:(r.y+1)+' / span '+r.h}" @pointerdown="focus=r.key">
        <div class="tileBar" v-if="editing" @pointerdown="begin($event,r,'move')" tabindex="0" @keydown="arrows($event,r)" :aria-label="names[r.key]">
          <GripHorizontal :size="17"/><b>{{names[r.key]}}</b><small>{{r.w}} × {{r.h}}</small>
        </div>
        <button class="expand icon" v-else :aria-label="'Zoom '+r.key" @click="h.fullWidget=h.fullWidget?'':r.key"><Minimize2 v-if="h.fullWidget"/><Maximize2 v-else/></button>
        <div class="inside" :inert="editing">
          <Conversation v-if="r.key==='stream'" :key="h.chatKey"/>
          <Board v-else-if="r.key==='tasks'"/>
          <div class="nativeTile" v-else-if="r.key==='hub'">
            <div class="nativeTitle"><img src="/orbit.svg" width="32"><div><b>Agent Hub</b><small>{{h.native?t('房主私人工作區','Private workspace'):t('私人連接器','Private connector')}}</small></div></div>
            <template v-if="h.native">
              <button v-for="(title,key) in {dm:t('AI 私訊','Agent DMs'),group:t('群組協作','Group chat'),channel:t('多輪互評','Cross-review')}" @click="open('native',{tab:key})">{{title}}<ArrowUpRight :size="15"/></button>
            </template>
            <p v-else class="notice">{{t('僅在已連接私人工作區的房主裝置開放。','Requires a paired Hub administrator.')}}</p>
          </div>
          <div class="tileAgents" v-else-if="r.key==='agents'">
            <h2><Sparkles :size="17"/>{{names.agents}}</h2>
            <button v-for="a in h.space.agents" :key="a.id" @click="mention(a)"><Avatar v-bind="a"/><div><b>{{a.name}}</b><small>{{a.description}}</small></div></button>
          </div>
          <div class="nativeTile" v-else-if="r.key==='friends'">
            <div class="nativeTitle"><Contact/><b>{{names.friends}}</b></div>
            <button @click="open(h.me.handle?'friends':'register')">{{h.me.handle?t('開啟好友列表','Open friends'):t('設定帳號','Create a login')}}<ArrowUpRight :size="16"/></button>
            <p class="notice">{{t('好友與私訊只對你顯示。','Only you can see your friends and DMs.')}}</p>
          </div>
          <Widget v-else :id="r.key"/>
        </div>
        <button v-if="editing" class="resize" :aria-label="'Resize '+r.key" @pointerdown="begin($event,r,'size')"><i></i></button>
      </section>
    </div>
  </div>
</div>
</template>
