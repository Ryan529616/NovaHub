<script setup>
import {computed,ref} from 'vue'
import {Pin,Users,Vote,Plus,Settings2,X,Check,ArrowUp,ArrowDown,GripVertical,Download,Upload,MessagesSquare,Columns3,LayoutGrid,PanelLeft,PanelRight,ChevronRight,SlidersHorizontal, Pencil, UserPlus, Crown, Image, BarChart3} from 'lucide-vue-next'
import Widget from './Widget.vue'
import {design} from './hub.js'
import Avatar from './Avatar.vue'
import Art from './Art.vue'
import {h,t,open,close,act,who,locate,makeInvite,edit,exportTheme,importTheme,colors,templates,switchTemplate,toast,iconSrc} from './hub.js'
const titles=computed(()=>({pins:t('釘選訊息','Pinned'),poll:t('頻道投票','Poll'),people:t('空間成員','Members')}))
const icons={pins:Pin,poll:BarChart3,people:Users}
const dragged=ref('')
const layouts=[MessagesSquare,Columns3,LayoutGrid]
function move(key,i){
  const a=h.layout.panels
  const n=a.indexOf(key)
  if(n<0||i<0||i>=a.length)return
  a.splice(n,1);a.splice(i,0,key)
}
function save(){act('layout',h.editor,()=>{h.editor=null;h.hidePanels=false;toast(t('已套用空間設定','Customization saved'))})}
function newPoll(){open('poll',{title:'',options:['','']})}
</script>
<template>
  <aside v-if="h.editor" class="inspector editor">
    <header><SlidersHorizontal :size="18"/><b>{{t('自訂空間','Customize')}}</b><button class="icon" @click="h.editor=null"><X/></button></header>
    <div class="fields">
      <label>{{t('空間名稱','Space name')}}<input v-model="h.editor.name" maxlength="28"></label>
      <div class="label">{{t('版面範本','Layout')}}</div>
      <div class="layouts">
        <button v-for="(v,i) in Object.keys(templates)" :key="v" :class="{chosen:v===h.layout.view}" @click="switchTemplate(v)"><component :is="layouts[i]" :size="22"/>{{templates[v][Number(h.en)]}}</button>
      </div>
      <button class="designButton" @click="design"><LayoutGrid :size="16"/>{{t('自由排版','Design canvas')}}<ChevronRight :size="15"/></button>
      <div class="label">{{t('主題色','Accent')}}</div>
      <div class="colors"><button v-for="(c,key) in colors" :key="key" :aria-label="key" :style="{background:c}" :class="{current:h.layout.color===key}" @click="h.layout.color=key"><Check v-if="key===h.layout.color" :size="16"/></button></div>
      <template v-if="!h.canvas"><div class="label">{{t('資訊欄位置','Panel position')}}</div>
      <div class="segmented"><button v-for="side in ['left','right']" :class="{chosen:h.layout.side===side}" @click="h.layout.side=side"><PanelLeft v-if="side==='left'" :size="16"/><PanelRight v-else :size="16"/>{{side==='left'?t('左側','Left'):t('右側','Right')}}</button></div>
      <label class="checkLine">{{t('緊湊訊息','Compact messages')}}<input type="checkbox" v-model="h.layout.compact"></label>
      <div class="label">{{t('資訊欄元件','Widgets')}}</div>
      <div class="panelList">
        <div v-for="(v,i) in h.layout.panels" :key="v" draggable="true" @dragstart="dragged=v" @dragend="dragged=''" @dragover.prevent @drop.prevent="move(dragged,i)">
          <GripVertical :size="15"/>{{titles[v]}}<span class="fill"></span>
          <button aria-label="Up" :disabled="!i" @click="move(v,i-1)"><ArrowUp :size="15"/></button>
          <button aria-label="Down" :disabled="i===h.layout.panels.length-1" @click="move(v,i+1)"><ArrowDown :size="15"/></button>
          <button :aria-label="'Hide '+v" @click="h.layout.panels.splice(i,1)"><X :size="15"/></button>
        </div>
        <button class="more" v-for="v in Object.keys(titles).filter(k=>!h.layout.panels.includes(k))" @click="h.layout.panels.push(v)"><Plus :size="15"/>{{titles[v]}}</button>
      </div>
      </template><button v-if="h.canvas" class="softLink" @click="delete h.layout.canvas">{{t('切回標準版面','Use classic layout')}}</button><div class="fileLine"><button @click="exportTheme"><Download :size="15"/>{{t('匯出範本','Export')}}</button>
        <button @click="$refs.file.click()"><Upload :size="15"/>{{t('匯入範本','Import')}}</button><input ref="file" type="file" hidden accept=".json" @change="importTheme"></div>
    </div>
    <footer><button class="secondary" @click="h.editor=null">{{t('取消','Cancel')}}</button><button class="primary" :disabled="!h.editor.name.trim()||h.busy" @click="save"><Check :size="17"/>{{t('儲存設定','Save changes')}}</button></footer>
  </aside>
  <aside v-else-if="h.layout.panels.length" class="inspector details" :class="{shown:h.drawer==='side'}">
    <header><b>{{t('頻道資訊','Channel details')}}</b><button class="icon" @click="close"><X/></button></header>
    <Widget v-for="key in h.layout.panels" :key="key" :id="key"/>
  </aside>
</template>
