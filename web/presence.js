import {onMounted,onUnmounted,watch} from 'vue'

// Only observe actual on-screen messages. A successful fetch or a scroll-to-bottom
// cursor (used for badges) is never a receipt for the whole history.
export function usePresence(root,room,enabled,post){
  let clock,delay,last=0,active='',pending=false
  const dwell=new Map(),done=new Set()
  function focused(){return room()&&enabled()&&!document.hidden&&document.hasFocus()}
  function stop(){
    clearTimeout(delay)
    if(active)void post(active,{typing:false}).catch(()=>{})
    active='';last=0
  }
  function edit(event){
    if(event.target?.tagName!=='TEXTAREA')return
    if(!focused()||!event.target.value.trim()){stop();return}
    if(!active||Date.now()-last>1600){
      active=room();last=Date.now()
      void post(active,{typing:true}).catch(()=>{})
    }
    clearTimeout(delay);delay=setTimeout(stop,3200)
  }
  function leave(){dwell.clear();stop()}
  function blur(e){if(e.target?.tagName==='TEXTAREA')stop()}
  function sample(){
    if(!root.value||!focused()){leave();return}
    const view=root.value.getBoundingClientRect(),now=performance.now()
    const showing=new Set(),batch=[]
    for(const e of root.value.querySelectorAll('[data-ack]')){
      const id=e.dataset.ack
      if(done.has(id))continue
      const b=e.getBoundingClientRect()
      const intersection=Math.min(b.bottom,view.bottom,innerHeight)-Math.max(b.top,view.top,0)
      if(!b.width||!b.height||intersection<Math.min(b.height*.65,view.height*.55,145))continue
      showing.add(id)
      if(!dwell.has(id))dwell.set(id,now)
      if(now-dwell.get(id)>=700&&batch.length<40)batch.push(id)
    }
    for(const k of dwell.keys())if(!showing.has(k))dwell.delete(k)
    if(!batch.length||pending)return
    const rid=room()
    pending=true
    post(rid,{read:batch}).then(()=>{if(rid===room())batch.forEach(id=>done.add(id))})
      .catch(()=>batch.forEach(id=>dwell.delete(id))).finally(()=>{pending=false})
  }
  watch(room,()=>{leave();done.clear()},{flush:'sync'})
  onMounted(()=>{
    clock=setInterval(sample,350)
    document.addEventListener('visibilitychange',leave)
    window.addEventListener('blur',leave)
    window.addEventListener('pagehide',leave)
  })
  onUnmounted(()=>{
    clearInterval(clock);leave()
    document.removeEventListener('visibilitychange',leave)
    window.removeEventListener('blur',leave)
    window.removeEventListener('pagehide',leave)
  })
  return {edit,blur,stop}
}
