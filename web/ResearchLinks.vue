<script setup>
defineProps({links:Array})
const valid=url=>{try{const u=new URL(url);return u.protocol==='https:'&&!u.username&&!u.password}catch{return false}}
</script>
<template>
  <details v-if="links?.length" class="citations evidence" :open="links.length===1">
    <summary>{{links.length}} 個來源</summary>
    <template v-for="(s,i) in links" :key="i"><a v-if="valid(s.url)" :href="s.url" target="_blank" rel="noopener noreferrer" referrerpolicy="no-referrer">[{{i+1}}] {{s.title}}</a></template>
  </details>
</template>
<style scoped>
.evidence{font-size:12px;margin-top:6px;overflow-wrap:anywhere}.evidence summary{cursor:pointer;color:var(--safe)}
.evidence a{display:block;color:var(--action);margin:6px 0;text-decoration:underline;text-underline-offset:2px}
</style>
