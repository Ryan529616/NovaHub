import {ref,computed,onUnmounted,watch} from 'vue'
import {useUpload} from './files'
export function useOutgoing(current,draft,mode,privateDrafts=new Map()){
  const state=new Map(),busy=ref({}),failed=ref({}),pendingByRoom=new Map()
  function get(id){
    if(!state.has(id))state.set(id,useUpload(true))
    return state.get(id)
  }
  const sending=computed(()=>!!busy.value[current.value])
  const upload=computed({get:()=>get(current.value).upload.value,set:v=>get(current.value).upload.value=v})
  const controls=computed(()=>get(current.value).controls)
  const resumeHint=computed(()=>get(current.value).resumeHint.value)
  const checkPending=id=>get(id).checkPending(id)
  const submit=(id,...args)=>get(id).submit(id,...args)
  function read(id){try{return JSON.parse(localStorage.getItem('hub.draft.'+id))||{}}catch{return {}}}
  function forget(id){try{localStorage.removeItem('hub.draft.'+id)}catch{}}
  function save(id,text,style){
    if(!id||id==='sandbox')return
    // Empty text can be undone. Only explicit discard or a successful send
    // ends this protection and replaces the corresponding input element.
    if(privateDrafts.has(id))return
    if(!text)return forget(id)
    try{localStorage.setItem('hub.draft.'+id,JSON.stringify({draft:text,mode:style}))}catch{}
  }
  watch([draft,mode],([text,style])=>save(current.value,text,style))
  onUnmounted(()=>{for(const s of state.values())s.controls.cancel?.()})
  return {sending,upload,controls,resumeHint,submit,checkPending,busyRooms:busy,failed,pendingByRoom,read,forget,save}
}
export function nextRoom(list,except=[]){
  return list.filter(r=>r.kind==='group'&&!r.archived&&!except.includes(r.id))
    .sort((a,b)=>(b.latest||0)-(a.latest||0))[0]?.id||''
}
