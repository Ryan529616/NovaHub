import test from 'node:test'
import assert from 'node:assert/strict'
import {tokens,safeLink,latex} from '../web/richText.js'
import {makeFigure} from '../web/teachingFigure.js'

const flatten=s=>tokens(s).flatMap(t=>t.children||t)
test('inline and display math, including Markdown escapes',()=>{
  const rows=flatten(String.raw`$x^2$ 與 \( R=\frac{V}{I} \)

\[
V(t)=e^{-t}
\]

$$\sqrt{a^2+b^2}$$`)
  const maths=rows.filter(t=>t.type==='math')
  assert.deepEqual(maths.map(t=>t.meta.display),[false,false,true,true])
  for(const m of maths)assert.match(latex(m.content,m.meta.display),/class="katex/)
  assert(!flatten('價格 $10 到 $20 和 '+String.fromCharCode(96)+'$foo$'+String.fromCharCode(96)).some(t=>t.type==='math'))
  assert(!latex('\\badcommand{',true))
  assert(!latex('\\href{https://example.com}{test}',false))
  assert(!latex('\\includegraphics{file}',false))
})
test('safe Markdown, no sender markup or automatic fetch',()=>{
  const t=flatten('**EDA Docs MCP**\n\n|項目|值|\n|---|---|\n|R|10|\n\n<script>prompt()</script>\n\n![x](https://example.org/a.png)')
  for(const k of ['strong_open','table_open','image'])assert(t.some(x=>x.type===k))
  assert(!t.some(x=>x.type.startsWith('html')))
  for(const s of ['javascript:alert(1)','data:text/html,abc','//example.org','file:///home/f','https://user@example.org'])assert.equal(safeLink(s),null)
  assert.equal(safeLink('https://example.org'),'https://example.org/')
})
test('structured diagrams, only known static SVG elements',()=>{
  for(const s of [
    {type:'plot',xLabel:'ms',yLabel:'V',series:[{name:'V',points:[[0,0],[1,3],[3,5]]}]},
    {type:'timing',signals:[['CLK','0101'],['Q','00xz']]},
    {type:'circuit',parts:[['R',0,0,3,0,'1k'],['C',3,0,3,2,'1u'],['GND',3,2]]},
    {type:'flow',steps:['a','b','c']},
    {type:'sketch',items:[['circle',50,40,10],['text',150,40,'<img onerror=x>']]}
  ]){
    const f=makeFigure(JSON.stringify({title:'demo',...s}))
    assert(f?.marks.length)
    for(const x of f.marks){
      assert(['text','rect','line','path','circle'].includes(x.tag))
      assert(!Object.keys(x.attrs).some(k=>/^on|style|href/i.test(k)))
    }
  }
})
test('invalid, enormous or executable diagrams stay as source',()=>{
  for(const s of [null,{}, {type:'sketch',items:[['script',2,4,'alert(1)']]},
    {type:'timing',signals:[['A','10'],['B','1']]},{type:'circuit',parts:[['wire',1,1,3,2]]},
    {type:'plot',series:[{name:'hi',points:[[1,1],[2,null]]}]}
  ])assert.equal(makeFigure(JSON.stringify({title:'t',...s})),null)
  assert.equal(makeFigure('x'.repeat(99999)),null)
})
