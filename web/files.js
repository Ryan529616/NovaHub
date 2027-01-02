import {ref,onUnmounted} from 'vue'
import {transfer,hasPending} from './transfer'
export const accept='.wav,.png,.jpg,.jpeg,.gif,.webp,.pdf,.txt,.md,.csv,.tsv,.log,.json,.tex,.v,.sv,.svh,.vh,.py,.c,.cpp,.h,.js,.ts,.cir,.sp,.spice,.net,.vhd,.vhdl,.sdc,.tcl,.yaml,.yml'
export const sizeLabel=n=>n>=1048576?(n/1048576).toFixed(1)+' MB':Math.max(1,Math.ceil(n/1024))+' KB'
export function useFiles(error,locked){
  const files=ref([])
  function add(list){
    if(locked.value)return
    const incoming=Array.from(list)
    if(!incoming.length)return
    if([...files.value,...incoming].length>3||[...files.value.map(x=>x.file),...incoming].reduce((s,f)=>s+f.size,0)>10485760){
      error.value='每則最多 3 個附件，合計 10 MB';return
    }
    if(incoming.some(f=>!f.size||!accept.split(',').some(ext=>f.name.toLowerCase().endsWith(ext)))){
      error.value='請選非空白的靜態 PNG、JPG、WebP、GIF、PDF、文字或程式碼檔';return
    }
    error.value=''
    files.value=[...files.value,...incoming.map(file=>({file,key:crypto.randomUUID()}))]
  }
  function paste(e){
    const list=e.clipboardData?.files
    if(list?.length){e.preventDefault();add(list)}
  }
  function pick(e){add(e.target.files);e.target.value=''}
  function drop(e){e.preventDefault();if(e.dataTransfer?.files?.length)add(e.dataTransfer.files)}
  function remove(key){if(!locked.value)files.value=files.value.filter(x=>x.key!==key)}
  return {files,paste,pick,drop,remove,add}
}
export function useUpload(managed=false){
  const state=ref(null),controls={},resumeHint=ref(false)
  let lookup=0
  async function checkPending(identity){
    const call=++lookup
    const available=await hasPending(identity).catch(()=>false)
    if(lookup===call)resumeHint.value=available
  }
  async function submit(room,ticket,items,id,commit){
    state.value=null
    if(!items.length)return commit({id,files:[]})
    lookup++;resumeHint.value=false
    try{
      const result=await transfer({room,ticket,items,id,controls,commit,update:s=>state.value=s})
      state.value=null
      return result
    }catch(e){
      if(e.cancelled){state.value=null;return {cancelled:true}}
      if(state.value)state.value={...state.value,phase:'failed',sent:0}
      throw e
    }
  }
  if(!managed)onUnmounted(()=>controls.cancel?.())
  return {upload:state,controls,submit,resumeHint,checkPending}
}
