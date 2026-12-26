<script setup>
import {ref,h} from 'vue'
import {Expand,Download,X} from 'lucide-vue-next'
const props=defineProps({figure:Object})
const modal=ref(null),frame=ref(null)
const colors=['a','b','c','d']
const Diagram=()=>h('svg',{xmlns:'http://www.w3.org/2000/svg',viewBox:'0 0 '+props.figure.width+' '+props.figure.height,
    role:'img','aria-label':props.figure.title,'stroke-linejoin':'round','stroke-linecap':'round',
    'font-family':'system-ui, Microsoft JhengHei, sans-serif'},
  [h('title',props.figure.title),h('desc',props.figure.description),
   ...props.figure.marks.map(m=>h(m.tag,m.attrs,m.text))])
function download(){
  const svg=frame.value.querySelector('svg').cloneNode(true)
  const styles=getComputedStyle(frame.value)
  for(const el of svg.querySelectorAll('[stroke],[fill]'))for(const prop of ['stroke','fill']){
    const key=el.getAttribute(prop)?.match(/^var\((--chart-[a-z]+)\)$/)?.[1]
    if(key)el.setAttribute(prop,styles.getPropertyValue(key).trim())
  }
  const {width,height,legend,title}=props.figure
  const ns='http://www.w3.org/2000/svg'
  const bg=document.createElementNS(ns,'rect')
  const extra=legend.length*25
  svg.setAttribute('viewBox',[-12,-50,width+24,height+66+extra].join(' '))
  svg.setAttribute('width',width+24);svg.setAttribute('height',height+66+extra)
  for(const [k,v] of Object.entries({width:width+24,height:height+66+extra,x:-12,y:-50,fill:styles.getPropertyValue('--chart-paper')}))bg.setAttribute(k,v)
  svg.prepend(bg)
  for(const [i,s] of [title,...legend].entries()){
    const t=document.createElementNS(ns,'text')
    t.setAttribute('x',8);t.setAttribute('y',i?height+i*25:-19)
    t.setAttribute('fill',styles.getPropertyValue('--chart-'+(i?colors[i-1]:'ink')))
    t.setAttribute('font-size',i?15:18);t.textContent=s;svg.append(t)
  }
  const b=new Blob([new XMLSerializer().serializeToString(svg)],{type:'image/svg+xml;charset=utf-8'})
  const a=document.createElement('a');a.href=URL.createObjectURL(b);a.download='AgentHub-'+props.figure.type+'.svg';a.click()
  setTimeout(()=>URL.revokeObjectURL(a.href),3000)
}
</script>
<template>
  <figure class="rh-figure">
    <figcaption><div><small>{{figure.kind}}</small><strong>{{figure.title}}</strong></div>
      <button aria-label="下載 SVG 圖片" title="下載 SVG 圖片" @click="download"><Download/></button>
      <button aria-label="放大檢視" title="放大檢視" @click="modal.showModal()"><Expand/></button>
    </figcaption>
    <div ref="frame" class="diagram" :style="{'--natural':figure.width+'px'}" @click="modal.showModal()"><Diagram/></div>
    <div v-if="figure.legend.length" class="legend"><span v-for="(name,i) in figure.legend" :key="i" :style="{'--series':'var(--chart-'+colors[i]+')'}">{{name}}</span></div>
    <dialog ref="modal" :aria-label="figure.title" @click.self="modal.close()">
      <figcaption><strong>{{figure.title}}</strong>
        <button aria-label="另存 SVG" @click="download"><Download/></button>
        <button aria-label="關閉插圖" @click="modal.close()"><X/></button>
      </figcaption>
      <div class="zoom" :style="{'--natural':figure.width+'px'}"><Diagram/></div>
      <div v-if="figure.legend.length" class="legend"><span v-for="(name,i) in figure.legend" :key="i" :style="{'--series':'var(--chart-'+colors[i]+')'}">{{name}}</span></div>
    </dialog>
  </figure>
</template>
<style>
.rh-figure{--chart-ink:#22324c;--chart-note:#526782;--chart-paper:#fff;--chart-a:#5149cf;--chart-b:#007a70;--chart-c:#b3460e;--chart-d:#a72e76;--chart-grid:#dce3ee;--chart-soft:#f3f5ff}
:root[data-theme=dark] .rh-figure{--chart-ink:#f0f2ff;--chart-note:#aabbd4;--chart-paper:#1c1f2a;--chart-a:#ada6ff;--chart-b:#5ad9c5;--chart-c:#ffad7d;--chart-d:#f68ec8;--chart-grid:#3d455a;--chart-soft:#292e42}
.rh-figure,.rh-figure dialog{margin:13px 0 12px;color:var(--chart-ink);padding:14px 16px;background:var(--chart-paper);border:1px solid var(--chart-grid);border-radius:14px;max-width:100%}
.rh-figure figcaption{display:flex;gap:4px;align-items:center;line-height:1.45;margin-bottom:9px}
.rh-figure figcaption>:first-child{flex:1;min-width:0}.rh-figure figcaption small{display:block;font-size:11px;color:var(--chart-b);font-weight:650;letter-spacing:.08em;margin:0 0 2px}
.rh-figure figcaption button{width:32px;height:32px;color:var(--chart-note);flex:none}
.rh-figure figcaption button:hover{background:var(--chart-soft)}
.rh-figure figcaption svg{width:17px;height:17px}
.rh-figure .diagram{width:570px;max-width:100%;cursor:zoom-in}
.rh-figure .diagram>svg,.rh-figure .zoom>svg{width:100%;height:auto;display:block;stroke-width:1.8}
.rh-figure .legend{display:flex;flex-wrap:wrap;gap:5px 18px;font-size:13px;margin-top:8px;justify-content:center}
.rh-figure .legend span:before{display:inline-block;vertical-align:middle;content:'';width:17px;height:3px;background:var(--series);border-radius:2px;margin-right:6px}
.rh-figure dialog{position:fixed;margin:auto;width:min(95vw,930px);max-height:92dvh;overflow:auto;box-shadow:0 14px 66px #0004}
.rh-figure dialog::backdrop{background:#080c1f99}
.rh-figure .zoom{overflow:auto;max-height:70dvh}.rh-figure .zoom>svg{min-width:var(--natural)}
@media(max-width:600px){
 .rh-figure{padding:10px 8px}.rh-figure figcaption{font-size:14px}.rh-figure figcaption button{width:29px}
 .rh-figure .diagram>svg text:not([textLength]){font-size:18px}
}
</style>
