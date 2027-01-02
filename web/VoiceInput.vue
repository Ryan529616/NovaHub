<script setup>
import {ref,onBeforeUnmount,watch} from 'vue'
import {Mic,Square} from 'lucide-vue-next'
const props=defineProps({audio:Boolean,busy:Boolean,room:String})
const emit=defineEmits(['file','text'])
const open=ref(false),active=ref(''),notice=ref('')
let stream,rec,speech,timer,generation=0,opening=false
const Recognition=window.SpeechRecognition||window.webkitSpeechRecognition
function release(){
  clearTimeout(timer)
  if(rec?.state==='recording')rec.stop()
  stream?.getTracks().forEach(t=>t.stop())
  speech?.stop()
  stream=rec=speech=null
}
function cancel(){
  generation++;opening=false
  release();active.value='';open.value=false;notice.value=''
}
function stop(){
  // A pending browser permission request cannot be aborted. Invalidate its
  // generation so a later grant releases the tracks without starting capture.
  if(opening){cancel();return}
  release()
}
watch(()=>props.room,cancel)
onBeforeUnmount(cancel)
async function wav(blob){
  const ctx=new AudioContext()
  try{
    const clip=await ctx.decodeAudioData(await blob.arrayBuffer())
    const offline=new OfflineAudioContext(1,Math.min(Math.ceil(clip.duration*16000),1920000),16000)
    const src=offline.createBufferSource()
    src.buffer=clip;src.connect(offline.destination);src.start()
    const samples=(await offline.startRendering()).getChannelData(0)
    const view=new DataView(new ArrayBuffer(44+samples.length*2))
    function label(pos,s){[...s].forEach((c,i)=>view.setUint8(pos+i,c.charCodeAt(0)))}
    label(0,'RIFF');label(8,'WAVEfmt ');label(36,'data')
    for(const [i,v] of [[4,view.byteLength-8],[16,16],[24,16000],[28,32000],[40,view.byteLength-44]])view.setUint32(i,v,true)
    for(const [i,v] of [[20,1],[22,1],[32,2],[34,16]])view.setUint16(i,v,true)
    samples.forEach((s,i)=>view.setInt16(44+i*2,Math.max(-1,Math.min(1,s))*32767,true))
    return new File([view.buffer],'語音-'+Date.now()+'.wav',{type:'audio/wav'})
  }finally{await ctx.close()}
}
async function record(){
  const n=++generation;notice.value='';active.value='正在開啟麥克風'
  opening=true
  timer=setTimeout(()=>{
    if(n!==generation||!opening)return
    cancel();open.value=true;notice.value='沒有收到麥克風聲音，請檢查權限後再試。'
  },20000)
  try{
    const tracks=await navigator.mediaDevices.getUserMedia({audio:true})
    if(n!==generation){tracks.getTracks().forEach(t=>t.stop());return}
    clearTimeout(timer);opening=false
    stream=tracks;rec=new MediaRecorder(stream);const chunks=[]
    rec.ondataavailable=e=>chunks.push(e.data)
    rec.onstop=async()=>{
      tracks.getTracks().forEach(t=>t.stop())
      if(n!==generation)return
      active.value='處理錄音中'
      try{const file=await wav(new Blob(chunks));if(n===generation){emit('file',file);open.value=false}}
      catch{if(n===generation)notice.value='無法讀取錄音，請重新錄製'}
      finally{if(n===generation)active.value=''}
    }
    rec.start();active.value='錄音中，最長 2 分鐘';timer=setTimeout(stop,120000)
  }catch{
    if(n!==generation)return
    opening=false;release();active.value='';notice.value='請允許麥克風，並使用支援錄音的瀏覽器'
  }
}
function dictate(){
  const n=++generation
  try{
    speech=new Recognition();speech.lang='zh-TW'
    speech.onresult=e=>{if(n===generation){emit('text',e.results[0][0].transcript);open.value=false}}
    speech.onerror=()=>{if(n===generation)notice.value='聽寫無法使用，請檢查瀏覽器和麥克風權限'}
    speech.onend=()=>{if(n===generation){active.value='';speech=null}}
    speech.start();active.value='聽寫中'
  }catch{active.value='';notice.value='此瀏覽器不支援語音輸入'}
}
</script>
<template>
<button type="button" class="tool voice-mic" title="語音" :disabled="busy" @click="open?cancel():open=true"><Mic/></button>
<div v-if="open" class="voice">
  <template v-if="!active"><button v-if="audio" @click="record">錄語音訊息</button>
  <button v-if="Recognition" @click="dictate">聽寫成文字</button>
  <small>{{Recognition?'聽寫會用到瀏覽器的雲端服務。':'這個瀏覽器不支援聽寫。'}}</small></template>
  <button v-else @click="stop"><Square/> 停止（{{active}}）</button>
  <small v-if="notice">{{notice}}</small><button @click="cancel">取消</button>
</div>
</template>
<style scoped>
.voice-mic{display:inline-flex;align-items:center;justify-content:center;min-width:31px;height:42px;flex-shrink:0;color:var(--muted);padding:4px;border-radius:10px}
.voice-mic:hover{background:var(--hover)}
.voice-mic svg{width:19px;height:19px}
.voice{position:absolute;bottom:100%;left:0;padding:6px;width:min(250px,94%);z-index:9;background:var(--paper);border:1px solid var(--line);border-radius:14px;display:grid;gap:2px;box-shadow:0 8px 25px #1112}
.voice button{display:flex;align-items:center;justify-content:flex-start;gap:8px;padding:8px 10px;font-size:14px;border-radius:9px;color:var(--ink)}.voice button:hover{background:var(--hover)}.voice small{padding:2px 10px 5px;color:var(--muted)}
</style>