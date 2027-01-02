// One in-window Community client. Its stylesheet and UI stay scoped to its shadow root.
import {computed, createApp, nextTick, ref} from 'vue'
import Community from './community/Community.vue'
import Face from './Face.vue'
import {h,open,sync,close,selectRoom,mention,editAgent,edit,design} from './community/hub.js'
import basic from './community/community.css?inline'
import studio from './community/studio.css?inline'

let mounted=false,turn=0,theme
const room=ref(0)
// Below 800px the column is a drawer over the page, with its own width.
export const panels=computed(()=>h.active&&room.value>800&&!h.canvas&&!h.editor&&!h.hidePanels&&h.layout.panels.length>0&&h.layout.side!=='left')
function appearance(){h.dark=document.documentElement.dataset.theme==='dark'}
export async function show(el,dialog,catalog,target=''){
  const attempt=++turn
  const entering=!h.active
  h.active=true
  h.privateAgents=Object.fromEntries(['codex','claude','neon','dot','duet','muse'].filter(k=>catalog?.[k]).map(k=>[k,catalog[k].name]))
  if(!mounted){
    const shadow=el.attachShadow({mode:'open'})
    const style=document.createElement('style')
    style.textContent=basic+'\n'+studio+`
      :host{display:block;min-width:0;container-type:inline-size;font-size:14px;line-height:1.45}
      .community{height:100%;--rail:0px;--header:56px;--pad:clamp(16px,2.15cqw,36px)}
      .community .roomBar{background:var(--hub-bar);padding-inline:var(--pad);border-bottom:1px solid var(--border);gap:8px}
      .community .roomBar h1{font-size:16px}
      .community .roomBar .invite{border-radius:9px}
      .community.dark{--paper:#1d1f2a;--subtle:#181a24;--soft:#262937;--border:#272a38}
      .community:not(.canvasMode) :is(.messages,.composerBox){padding-inline:max(var(--pad),calc(50% - 390px))}
      .community:not(.canvasMode) .composerBox{padding-block:9px max(18px,env(safe-area-inset-bottom))}
      .community .composer{min-height:52px;padding:6px 7px 6px 10px;border-color:transparent;border-radius:16px;background:var(--soft);box-shadow:none}
      .community .composer .add{background:none}
      .community .composer .send:disabled{background:none;color:var(--muted)}
      .community .inspector.details{background:var(--subtle)}
      @container(min-width:801px){.community:not(.reverse) .inspector.details{width:var(--details,264px);border-left:0}}
      @container(max-width:500px){.community .roomBar{padding-inline:10px;gap:4px;--header:54px}}
      .roomBar .inline-search{color:var(--muted)}
      @container(max-width:800px){
        .inspector.details,.reverse .inspector.details,.noSide .details{position:fixed;inset:0 0 0 auto;z-index:14;width:min(320px,90vw);display:none}
        .inspector.details.shown,.details header,.navigationShade,.roomBar .smallSide{display:flex}
        .roomBar .sideToggle{display:none}
        .roomBar{gap:6px;padding:0 12px}
        .roomBar .invite span{display:none}
        .roomBar .invite{padding:0;width:34px;justify-content:center}
      }
    `
    const entry=document.createElement('div')
    entry.style.height='100%'
    shadow.append(style,entry)
    // Members and tools open on request, like the information column beside a chat.
    h.hidePanels=true
    createApp(Community).component('DeskFace',Face).mount(entry)
    new ResizeObserver(([e])=>{room.value=e.contentRect.width}).observe(el)
    theme=new MutationObserver(appearance)
    theme.observe(document.documentElement,{attributes:true,attributeFilter:['data-theme']})
    mounted=true
  }
  appearance()
  if(entering||!h.me||!h.space)await sync(h.space?.id,true)
  h.loading=false
  await nextTick()
  if(attempt!==turn||!h.active||!dialog||h.busy)return
  if(dialog==='room'){
    if(!h.space?.channels.some(c=>c.id===target))return
    close()
    if(target!==h.channel)selectRoom(target)
    return
  }
  if(dialog==='edit')return edit()
  if(dialog==='design')return design()
  if(dialog==='agent'||dialog==='mention'){
    const agent=h.space?.agents.find(a=>a.id===target)
    if(dialog==='agent')return editAgent(agent)
    if(agent){close();mention(agent)}
    return
  }
  if(dialog==='search')return open('search',{q:''})
  if(dialog==='channel')return open('channel',{name:''})
  if(dialog==='account')return open('account',{name:h.me.name})
  open(dialog==='friends'&&!h.me.handle?'register':dialog)
}
export function hide(){turn++;h.active=false}

