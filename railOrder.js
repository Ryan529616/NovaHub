import {computed,nextTick,onUnmounted,ref,watch} from 'vue'

const key='agent-hub.rail.v1'
function read(){
  try{return JSON.parse(localStorage.getItem(key))}catch{return null}
}

// Newly available buttons take their default slots. Late-arriving sites and
// pages can reclaim their saved positions without a write during startup.
export function railOrder(items,saved){
  const byId=new Map(items.map(item=>[item.key,item]))
  const known=new Set((Array.isArray(saved)?saved:[]).filter(id=>byId.has(id)))
  const ids=known.values()
  return items.map(item=>known.has(item.key)?byId.get(ids.next().value):item)
}

export function moveRail(items,from,to){
  if(from<0||from>=items.length||to<0||to>=items.length||to===from)return items
  const order=items.slice()
  order.splice(to,0,...order.splice(from,1))
  return order
}

export function useRailOrder(defaults,feedback){
  const saved=ref(read()),items=computed(()=>railOrder(defaults.value,saved.value))
  const signature=computed(()=>JSON.stringify(items.value.map(item=>item.key)))
  const buttons=rail=>[...rail.querySelectorAll(':scope > button[data-rail]')]
  function save(order){
    const ids=order.map(item=>item.key)
    saved.value=ids
    try{localStorage.setItem(key,JSON.stringify(ids))}
    catch{feedback()}
  }
  function orderSites(ids){
    const sites=new Map(items.value.filter(i=>i.site).map(i=>[i.site,i]))
    if(sites.size!==ids.length||new Set(ids).size!==ids.length||ids.some(id=>!sites.has(id)))return
    let n=0
    save(items.value.map(item=>item.site?sites.get(ids[n++]):item))
  }

  let press=null,frame=0,skipClick=false
  function start(e){
    skipClick=false
    const el=e.target.closest('button[data-rail]'),rail=e.currentTarget
    if(press||e.button!==0||!e.isPrimary||!el||el.parentNode!==rail)return
    const nodes=buttons(rail),from=nodes.indexOf(el)
    if(from<0||nodes.length<2)return
    const boxes=nodes.map(node=>node.getBoundingClientRect())
    press={id:e.pointerId,start:e.clientY,y:e.clientY,rail,el,nodes,from,to:from,boxes,scroll:rail.scrollTop,drag:false}
    window.addEventListener('pointermove',move)
    window.addEventListener('pointerup',release,true)
    window.addEventListener('pointercancel',cancel)
    window.addEventListener('blur',cancel)
    window.addEventListener('resize',cancel)
    window.addEventListener('keydown',escape,true)
  }
  function move(e){
    const p=press
    if(!p||p.id!==e.pointerId)return
    p.y=e.clientY
    if(p.drag)return
    if(Math.abs(p.y-p.start)<5)return
    p.drag=true
    try{p.el.setPointerCapture(p.id)}catch{}
    p.el.addEventListener('lostpointercapture',cancel)
    p.el.classList.add('rail-lifted')
    p.rail.classList.add('rail-moving')
    document.documentElement.classList.add('row-dragging')
    draw()
  }
  function draw(){
    const p=press
    if(!p?.drag)return
    const {boxes,rail,from}=p,box=boxes[from],area=rail.getBoundingClientRect()
    const edge=rail.querySelector('.rail-settings')?.getBoundingClientRect().top||area.bottom
    if(p.y<area.top+24)rail.scrollTop-=8
    else if(p.y>edge-24&&boxes.at(-1).bottom+p.scroll-rail.scrollTop>edge)rail.scrollTop+=8
    const dy=Math.max(boxes[0].top-box.top,Math.min(boxes.at(-1).bottom-box.bottom,p.y-p.start+rail.scrollTop-p.scroll))
    const center=box.top+box.height/2+dy
    let to=from
    for(const [i,b] of boxes.entries()){
      if(i<from&&center-box.height/2<=b.top+b.height/2)to=Math.min(to,i)
      if(i>from&&center+box.height/2>=b.top+b.height/2)to=i
    }
    p.to=to
    const gap=boxes[1].top-boxes[0].bottom
    p.nodes.forEach((node,i)=>{
      const shift=i===from?dy:i>from&&i<=to?-box.height-gap:i<from&&i>=to?box.height+gap:0
      node.style.transform='translateY('+shift+'px)'
    })
    frame=requestAnimationFrame(draw)
  }
  function finish(commit){
    const p=press
    if(!p)return
    press=null
    window.removeEventListener('pointermove',move)
    window.removeEventListener('pointerup',release,true)
    window.removeEventListener('pointercancel',cancel)
    window.removeEventListener('blur',cancel)
    window.removeEventListener('resize',cancel)
    window.removeEventListener('keydown',escape,true)
    if(!p.drag)return
    skipClick=true
    cancelAnimationFrame(frame)
    p.el.removeEventListener('lostpointercapture',cancel)
    if(p.el.hasPointerCapture(p.id))p.el.releasePointerCapture(p.id)
    document.documentElement.classList.remove('row-dragging')
    p.rail.classList.remove('rail-moving')
    p.el.classList.remove('rail-lifted')
    p.nodes.forEach(el=>el.style.removeProperty('transform'))
    if(commit&&p.to!==p.from)save(moveRail(items.value,p.from,p.to))
  }
  function release(e){
    if(e.pointerId!==press?.id)return
    if(press.drag){press.y=e.clientY;cancelAnimationFrame(frame);draw()}
    finish(true)
  }
  function cancel(){finish(false)}
  function escape(e){
    if(e.key!=='Escape'||!press?.drag)return
    e.preventDefault();e.stopPropagation();cancel()
  }
  function suppress(e){
    if(!skipClick||!e.detail)return false
    skipClick=false;e.preventDefault();e.stopPropagation()
    return true
  }
  function nudge(e){
    const el=e.target.closest('button[data-rail]')
    if(!el||!e.altKey||!['ArrowUp','ArrowDown'].includes(e.key)||press)return
    e.preventDefault();e.stopPropagation()
    const index=buttons(e.currentTarget).indexOf(el)
    const next=moveRail(items.value,index,index+(e.key==='ArrowUp'?-1:1))
    if(next===items.value)return
    save(next)
    nextTick(()=>{el.focus({preventScroll:true});el.scrollIntoView({block:'nearest'})})
  }
  watch(signature,cancel,{flush:'sync'})
  onUnmounted(cancel)
  return {items,orderSites,start,nudge,suppress}
}
