<script setup>
import {english,tr} from './language'
import {ref,computed,watch,nextTick,onMounted,onUnmounted} from 'vue'
import {Paperclip,SendHorizontal,Smile,AtSign,Check,Users,GraduationCap,MessagesSquare,Split,LoaderCircle,Plus,X} from 'lucide-vue-next'
import {accept} from './files'
import VoiceInput from './VoiceInput.vue'
import FileTray from './FileTray.vue'
import Face from './Face.vue'
import {mentions} from './mentions'
const props=defineProps({
  label:{type:String,default:'訊息'}, limit:{type:Number,default:8000},
  placeholder:String,files:Array,notice:String,busy:Boolean,disabled:Boolean,textOnly:Boolean,voice:Boolean,
  members:{type:Array,default:()=>[]},mode:String,context:String,chatTools:Boolean,toolsActive:Boolean
})
const draft=defineModel({type:String,required:true})
const emit=defineEmits(['send','pick','paste','drop','remove','mode','voice'])
const input=ref(null),box=ref(null),picker=ref(null),panel=ref(''),active=ref(0),cursor=ref(0)
const emojis=Array.from('😀😂🥹😅😍🤔😎🥳😮😢😤😭👍👏🙏🙌💡🎉🔥💯✅👀✨🚀')
const fragment=computed(()=>draft.value.slice(0,cursor.value).match(/(?<![a-z0-9_.+@＠-])[@＠]([a-z-]*)$/i))
const available=computed(()=>{
  const selected=mentions(draft.value)
  return selected.has('all')?[]:props.members.filter(m=>!selected.has(m.id))
})
const choices=computed(()=>{
  const q=fragment.value?.[1].toLowerCase()||''
  const names=available.value.filter(m=>m.name.toLowerCase().startsWith(q))
  if('all'.startsWith(q)&&props.members.length>1&&available.value.length)
    names.push({id:'all',name:'@all',note:tr('提及全體','Mention everyone')})
  return names
})
function resize(){
  const el=input.value
  if(!el)return
  el.style.height='auto'
  el.style.height=Math.min(152,el.scrollHeight)+'px'
}
function focus(position){
  nextTick(()=>{
    const el=input.value
    if(!el)return
    const pos=typeof position==='number'?position:draft.value.length
    el.focus();el.setSelectionRange(pos,pos);cursor.value=pos;resize()
  })
}
defineExpose({focus})
function toggle(name){
  cursor.value=input.value.selectionStart
  panel.value=panel.value===name?'':name
  active.value=0
}
function insert(text,replace=0){
  const el=input.value,begin=el.selectionStart-replace,end=el.selectionEnd
  const value=draft.value.slice(0,begin)+text+draft.value.slice(end)
  if(value.length>props.limit)return
  draft.value=value;panel.value='';focus(begin+text.length)
}
function mention(m){
  let at=fragment.value?.[0].length||0
  const prefix=draft.value.slice(0,input.value.selectionStart-at)
  insert((prefix&&!/\s$/.test(prefix)?' ':'')+(m.id==='all'?'@all':'@'+m.name)+' ',at)
}
function changed(e){
  cursor.value=e.target.selectionStart
  active.value=0
  nextTick(()=>{panel.value=fragment.value&&choices.value.length?'mentions':''})
}
function keys(e){
  if(e.isComposing||e.keyCode===229)return
  if(e.key==='Escape'&&panel.value){panel.value='';e.preventDefault();e.stopPropagation();return}
  if(panel.value==='mentions'&&choices.value.length){
    const n=choices.value.length
    if(e.key==='ArrowUp'||e.key==='ArrowDown'){
      e.preventDefault();active.value=(active.value+(e.key==='ArrowUp'?-1:1)+n)%n;return
    }
    if((e.key==='Enter'||e.key==='Tab')&&!e.shiftKey){e.preventDefault();mention(choices.value[active.value]||choices.value[0]);return}
  }
  if(e.key==='Enter'&&!e.shiftKey&&!window.matchMedia('(pointer: coarse)').matches){
    e.preventDefault()
    submit()
  }
}
function submit(){
  if(!props.busy&&!props.disabled){panel.value='';emit('send')}
}
function outside(e){if(!box.value?.contains(e.target))panel.value=''}
watch(()=>props.context,()=>{panel.value='';cursor.value=0})
watch(draft,()=>nextTick(resize))
onMounted(()=>{resize();document.addEventListener('pointerdown',outside);window.addEventListener('resize',resize)})
onUnmounted(()=>{document.removeEventListener('pointerdown',outside);window.removeEventListener('resize',resize)})
</script>
<template>
<div ref="box" class="write-box" @paste="!textOnly&&emit('paste',$event)" @dragover.prevent @drop.prevent="!textOnly&&emit('drop',$event)" @keydown.esc="panel&&($event.stopPropagation(),panel='')">
  <slot/>
  <FileTray v-if="!textOnly" :items="files" @remove="emit('remove',$event)" :notice="notice"/>
  <div v-if="chatTools&&!textOnly" v-show="panel==='tools'||toolsActive||mode==='blind'" class="composer-extras">
    <button type="button" :disabled="busy" @click="panel='';picker.click()"><Paperclip/>{{tr('附件','Attach')}}</button>
    <slot name="tools" :expanded="panel==='tools'"/>
    <button v-if="mode&&members.length>1" type="button" :class="{selected:mode==='blind'}" :aria-expanded="panel==='mode'" @click="toggle('mode')">
      <Split v-if="mode==='blind'"/><MessagesSquare v-else/>{{mode==='blind'?tr('獨立回答','Independent'):tr('回答方式','Reply mode')}}
    </button>
  </div>
  <div class="write-row">
    <input v-if="!textOnly" hidden type="file" ref="picker" multiple :accept="accept" @change="emit('pick',$event)">
    <button v-if="chatTools&&!textOnly" type="button" class="tool extras-toggle" :disabled="busy" :aria-expanded="toolsActive||mode==='blind'?null:panel==='tools'"
        :title="toolsActive||mode==='blind'?tr('加入附件','Attach files'):tr('附件與更多操作','Attachments and options')" @click="toolsActive||mode==='blind'?picker.click():toggle('tools')">
      <Paperclip v-if="toolsActive||mode==='blind'"/><X v-else-if="panel==='tools'"/><Plus v-else/>
    </button>
    <button v-else-if="!textOnly" class="tool" :disabled="busy" :title="tr('加入附件或貼上圖片','Attach files or paste images')" @click="picker.click()"><Paperclip/></button>
    <VoiceInput v-if="!textOnly&&!chatTools" :audio="voice" :busy="busy" :room="context" @file="f=>emit('voice',f)" @text="t=>insert(t)"/>
    <slot v-if="!chatTools" name="tools"/>
    <div class="field" :class="{separate:mode==='blind'}">
      <textarea rows="1" ref="input" v-model="draft" :placeholder="placeholder" :aria-label="label" :maxlength="limit"
        @keydown="keys" @input="changed" @compositionend="changed" @click="panel=''" @keyup.left="panel=''" @keyup.right="panel=''"/>
      <button class="tool" v-if="members.length" :disabled="!available.length" :title="tr('提及成員','Mention')"
        :aria-expanded="panel==='mentions'" @mousedown.prevent @click="toggle('mentions')"><AtSign/></button>
      <button class="tool" :title="tr('表情符號','Emoji')" :aria-expanded="panel==='emoji'" @mousedown.prevent @click="toggle('emoji')"><Smile/></button>
    </div>
    <VoiceInput v-if="!textOnly&&chatTools" :audio="voice" :busy="busy" :room="context" @file="f=>emit('voice',f)" @text="t=>insert(t)"/>
    <button v-if="!chatTools&&mode&&members.length>1" class="tool" :title="tr('選擇回答方式','Reply mode')" :aria-expanded="panel==='mode'"
            :class="{selected:mode==='blind'}" @click="toggle('mode')"><Split v-if="mode==='blind'"/><MessagesSquare v-else/></button>
    <button class="submit" :disabled="disabled||busy" :title="english?'Send':'送出'+label" @click="submit"><LoaderCircle v-if="busy" class="spinner"/><SendHorizontal v-else/></button>
  </div>
  <div v-if="panel==='mentions'&&choices.length" class="popover people" :aria-label="tr('提及成員','Mention')">
    <button v-for="(m,i) in choices" :key="m.id" :class="{selected:active===i}" @mouseenter="active=i" @mousedown.prevent @click="mention(m)">
      <Users v-if="m.id==='all'"/><GraduationCap v-else-if="m.id==='codex'"/><Face v-else :who="m.id"/>
      {{m.name}}<small v-if="m.note">{{m.note}}</small>
    </button>
  </div>
  <div v-else-if="panel==='emoji'" class="popover emoji" :aria-label="tr('表情符號','Emoji')">
    <button v-for="emoji in emojis" :key="emoji" :title="tr('插入 ','Insert ')+emoji" @mousedown.prevent @click="insert(emoji)">{{emoji}}</button>
  </div>
  <div v-else-if="panel==='mode'" class="popover responses">
    <button v-for="m in ['group','blind']" :key="m" :class="{selected:mode===m}" @click="emit('mode',m);panel=''">
      <MessagesSquare v-if="m==='group'"/><Split v-else/>
      <span>{{m==='group'?tr('群聊','Group'):tr('獨立回答','Independent')}}<small>{{m==='group'?tr('只傳給 @ 到的 Agent','Ask the agents you mention'):tr('分開問，由你揭曉','Reveal separate answers together')}}</small></span>
      <Check v-if="mode===m"/>
    </button>
  </div>
</div>
</template>
<style scoped>
.write-box{width:100%;max-width:var(--max);margin:auto;position:relative;min-width:0}
.composer-extras{display:flex;flex-wrap:wrap;gap:5px;align-items:center;padding:0 0 8px 3px}
.composer-extras>button,.composer-extras :deep(.turn-tools.compact .opener){display:inline-flex;align-items:center;gap:6px;font-size:13px;padding:7px 11px;font-weight:550;background:var(--input);border-radius:14px;height:35px;width:auto;margin:0;color:var(--ink)}
.composer-extras>button:hover,.composer-extras>button.selected,.composer-extras :deep(.opener.picked){background:var(--desk-tint);color:var(--desk-ink)}
.composer-extras svg,.composer-extras :deep(.opener svg){width:17px;height:17px}
.composer-extras :deep(.turn-tools.compact){margin:0}
@media(max-width:440px){.composer-extras>button,.composer-extras :deep(.turn-tools.compact .opener){padding-inline:8px;gap:4px;font-size:12px}}
.write-row,.field{display:flex;align-items:flex-end;gap:6px;min-width:0}
.field{border-radius:22px;flex:1;background:var(--input);border:1px solid var(--line);padding:3px 6px 3px 15px;gap:0}
.field:focus-within{border-color:var(--focus);box-shadow:0 0 0 3px var(--halo)}
.field.separate{border-color:var(--focus)}
.field textarea{min-width:0;flex:1;min-height:38px;max-height:152px;padding:7px 4px 7px 0;font-size:16px;line-height:24px;scrollbar-width:thin}
.tool,.submit{flex:none;width:39px;height:39px;border-radius:50%;color:var(--muted);margin-bottom:3px}
.tool svg,.submit svg{width:21px;height:21px}
.field .tool{width:34px;height:38px;margin:0}
.tool:hover,.tool[aria-expanded=true],.selected{background:var(--light);color:var(--blue)}
.submit{width:43px;height:43px;margin:0 0 1px 2px;background:var(--action);color:white}
.submit:not(:disabled):hover{filter:brightness(1.12)}
.submit:disabled{background:var(--input);opacity:1;color:var(--faint)}
.popover{position:absolute;z-index:4;bottom:calc(100% + 10px);right:44px;background:var(--paper);box-shadow:0 6px 28px #14163420;border:1px solid var(--line);padding:6px;border-radius:15px;min-width:min(220px,100%);max-width:100%;max-height:40dvh;overflow:auto}
.popover button{padding:9px;justify-content:flex-start;font-weight:550;font-size:14px;display:flex;width:100%;text-align:left;gap:10px}
.popover button:hover{background:var(--hover)}.popover small{margin-left:auto}
.popover :deep(.face){width:26px;height:26px}.responses span{margin-right:auto}
.emoji{display:grid;grid-template-columns:repeat(6,1fr);width:min(264px,100% - 32px)}
.emoji button{font-size:22px;padding:6px 0;justify-content:center}
.spinner{animation:turn 1.2s linear infinite}@keyframes turn{to{transform:rotate(360deg)}}
@media(max-width:550px){.write-row{gap:2px}.field{padding-left:12px;padding-right:4px}.field .tool{width:31px}.tool{width:34px}.submit{width:38px;height:38px;margin:0 0 4px 2px}.popover{right:12px}}
</style>
