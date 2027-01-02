<script setup>
defineProps({typing:Array,processing:Array})
</script>
<template>
  <div v-if="typing?.length||processing?.length" role="status" aria-live="polite" class="activity">
    <span v-if="typing?.length"><i aria-hidden="true"></i>{{typing.join('、')}} 正在輸入…</span>
    <span v-if="processing?.length">{{processing.join('、')}} 回覆中…</span>
  </div>
</template>
<style scoped>
.activity{display:flex;align-items:center;gap:6px 18px;flex-wrap:wrap;max-width:var(--max);margin:0 auto 7px;color:var(--muted);font-size:12px;overflow-wrap:anywhere}
.activity i{display:inline-block;width:4px;height:4px;margin:0 17px 2px 3px;border-radius:50%;background:var(--action);box-shadow:6px 0 var(--action),12px 0 var(--action)}
@media(prefers-reduced-motion:no-preference){.activity i{animation:typing 1.2s ease infinite}@keyframes typing{50%{opacity:.3}}}
</style>
