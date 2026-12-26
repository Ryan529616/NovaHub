import MarkdownIt from 'markdown-it'
import katex from 'katex'

// Parse into tokens. The browser never receives HTML, styles or SVG supplied by a sender.
const md = new MarkdownIt({html:false,linkify:true,breaks:true,maxNesting:24,typographer:false})
const maths = [['\\(','\\)'],['\\[','\\]'],['$$','$$'],['$','$']]
const blockTag = /^\\begin\{(align\*?|aligned|gather\*?|equation\*?|cases|matrix|pmatrix|bmatrix)\}/
function delim(src,pos) {
  const ch=src[pos]
  if(ch!=='$' && ch!=='\\')return
  const simple=maths.find(([start])=>src.startsWith(start,pos))
  if(simple)return simple
  const tag=src.slice(pos,pos+35).match(blockTag)
  if(tag)return [tag[0],'\\end{'+tag[1]+'}',true]
}
function endOf(src,close,start,limit){
  for(let i=start;i<limit;i++){
    if(src.startsWith(close,i))return i
    if(src[i]==='\\')i++
  }
  return -1
}
function formula(tok,raw,open,close,env) {
  tok.content=env?raw:raw.slice(open.length,-close.length).trim()
  tok.meta={raw,display:open!=='$' && open!=='\\('}
}
md.inline.ruler.before('escape','math',(s,silent)=>{
  const i=s.pos,d=delim(s.src,i)
  if(!d)return false
  const [a,b,env]=d, start=i+a.length
  if(a==='$' && /\s/.test(s.src[start]))return false
  const j=endOf(s.src,b,start,Math.min(s.posMax,start+3001))
  if(j<=start || j+b.length>s.posMax || s.src.slice(start,j).includes('`'))return false
  if(a==='$' && (/\s/.test(s.src[j-1]) || /\d/.test(s.src[j+1]||'') || s.src.slice(start,j).includes('\n')))return false
  if(!silent)formula(s.push('math','',0),s.src.slice(i,j+b.length),a,b,env)
  s.pos=j+b.length
  return true
})
md.block.ruler.before('fence','math_block',(s,first,last,silent)=>{
  const i=s.bMarks[first]+s.tShift[first],d=delim(s.src,i)
  if(!d || d[0]==='$' || d[0]==='\\(' || s.sCount[first]-s.blkIndent>=4)return false
  const [a,b,env]=d
  const j=endOf(s.src,b,i+a.length,Math.min(s.eMarks[last-1],i+3001))
  if(j<0)return false
  let line=first
  while(line<last && s.eMarks[line]<j+b.length)line++
  if(line>=last || s.src.slice(j+b.length,s.eMarks[line]).trim())return false
  if(silent)return true
  const t=s.push('math','',0)
  formula(t,s.src.slice(i,j+b.length),a,b,env)
  t.map=[first,line+1];s.line=line+1
  return true
},{alt:['paragraph','reference','blockquote','list']})

export function safeLink(s) {
  if(typeof s!=='string' || !/^https?:\/\//i.test(s))return null
  try{const u=new URL(s);return u.username||u.password?null:u.href}catch{return null}
}
export function latex(expr,display) {
  if(!expr || expr.length>3000 || /\\(?:html\w*|href|url|includegraphics|class|style|require|gdef|xdef|def|newcommand|renewcommand|global|unicode)\b/i.test(expr))return null
  try{
    const html=katex.renderToString(expr,{displayMode:display,trust:false,throwOnError:true,
      strict:'ignore',maxExpand:400,maxSize:12,output:'htmlAndMathml',macros:{}})
    return html.length<220000?html:null
  }catch{return null}
}
export function tokens(body){
  if(typeof body!=='string' || body.length>65536)return null
  try{return md.parse(body,{})}catch{return null}
}
