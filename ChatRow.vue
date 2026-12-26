<script setup>
import {Pin,VolumeX} from 'lucide-vue-next'
import RoomIcon from './RoomIcon.vue'
defineProps({room:Object,line:Object,chosen:Boolean,pinned:Boolean,muted:Boolean,tone:String})
</script>
<template>
<button class="chat-row" :class="{chosen,unread:room.unread}" :aria-current="chosen?'true':undefined">
  <RoomIcon :room="room" :tone="tone"/>
  <span class="lines">
    <span class="top"><strong class="crop">{{room.name}}</strong><VolumeX v-if="muted" aria-label="已靜音"/><Pin v-if="pinned" aria-label="已置頂"/><time v-if="line.time">{{line.time}}</time></span>
    <span class="sub"><small class="crop" :class="line.tone">{{line.text}}</small><b v-if="room.unread" :class="{quiet:muted}">{{room.unread>99?'99+':room.unread}}</b></span>
  </span>
</button>
</template>
<style scoped>
.chat-row{display:flex;justify-content:flex-start;align-items:center;gap:11px;width:100%;min-width:0;padding:8px 10px;text-align:left;border-radius:12px}
.chat-row:hover{background:var(--hover)}
.chat-row.chosen{background:var(--light)}
.lines{flex:1;min-width:0;display:grid;gap:2px}
.top,.sub{display:flex;align-items:center;gap:6px;min-width:0}
strong{flex:1;font-size:14.5px;font-weight:600;line-height:20px;color:var(--ink)}
.unread strong{font-weight:700}
.top svg{width:13px;height:13px;color:var(--faint)}
time{flex:none;font-size:11.5px;line-height:20px;color:var(--muted);font-variant-numeric:tabular-nums}
small,.chosen small{flex:1;font-size:12.5px;line-height:18px;color:var(--muted)}
small.bad{color:var(--alert);font-weight:600}small.wait{color:var(--blue)}small.off{color:var(--warning)}
b{flex:none;min-width:18px;padding:0 5px;border-radius:9px;background:var(--action);color:#fff;font:600 11px/18px "Segoe UI",sans-serif;text-align:center}
b.quiet{background:var(--faint)}
</style>
