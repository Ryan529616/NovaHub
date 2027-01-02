<script setup>
import {computed} from 'vue'
import {Hash,NotebookPen} from 'lucide-vue-next'
import Face from './Face.vue'
import {initial} from './organize'
const props=defineProps({room:Object,tone:String})
const hues=[248,205,168,32,345,285]
const hue=computed(()=>hues[Array.from(props.room.id).reduce((n,c)=>(n*31+c.charCodeAt(0))>>>0,7)%hues.length])
const alone=computed(()=>props.room.kind==='group'&&!props.room.members.length&&!props.room.visitors?.length)
</script>
<template>
<span class="room-icon" aria-hidden="true">
  <Face v-if="room.kind==='dm'" :who="room.id"/>
  <i v-else class="mark" :style="{'--h':hue}">
    <Hash v-if="room.kind==='channel'"/><NotebookPen v-else-if="alone"/>
    <template v-else>{{initial(room.name)}}</template>
  </i>
  <i v-if="tone==='warn'" class="alert"></i>
</span>
</template>
<style scoped>
.room-icon{--size:40px;position:relative;flex:none;display:block;width:var(--size);height:var(--size)}
.room-icon .face{width:100%;height:100%;display:block}
.mark{display:grid;place-items:center;width:100%;height:100%;border-radius:50%;font:600 calc(var(--size)*.42)/1 "Segoe UI","Microsoft JhengHei UI",sans-serif;background:hsl(var(--h) 62% 93%);color:hsl(var(--h) 42% 42%)}
.mark svg{width:48%;height:48%}
:root[data-theme=dark] .mark{background:hsl(var(--h) 24% 24%);color:hsl(var(--h) 58% 80%)}
.alert{position:absolute;right:-1px;bottom:-1px;width:11px;height:11px;border-radius:50%;background:#e08a26;border:2px solid var(--side)}
</style>
