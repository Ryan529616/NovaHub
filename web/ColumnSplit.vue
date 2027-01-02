<script setup>
import {onUnmounted,ref} from 'vue'
// A window splitter: it follows the pointer from the first pixel, Esc puts it back, a double click resets it.
const p=defineProps({side:{type:String,required:true},width:Number,range:Array,closed:Boolean,label:String})
const emit=defineEmits(['size','keep','cancel','reset'])
const held=ref(false)
let drag=null,frame=0
const at=x=>drag.from+(p.side==='details'?drag.x-x:x-drag.x)
function down(e){
  if(e.button!==0||drag)return
  drag={id:e.pointerId,x:e.clientX,last:e.clientX,from:p.closed?0:p.width,el:e.currentTarget,moved:false}
  window.addEventListener('pointermove',move)
  window.addEventListener('pointerup',up)
  window.addEventListener('pointercancel',up)
  window.addEventListener('keydown',keys,true)
}
function move(e){
  if(!drag||e.pointerId!==drag.id)return
  if(!drag.moved){
    if(Math.abs(e.clientX-drag.x)<3)return
    drag.moved=held.value=true
    try{drag.el.setPointerCapture(drag.id)}catch{}
    document.documentElement.classList.add('col-dragging')
  }
  drag.last=e.clientX
  frame||=requestAnimationFrame(()=>{frame=0;if(drag)emit('size',at(drag.last))})
}
function finish(){
  cancelAnimationFrame(frame);frame=0
  window.removeEventListener('pointermove',move)
  window.removeEventListener('pointerup',up)
  window.removeEventListener('pointercancel',up)
  window.removeEventListener('keydown',keys,true)
  document.documentElement.classList.remove('col-dragging')
  held.value=false;drag=null
}
function up(e){
  if(!drag||e.pointerId!==drag.id)return
  const moved=drag.moved,width=at(e.type==='pointercancel'?drag.last:e.clientX)
  finish()
  if(moved)emit('keep',width)
}
function keys(e){
  if(e.key!=='Escape'||!drag)return
  e.preventDefault();e.stopPropagation()
  finish();emit('cancel')
}
function step(e){
  const way={ArrowLeft:-1,ArrowRight:1}[e.key]
  const to=e.key==='Home'?p.range[0]:e.key==='End'?p.range[1]:way?p.width+way*(p.side==='details'?-1:1)*(e.shiftKey?48:12):null
  if(to===null||p.closed||e.target!==e.currentTarget)return
  e.preventDefault();emit('keep',Math.max(to,p.range[0]))
}
onUnmounted(()=>{if(drag)finish()})
</script>
<template>
  <div class="col-split" :class="[side,{held,folded:closed}]" role="separator" aria-orientation="vertical" tabindex="0" :aria-label="label"
    :aria-valuenow="closed?0:width" :aria-valuemin="range[0]" :aria-valuemax="range[1]"
    @pointerdown="down" @keydown="step" @dblclick.self="emit('reset')"><slot/></div>
</template>
