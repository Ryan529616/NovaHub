<script setup>
import {computed,ref} from 'vue'
import {Pin,Users,Vote,Plus,Settings2,X,Check,ArrowUp,ArrowDown,GripVertical,Download,Upload,MessagesSquare,Columns3,LayoutGrid,PanelLeft,PanelRight,ChevronRight,SlidersHorizontal, Pencil, UserPlus, Crown, Image, BarChart3} from 'lucide-vue-next'
import Avatar from './Avatar.vue'
import Art from './Art.vue'
import {h,t,open,close,act,who,locate,makeInvite,edit,exportTheme,importTheme,colors,templates,switchTemplate,toast,iconSrc} from './hub.js'
const titles=computed(()=>({pins:t('釘選訊息','Pinned'),poll:t('頻道投票','Poll'),people:t('空間成員','Members')}))
const icons={pins:Pin,poll:BarChart3,people:Users}
const pins=computed(()=>h.room.messages.filter(m=>m.pinned).reverse())
const p=computed(()=>h.room.poll)
const total=computed(()=>p.value?.counts.reduce((a,b)=>a+b,0)||0)
const members=computed(()=>[...h.people,...h.space.examples])
defineProps({id:String})
function newPoll(){open('poll',{title:'',options:['','']})}
</script>
<template>
    <section :key="id" class="widget" :class="id">
      <h2><component :is="icons[id]" :size="17"/>{{titles[id]}}<small v-if="id==='people'">{{members.length}}</small>
        <span class="fill"></span>
        <button v-if="h.mod&&id==='poll'" :title="t('新投票','New poll')" aria-label="New poll" @click="newPoll"><Plus :size="17"/></button>
        <button v-if="h.admin&&id==='people'" :title="t('成員管理','Manage members')" aria-label="Manage members" @click="open('members')"><Settings2 :size="17"/></button>
      </h2>
      <template v-if="id==='pins'">
        <button class="pinBlock" v-for="m in pins.slice(0,3)" :key="m.id" @click="locate(m)">
          <Art v-if="m.image" :image="m.image"/><div><b>{{who(m.author).name}}</b><p>{{m.body||t('分享插畫','Shared art')}}</p></div>
        </button>
        <button class="softLink" v-if="pins.length>3" @click="open('pins')">{{t('查看全部','See all')}} ({{pins.length}})</button>
        <p class="notice" v-if="!pins.length">{{t('目前沒有釘選訊息','No pinned posts')}}</p>
      </template>
      <template v-if="id==='poll'">
        <template v-if="p">
          <h3>{{p.title}}</h3>
          <button :disabled="h.readonly" class="vote" v-for="(opt,i) in p.options" :key="i" :class="{voted:p.mine===i}" @click="act('vote',{poll:p.id,index:i})">
            <span :style="{width:(total?p.counts[i]*100/total:0)+'%'}"></span>
            <i><Check v-if="p.mine===i" :size="11" :stroke-width="3"/></i><b>{{opt}}</b><small>{{p.counts[i]}}</small>
          </button>
          <p class="notice">{{total}} {{t('票','votes')}} · {{p.mine!=null?t('再點一次可取消','Click again to withdraw'):t('單選投票','Pick one')}}</p>
        </template>
        <button v-else-if="h.mod" class="softLink" @click="newPoll"><Plus :size="16"/>{{t('建立投票','Create poll')}}</button>
        <p class="notice" v-else>{{t('尚未開始投票','No active poll')}}</p>
      </template>
      <template v-if="id==='people'">
        <div v-for="a in members" :key="a.id" class="person">
          <Avatar v-bind="a"/><span>{{a.name}}<small v-if="a.id===h.me.id">{{t('（你）',' (you)')}}</small></span>
          <Crown v-if="a.owner" :size="15" color="#bf8838"/>
          <small v-else>{{h.space.examples.includes(a)?t('範例','Demo'):t('成員','Member')}}</small>
        </div>
      </template>
    </section>
</template>
