<script setup>
defineProps({message:Object})
const time=t=>new Date(t).toLocaleTimeString('zh-TW',{hour:'2-digit',minute:'2-digit',hour12:false})
</script>
<template>
  <details v-if="message.readBy?.length" class="readers">
    <summary>已讀 {{message.readBy.length}}</summary>
    <div v-for="r in message.readBy" :key="r.name">{{r.name}} {{time(r.at)}}</div>
  </details>
</template>
<style scoped>
.readers{color:var(--muted);font-size:12px;margin:3px 4px 0;text-align:right;overflow-wrap:anywhere}
summary{cursor:pointer;list-style:none}summary::-webkit-details-marker{display:none}.readers div{margin-top:4px}
</style>
