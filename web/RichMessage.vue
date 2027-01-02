<script>
import {defineComponent,h,ref,computed} from 'vue'
import {Copy,Check} from 'lucide-vue-next'
import 'katex/dist/katex.min.css'
import {tokens,latex,safeLink} from './richText'
import {makeFigure} from './teachingFigure'
import FigureView from './FigureView.vue'
import './rich.css'

const CodeBlock=defineComponent({
  props:{code:String,lang:String},
  setup(props){
    const copied=ref(false),failed=ref(false)
    async function copy(){
      try{await navigator.clipboard.writeText(props.code);copied.value=true;failed.value=false;setTimeout(()=>copied.value=false,1700)}
      catch{failed.value=true}
    }
    return ()=>h('div',{class:'rh-code'},[
      h('div',{class:'rh-tools'},[h('span',props.lang||'Code'),
        h('button',{onClick:copy,type:'button'},[h(copied.value?Check:Copy),failed.value?'請手動複製':copied.value?'已複製':'複製'])]),
      h('pre',{tabindex:0},[h('code',props.code)])])
  }
})
const tags=new Set(['strong','em','s','ul','ol','li','blockquote','p','table','tbody','thead','th','tr','td','h1','h2','h3','h4','h5','h6','a'])
function format(text){
  const block=tokens(text)
  if(block===null)return [text]
  let total=0,math=0,figures=0
  function render(items){
    const list=[],stack=[{children:list}]
    for(const t of items){
      if(++total>5500)throw Error('message too large')
      const into=stack.at(-1).children
      if(t.hidden)continue
      if(t.type==='inline'){into.push(...render(t.children||[]));continue}
      if(t.nesting===1){
        const attrs={}
        let tag=tags.has(t.tag)?t.tag:'span'
        if(tag==='a'){
          const href=safeLink(t.attrGet('href'))
          if(href)Object.assign(attrs,{href,target:'_blank',rel:'noopener noreferrer nofollow',referrerpolicy:'no-referrer'})
          else tag='span'
        }
        if(tag==='ol'&&t.attrGet('start'))attrs.start=Number(t.attrGet('start'))
        if(tag==='td'||tag==='th'){
          const align=t.attrGet('style')?.match(/^text-align:(left|right|center)$/)
          if(align)attrs.style={textAlign:align[1]}
        }
        stack.push({tag,attrs,children:[]});continue
      }
      if(t.nesting===-1){
        const frame=stack.pop()
        const node=h(frame.tag,frame.attrs,frame.children)
        stack.at(-1).children.push(frame.tag==='table'?h('div',{class:'rh-table',tabindex:0},[node]):node)
        continue
      }
      if(t.type==='math'){
        const html=++math<=64?latex(t.content,t.meta.display):null
        into.push(html?h('span',{class:t.meta.display?'rh-display':'rh-inline',innerHTML:html}):h('code',t.meta.raw))
      }else if(t.type==='image'){
        const href=safeLink(t.attrGet('src')),label='圖片 · '+(t.content||'開啟連結')
        into.push(h(href?'a':'span',href?{href,target:'_blank',rel:'noopener noreferrer nofollow'}:{},label))
      }else if(t.type==='fence'||t.type==='code_block'){
        const lang=(t.info||'').trim().split(/\s/)[0].slice(0,32)
        const pic=lang==='hub-figure'&&++figures<=4?makeFigure(t.content):null
        if(pic)into.push(h(FigureView,{figure:pic}))
        else if(['math','latex','tex'].includes(lang)&&++math<=64){
          const html=latex(t.content.trim(),true)
          into.push(html?h('div',{class:'rh-display',innerHTML:html}):h(CodeBlock,{lang,code:t.content}))
        }else into.push(h(CodeBlock,{lang:lang==='hub-figure'?'圖形格式無法解析':lang,code:t.content}))
      }else if(t.type==='code_inline')into.push(h('code',t.content))
      else if(t.type==='softbreak'||t.type==='hardbreak')into.push(h('br'))
      else if(t.type==='hr')into.push(h('hr'))
      else into.push(t.content)
    }
    return list
  }
  try{return render(block)}catch{return [h('span',{class:'rh-raw'},text)]}
}
export default defineComponent({
  name:'RichMessage',props:{body:{type:String,required:true}},
  setup(props){const nodes=computed(()=>format(props.body));return ()=>h('div',{class:'rh-text'},nodes.value)}
})
</script>
