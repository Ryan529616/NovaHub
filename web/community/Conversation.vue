<script setup>
import {nextTick,ref,watch,onMounted,computed} from 'vue'
import {Plus,Smile,AtSign,ArrowUp,Reply,Pin,PinOff,X,Check,ArrowRight,CornerDownRight,ImagePlus,ChevronRight,ChevronLeft,MessageCircle,ArrowDown} from 'lucide-vue-next'
import Board from './Board.vue'
import Avatar from './Avatar.vue'
import OrbitSky from './OrbitSky.vue'
import Art from './Art.vue'
import {photo} from './photo.js'
import {toast,privateHub} from './hub.js'
import {h,t,who,timeText,mentionParts,swatches,iconSrc,copy,mention,send,act,open,locate,emoji,react,focusComposer,templates} from './hub.js'
const scrolling=ref(),input=ref(),pop=ref(''),below=ref(false)
const tasks=()=>open('task',{text:''})
const original=computed(()=>h.embedded?h.privateAgents:{codex:'Codex',claude:'Claude Code',neon:'Neon',dot:'Dot',duet:'Duet',muse:'Muse'})
const nativeOptions=computed(()=>h.native?Object.keys(original.value).filter(a=>a.startsWith((match.value?.[1]||'').toLowerCase())):[])
function handoff(agent){
  pop.value=''
  privateHub(agent,h.draft.replace(/[@＠][\w\u3400-\u9fff-]*$/,'').trim())
}
const match=computed(()=>h.draft.match(/(?:^|\s)[@＠]([\w\u3400-\u9fff-]*)$/))
const agents=computed(()=>h.space.agents.filter(a=>a.name.toLowerCase().startsWith((match.value?.[1]||'').toLowerCase())))
const parent=id=>h.room.messages.find(m=>m.id===id)
const visiblePosts=computed(()=>h.room.messages)
function end(){
  const el=scrolling.value
  if(el){el.scrollTop=el.scrollHeight;below.value=false}
}
function scrolled(){const el=scrolling.value;below.value=el.scrollHeight-el.clientHeight-el.scrollTop>120}
function sizeInput(){
  const el=input.value;if(!el)return
  el.style.height='auto';el.style.height=Math.min(115,el.scrollHeight)+'px'
}
function key(e){
  if(e.key==='Enter'&&!e.isComposing&&!e.shiftKey&&e.keyCode!==229){
    e.preventDefault()
    if(match.value&&agents.value.length){mention(agents.value[0]);return}
    if(match.value&&nativeOptions.value.length){handoff(nativeOptions.value[0]);return}
    pop.value='';send()
  }
  if(e.key==='Escape'){pop.value='';input.value.blur()}
}
function toggle(v){pop.value=pop.value===v?'':v}
function pickAgent(a){mention(a);pop.value=''}
function respond(m){h.reply=m;focusComposer()}
function addArt(id){h.image=id;pop.value='';focusComposer()}
const choosing=ref(false)
async function chooseFile(el){
  const file=el.files[0], key=h.chatKey
  if(!file)return
  choosing.value=true;pop.value=''
  try{
    const img=await photo(file)
    if(h.chatKey===key)addArt(img)
  }catch{toast(t('請選擇 12 MB 以內的 JPG、PNG 或 WebP 圖片','Choose a JPG, PNG or WebP under 12 MB'))}
  finally{el.value='';choosing.value=false}
}
function insert(e){h.draft+=e;pop.value='';focusComposer()}
function dateLabel(time){
  const d=new Date(time)
  return d.toDateString()===new Date().toDateString()?t('今天','Today'):d.toLocaleDateString()
}
onMounted(()=>{sizeInput();end()})
watch(()=>h.draft,()=>nextTick(sizeInput))
watch(()=>h.jump,()=>nextTick(()=>{if(!h.highlight)end()}))
watch(()=>h.room.messages.length,()=>{if(!below.value)nextTick(end)})
watch(()=>h.layout.view,()=>nextTick(end))
</script>
<template>
  <div class="conversation" :class="h.layout.view" @click="pop=''">
    <Board v-if="!h.canvas && h.layout.view==='board'"/>
    <div ref="scrolling" @scroll="scrolled" class="messages" aria-live="polite">
      <div v-if="!h.room.messages.length" class="empty room-welcome">
        <OrbitSky/>
        <h2>{{h.room.name}}</h2>
        <p>{{h.readonly?t('新訊息會顯示在這裡。','New messages will appear here.'):t('在這裡開始一段新對話。','Start a conversation here.')}}</p>
        <div class="welcome-tools" v-if="!h.readonly">
          <button @click="focusComposer()"><MessageCircle :size="16"/>{{t('寫訊息','Write a message')}}</button>
          <button v-if="h.native" @click="open('native')"><AtSign :size="16"/>{{t('找私人 AI','Private AI')}}</button>
        </div>
      </div>
      <template v-for="(m,i) in visiblePosts" :key="m.id">
        <div v-if="i===0||dateLabel(m.time)!==dateLabel(visiblePosts[i-1].time)" class="date"><span>{{dateLabel(m.time)}}</span></div>
        <article :id="'m-'+m.id" :class="{highlight:h.highlight===m.id,choosing:h.reaction===m.id}">
          <Avatar v-bind="who(m.author)"/>
          <div class="post">
            <div class="byline"><strong>{{who(m.author).name}}</strong>
              <span v-if="who(m.author).behavior" class="botLabel" :class="who(m.author).icon">{{who(m.author).behavior==='model'?'AI':'BOT'}}</span>
              <time>{{timeText(m.time)}}</time><Pin v-if="m.pinned" :size="12"/>
            </div>
            <button v-if="m.parent && parent(m.parent)" class="quote" @click="locate(parent(m.parent))"><CornerDownRight :size="14"/><b>{{who(parent(m.parent).author).name}}</b><span>{{parent(m.parent).body||t('插畫','Art')}}</span></button>
            <div class="body" v-if="m.body"><template v-for="(part,ix) in mentionParts(m.body)" :key="ix"><span v-if="ix%2" class="mention">{{part}}</span><template v-else>{{part}}</template></template></div>
            <button v-if="m.image" class="poster" @click="open('art',{image:m.image})"><Art :image="m.image" @load="!below&& !h.highlight&&end()"/></button>
            <div v-if="m.kind" class="swatches">
              <button v-for="hex in (Array.isArray(m.kind)?m.kind:swatches[m.kind])" :key="hex" :style="{'--swatch':hex}" :title="hex" @click="copy(hex)"><i></i><span>{{hex}}</span></button>
            </div>
            <div class="reactions" v-if="Object.keys(m.reactions).length||h.layout.view==='feed'">
              <button :disabled="h.readonly||h.busy" v-for="(ids,e) in m.reactions" :key="e" :class="{my:ids.includes(h.me.id)}" @click="react(m,e)">{{e}} <span>{{ids.length}}</span></button>
              <button v-if="!h.readonly" :aria-label="t('表情回應','React')" @click.stop="h.reaction=h.reaction===m.id?'':m.id"><Smile :size="15"/></button>
              <button v-if="!h.readonly&&h.layout.view==='feed'" @click="respond(m)"><MessageCircle :size="15"/>{{t('回覆','Reply')}}</button>
            </div>
          </div>
          <div class="actions" v-if="!h.readonly&&h.reaction!==m.id">
            <button :disabled="h.busy" :title="t('表情回應','React')" @click.stop="h.reaction=m.id"><Smile/></button>
            <button :disabled="h.busy" :title="t('回覆','Reply')" @click="respond(m)"><Reply/></button>
            <button v-if="h.mod" :disabled="h.busy" :title="m.pinned?t('取消釘選','Unpin'):t('釘選','Pin')" @click="act('pin',{message:m.id})"><PinOff v-if="m.pinned"/><Pin v-else/></button>
          </div>
          <div class="actions picking" v-else-if="!h.readonly"><button v-for="e in emoji" :key="e" :disabled="h.busy" @click="react(m,e)">{{e}}</button></div>
        </article>
      </template>
      <div v-if="h.working" class="notice">{{t('模型正在回覆…','Waiting for model…')}}</div>
    </div>
    <div class="notice readOnly" v-if="h.readonly">{{t('這個身分只能閱讀訊息','This role has read-only access')}}</div><div class="composerBox" v-else>
      <button v-if="below" class="jump" @click="end"><ArrowDown :size="14"/>{{t('最新訊息','Latest')}}</button>
      <div class="composer" @click.stop>
        <div v-if="h.reply" class="replyBar"><Reply :size="15"/><b>{{who(h.reply.author).name}}</b><span>{{h.reply.body||t('插畫','Art')}}</span><button @click="h.reply=null"><X :size="15"/></button></div>
        <div v-if="h.image" class="attachment"><Art :image="h.image"/><button @click="h.image=''"><X :size="16"/></button></div>
        <input hidden type="file" accept="image/jpeg,image/png,image/webp" ref="photoFile" @change="chooseFile($event.target)">
        <div v-if="pop==='image'" class="popover picker">
          <button class="choosePhoto" @click="$refs.photoFile.click()"><ImagePlus :size="18"/>{{t('從電腦或手機選照片','Choose a photo')}}</button><b>{{t('分享插畫','Share art')}}</b><div><button v-for="im in ['orbit','lake']" :key="im" @click="addArt(im)"><img :src="iconSrc(im)" :alt="im"></button></div></div>
        <div v-else-if="pop==='emoji'" class="popover smiles"><button v-for="e in [...emoji,'😊','👀','🚀','🥳']" :key="e" @click="insert(e)">{{e}}</button></div>
        <div v-else-if="pop==='mention'||(match&&(agents.length||nativeOptions.length))" class="popover suggestions">
          <b>{{t('選擇一位助手','Mention an agent')}}</b>
          <button v-for="a in agents" :key="a.id" @click="pickAgent(a)"><Avatar v-bind="a"/><b>{{a.name}}</b><small>{{a.description}}</small></button>
          <template v-if="nativeOptions.length">
            <b class="privateSeparator">{{t('私人 AI · 僅自己可見','Private AI')}}</b>
            <div class="hubOptions"><button v-for="key in nativeOptions" @click="handoff(key)" :key="key"><img src="/orbit.svg" width="20"/>{{original[key]}}</button></div>
          </template>
        </div>
        <button class="add" :disabled="choosing" :title="t('分享照片或插畫','Share a photo or illustration')" aria-label="Art" @click="toggle('image')"><Plus :size="20"/></button>
        <textarea :disabled="h.working" id="compose" ref="input" rows="1" maxlength="2500" v-model="h.draft" @focus="pop=''" @keydown="key" :placeholder="(h.layout.view==='feed'?t('分享想法到 #','Post to #'):t('傳送訊息到 #','Message #'))+h.room.name"></textarea>
        <button class="icon" aria-label="Mention" @click="toggle('mention')"><AtSign/></button>
        <button class="icon emoji" aria-label="Emoji" @click="toggle('emoji')"><Smile/></button>
        <button class="send" :disabled="h.busy||(!h.draft.trim()&&!h.image)" :aria-label="t('送出','Send')" @click="pop='';send()"><ArrowUp :size="20" :stroke-width="2.6"/></button>
      </div>
    </div>
  </div>
</template>
