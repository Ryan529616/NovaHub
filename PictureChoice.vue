<script setup>
import {computed,ref} from 'vue'
import Face from './Face.vue'
import {faces,official,square} from './faces'
const props=defineProps({who:String,name:String,act:Function,busy:Boolean,looks:Array})
const emit=defineEmits(['changed'])
const input=ref(null),wrong=ref('')
const own=computed(()=>!!faces.pictures[props.who]?.own)
async function save(choice){wrong.value='';if(await props.act({op:'picture',who:props.who,...choice}))emit('changed')}
async function choose(e){
  const file=e.target.files[0];e.target.value='';wrong.value=''
  if(!file)return
  try{await save({data:await square(file)})}catch(x){wrong.value=x.message}
}
</script>
<template>
<div class="picture-choice">
  <Face :who="who"/>
  <button type="button" class="flat" :disabled="busy" :aria-label="'更換 '+name+' 的頭像'" @click="input.click()">更換頭像</button>
  <button v-if="own" type="button" class="flat plain" :disabled="busy" @click="save({data:null})">{{official.includes(who)?'恢復官方頭像':'恢復原本的頭像'}}</button>
  <input ref="input" type="file" accept="image/png,image/jpeg,image/webp" style="display:none" @change="choose">
  <div v-if="looks?.length" class="looks" role="group" :aria-label="name+' 的官方造型'">
    <button v-for="l in looks" :key="l.id" type="button" :disabled="busy" :title="l.title" :aria-label="'改用 '+l.title" @click="save({look:l.id})"><img :src="'/face/dot/'+l.id" alt=""></button>
  </div>
  <small v-if="wrong" role="alert">{{wrong}}</small>
</div>
</template>
<style scoped>
.picture-choice{display:flex;align-items:center;flex-wrap:wrap;gap:8px;margin:14px 0 4px}
.picture-choice .face{width:48px;height:48px;margin-right:4px}
.picture-choice .flat{color:var(--blue);background:var(--light);font-weight:550;padding:8px 13px}
.picture-choice .plain{color:var(--muted);background:none}
.looks{flex-basis:100%;display:grid;grid-template-columns:repeat(8,minmax(0,1fr));gap:2px;margin-left:-5px}
.looks button{padding:4px;border-radius:12px}.looks button:hover{background:var(--hover)}
.looks img{display:block;width:100%;max-width:40px}
.picture-choice small{flex-basis:100%;color:#b5402b}
</style>
