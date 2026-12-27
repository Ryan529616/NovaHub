// Speaks MCP Apps with one added page. The page asks, the Hub decides: it only ever reaches its own server.
export const PROTOCOL='2026-01-26'
export const DISPLAY=['fullscreen']
// Agent Hub's own word in the host context. A hidden frame keeps its size, so a page cannot tell by itself that nobody sees it.
export const MARK='io.github.ryan529616.agent-hub'

export function bridge({post,call,open,context,result}){
  let ready=false
  const send=m=>post({jsonrpc:'2.0',...m})
  const tell=(method,params)=>send({method,params})
  const refuse=(id,code,message)=>send({id,error:{code,message}})
  const answers={
    'ui/initialize':()=>({protocolVersion:PROTOCOL,hostInfo:{name:'Agent Hub',version:'1'},hostCapabilities:{openLinks:{},serverTools:{}},hostContext:context()}),
    ping:()=>({}),
    'tools/call':p=>call(String(p.name),p.arguments||{}),
    'ui/open-link':p=>{if(!open(p.url))throw Error('這個連結不能開啟');return {}},
    'ui/request-display-mode':()=>({mode:DISPLAY[0]})
  }
  async function receive(m){
    if(!m||typeof m!=='object'||m.jsonrpc!=='2.0'||typeof m.method!=='string')return
    const params=m.params&&typeof m.params==='object'?m.params:{}
    if(m.id===undefined){
      if(m.method==='ui/notifications/initialized'&&!ready){
        ready=true
        tell('ui/notifications/tool-input',{arguments:{}})
        tell('ui/notifications/tool-result',result)
      }
      return
    }
    if(!Object.hasOwn(answers,m.method))return refuse(m.id,-32601,'Not supported')
    try{send({id:m.id,result:await answers[m.method](params)})}
    catch(e){refuse(m.id,-32000,e.name==='TimeoutError'?'太久沒有回應，請再試一次':e.message)}
  }
  return {receive,changed(){if(ready)tell('ui/notifications/host-context-changed',context())},get ready(){return ready}}
}

export function webLink(url){
  try{const u=new URL(url);return ['https:','http:'].includes(u.protocol)&&!u.username&&!u.password?u.href:''}catch{return ''}
}

// The Hub's own colours under the names the standard gives them, so that a page can fit in without knowing the Hub.
const names={'--color-background-primary':'--paper','--color-background-secondary':'--side','--color-background-tertiary':'--input','--color-background-info':'--desk-tint',
  '--color-text-primary':'--ink','--color-text-secondary':'--muted','--color-text-tertiary':'--faint','--color-text-info':'--desk-ink','--color-text-danger':'--alert',
  '--color-text-warning':'--warning','--color-text-success':'--safe','--color-border-primary':'--line','--color-border-secondary':'--border','--color-border-info':'--desk-hue',
  '--color-ring-primary':'--focus'}
export function variables(style){
  const found=Object.entries(names).map(([k,v])=>[k,style.getPropertyValue(v).trim()]).filter(x=>x[1])
  return {...Object.fromEntries(found),'--font-sans':style.fontFamily,'--border-radius-md':'10px','--border-radius-lg':'14px'}
}
