import {computed,ref,watch,onUnmounted} from 'vue'
const key='hub.sidebar.v1'
const defaults=()=>({sections:[{id:'rooms',name:'聊天室'},{id:'direct',name:'私訊'}],map:{},pins:[],collapsed:[]})
function load(){
  try{
    const saved=JSON.parse(localStorage.getItem(key))
    if(saved?.sections?.length&&saved.sections.every(s=>s.id&&s.name)&&saved.map&&Array.isArray(saved.pins)&&Array.isArray(saved.collapsed))return saved
  }catch{}
  return defaults()
}
export function assign(layout,room){
  const guess=layout.map[room.id]||(room.kind==='dm'?'direct':'rooms')
  return layout.sections.some(s=>s.id===guess)?guess:layout.sections[0].id
}
// 沒有專屬圖示的聊天室用名稱第一個字當頭像。
export function initial(name){
  const chars=Array.from(name.trim())
  return (chars.find(c=>/[\p{L}\p{N}\p{Extended_Pictographic}]/u.test(c))||chars[0]||'').toUpperCase()
}
export function orderRows(rows,pins,order=[]){
  const rank=new Map((Array.isArray(order)?order:[]).map((id,i)=>[id,i]))
  return [...rows].sort((a,b)=>Number(pins.includes(b.id))-Number(pins.includes(a.id))||
    (rank.get(a.id)??Infinity)-(rank.get(b.id)??Infinity)||(b.latest||0)-(a.latest||0))
}
export function reordered(list,pins,id,to,after){
  if(id===to||!list.includes(id)||!list.includes(to)||pins.includes(id)!==pins.includes(to))return null
  const next=list.filter(x=>x!==id)
  next.splice(next.indexOf(to)+Number(after),0,id)
  return next
}
export function useRowDrag(layout){
  const drag=ref(null)
  let timer,touch,skipUntil=0
  function end(){
    if(drag.value)skipUntil=Date.now()+300
    clearTimeout(timer);drag.value=null;touch=null
  }
  function begin(e,section,r){
    if(section.list.length<2||e.target.closest('.remove-room')){e.preventDefault();return}
    drag.value={section:section.id,id:r.id,list:section.list.map(x=>x.id),target:null,after:false}
    if(e.dataTransfer){
      e.dataTransfer.effectAllowed='move'
      e.dataTransfer.setData('application/x-hub-order','move')
    }
  }
  function over(e){
    const d=drag.value
    if(!d)return
    const pt=e.touches?.[0]||e
    const row=document.elementFromPoint(pt.clientX,pt.clientY)?.closest('[data-move-id]')
    const target=row?.dataset.moveId
    if(e.touches)e.preventDefault()
    if(!row||row.closest('[data-section]')?.dataset.section!==d.section||
      target===d.id||layout.value.pins.includes(d.id)!==layout.value.pins.includes(target)){
      d.target=null;return
    }
    e.preventDefault()
    if(e.dataTransfer)e.dataTransfer.dropEffect='move'
    const box=row.getBoundingClientRect()
    d.target=target;d.after=pt.clientY>box.top+box.height/2
  }
  function save(section,list,id,to,after){
    const next=reordered(list,layout.value.pins,id,to,after)
    if(next)layout.value.orders={...layout.value.orders,[section]:next}
  }
  function drop(e){
    const d=drag.value
    if(!d)return
    e.preventDefault()
    if(d.target)save(d.section,d.list,d.id,d.target,d.after)
    end()
  }
  function startTouch(e,s,r){
    end()
    if(e.touches.length!==1||e.target.closest('.remove-room')||s.list.length<2)return
    touch=e.touches[0]
    timer=setTimeout(()=>begin(e,s,r),360)
  }
  function moveTouch(e){
    const t=e.touches[0]
    if(!touch||!t||e.touches.length!==1){end();return}
    if(drag.value)over(e)
    else if(Math.hypot(t.clientX-touch.clientX,t.clientY-touch.clientY)>7)end()
  }
  const finishTouch=e=>drag.value?drop(e):end()
  function step(s,id,by){
    const list=s.list.map(x=>x.id)
    save(s.id,list,id,list[list.indexOf(id)+by],by>0)
  }
  function reset(id){if(layout.value.orders)delete layout.value.orders[id]}
  function click(e){
    if(Date.now()<skipUntil){e.stopPropagation();e.preventDefault()}
  }
  onUnmounted(end)
  return {drag,begin,over,drop,end,startTouch,moveTouch,finishTouch,step,reset,click}
}
export function useLayout(rooms){
  const layout=ref(load())
  const all=computed(()=>rooms.value.filter(r=>!['demo','channel'].includes(r.kind)&&!r.archived))
  const sections=computed(()=>layout.value.sections.map(s=>{
    const list=orderRows(all.value.filter(r=>assign(layout.value,r)===s.id),layout.value.pins,layout.value.orders?.[s.id])
    return {...s,list,closed:layout.value.collapsed.includes(s.id),unread:list.reduce((n,r)=>n+(r.unread||0),0)}
  }))
  const toggle=id=>{
    const c=layout.value.collapsed
    layout.value.collapsed=c.includes(id)?c.filter(x=>x!==id):[...c,id]
  }
  const move=(id,section)=>{
    layout.value.map[id]=section
    if(layout.value.collapsed.includes(section))toggle(section)
  }
  watch(layout,v=>{try{localStorage.setItem(key,JSON.stringify(v))}catch{}},{deep:true})
  return {layout,all,sections,toggle,move}
}
