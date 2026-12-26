<script setup>
import {Plus,ChevronRight,ChevronLeft} from 'lucide-vue-next'
import {h,t,open,act} from './hub.js'
const tasks=()=>open('task',{text:''})
</script>
<template>
    <div class="kanban">
      <div class="boardTitle"><b>{{t('任務看板','Task board')}}</b><button v-if="h.mod" @click="tasks"><Plus :size="16"/>{{t('新增任務','Add task')}}</button></div>
      <div class="lanes">
        <section v-for="(title,i) in [t('待辦','To do'),t('進行中','Doing'),t('完成','Done')]" :key="i" @dragover.prevent @drop.prevent="act('move',{task:$event.dataTransfer.getData('text/plain'),state:i})">
          <h3><i :class="'dot'+i"></i>{{title}}<small>{{h.room.tasks.filter(v=>v.state===i).length}}</small></h3>
          <div v-for="v in h.room.tasks.filter(v=>v.state===i)" :key="v.id" :draggable="h.mod" @dragstart="$event.dataTransfer.setData('text/plain',v.id)" class="ticket">
            <span>{{v.body}}</span>
            <div v-if="h.mod"><button v-if="i>0" @click="act('move',{task:v.id,state:i-1})" aria-label="Previous"><ChevronLeft :size="15"/></button><button v-if="i<2" @click="act('move',{task:v.id,state:i+1})" aria-label="Next"><ChevronRight :size="15"/></button></div>
          </div>
        </section>
      </div>
    </div>
</template>
