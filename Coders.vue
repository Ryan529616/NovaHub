<script setup>
import {RotateCw,ArrowUpRight} from 'lucide-vue-next'
import Face from './Face.vue'
import {coders,coderState} from './setup'
defineProps({programs:Object,busy:Boolean,only:String})
const emit=defineEmits(['login','check'])
</script>
<template>
  <div class="coders">
    <div v-for="(c,id) in coders" v-show="!only||only===id" :key="id" class="coder">
      <Face :who="id"/>
      <span><b>{{c.name}}</b><small :class="coderState(id,programs).tone">{{coderState(id,programs).text}}<template v-if="coderState(id,programs).tone!=='warn'">，{{c.plan}}</template></small></span>
      <button v-if="coderState(id,programs).action==='login'" type="button" class="flat" :disabled="busy" @click="emit('login',id)">登入</button>
      <a v-else-if="coderState(id,programs).action==='install'" class="flat" :href="c.site" target="_blank" rel="noreferrer">安裝說明<ArrowUpRight/></a>
    </div>
    <button type="button" class="flat check" :disabled="busy" @click="emit('check')"><RotateCw/>重新檢查</button>
  </div>
</template>
<style scoped>
.coder{display:flex;align-items:center;gap:12px;padding:9px 0}
.coder+.coder{border-top:1px solid var(--line)}
.coder .face{width:34px;height:34px;flex:none}
.coder>span{flex:1;min-width:0}
.coder b{display:block;font-size:14px;font-weight:600}
.coder small{display:block;font-size:13px;color:var(--muted);line-height:1.5}
.coder small.ok{color:var(--safe)}.coder small.warn{color:#b86a10}
.flat{display:inline-flex;align-items:center;gap:5px;flex:none;color:var(--blue);background:var(--light);font-size:13px;font-weight:550;padding:7px 12px;border-radius:9px;text-decoration:none}
.flat svg{width:15px;height:15px}
.check{margin-top:6px}
</style>
