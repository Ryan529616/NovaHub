<script setup>
import {ref,onMounted,onUnmounted} from 'vue'
import {FileText,Download,X} from 'lucide-vue-next'
import {sizeLabel} from './files'
const p=defineProps({file:Object,fetchFile:Function})
const preview=p.file.mime.startsWith('image/'),url=ref(''),busy=ref(false),error=ref(false),open=ref(false),el=ref()
let observer,disposed=false
async function get(){
  if(url.value||busy.value)return
  busy.value=true;error.value=false
  try{
    const blob=await p.fetchFile(p.file.id)
    if(!disposed)url.value=URL.createObjectURL(blob)
  }catch{error.value=true}finally{busy.value=false}
}
async function save(){
  await get();if(!url.value||disposed)return
  const a=document.createElement('a')
  a.download=p.file.name;a.href=url.value;document.body.appendChild(a);a.click();a.remove()
}
onMounted(()=>{
  if(!preview)return
  observer=new IntersectionObserver(entries=>{if(entries.some(e=>e.isIntersecting)){observer.disconnect();get()}},{rootMargin:'180px'})
  observer.observe(el.value)
})
onUnmounted(()=>{disposed=true;observer?.disconnect();if(url.value)URL.revokeObjectURL(url.value)})
</script>
<template>
<div ref="el" class="shared">
  <button v-if="preview" class="pic" :title="'預覽 '+file.name" @click="url?open=true:get()">
    <img v-if="url" :src="url" :alt="file.name"><span v-else>{{error?'重新載入':'圖片載入中…'}}</span>
  </button>
  <template v-if="file.mime==='audio/wav'">
    <audio v-if="url" controls :src="url" style="max-width:100%;vertical-align:middle"></audio>
    <button v-else class="flat" @click="get" :disabled="busy">載入語音</button>
  </template>
  <button class="download" :disabled="busy" :title="'下載 '+file.name" @click="save"><FileText v-if="!preview"/><span>{{file.name}}</span><small>{{sizeLabel(file.size)}}</small><Download/></button>
  <small v-if="error">無法讀取附件</small>
  <small v-else-if="file.mime==='application/pdf'&&!file.chars">這份 PDF 沒有文字，Agent 讀不到內容，可以改貼截圖。</small>
  <Teleport to="body"><div v-if="open" class="veil lightbox" role="dialog" aria-label="圖片預覽" @click.self="open=false" @keydown.esc="open=false">
    <img :src="url" :alt="file.name"><button class="close-image" title="關閉預覽" @click="open=false"><X/></button>
    <button class="save-image" @click="save"><Download/>下載原圖</button>
  </div></Teleport>
</div>
</template>
<style scoped>
.shared{max-width:100%;border:1px solid var(--line);border-radius:13px;overflow:hidden;margin-top:6px;background:white}
.pic{display:flex;width:100%;background:#f6f7fb;cursor:zoom-in;min-height:90px;font-size:13px}
.pic img{display:block;max-width:100%;width:min(330px,55vw);max-height:220px;object-fit:contain}
.download{padding:9px 12px;display:flex;font-size:13px;max-width:100%;width:100%;color:#4940bf}
.download span{white-space:nowrap;overflow:hidden;text-overflow:ellipsis;min-width:0;max-width:220px}
.download small{white-space:nowrap;margin-left:auto}.download svg{width:16px;height:16px}.download:hover{background:var(--light)}
.shared>small{padding:0 10px 8px;max-width:290px}
.lightbox{flex-direction:column;gap:12px;background:#131626e8;z-index:50}
.lightbox img{max-width:96vw;max-height:80dvh;object-fit:contain}.lightbox button{color:white;background:#ffffff20;padding:10px}.close-image{position:absolute;top:10px;right:10px}
</style>
