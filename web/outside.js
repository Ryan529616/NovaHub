// The two ways in from outside this computer, as the settings pages see them. Everything is decided in outside.py.
import {onMounted,ref,watch} from 'vue'

export const doorText={opening:'正在開啟…',open:'已開啟',ask:'等你在 Tailscale 允許',problem:'現在連不進來'}
export const doorNote=state=>({open:'開',opening:'開啟中',ask:'要處理',problem:'要處理'})[state]||''

export function useDoor(props,kind){
  const view=ref(null),busy=ref(''),error=ref('')
  let turn=0
  async function call(op,data={}){
    if(op!=='view'&&busy.value)return false
    const mine=++turn
    if(op!=='view')busy.value=op
    error.value=''
    try{
      const seen=await props.api('setup',{op:kind+'-'+op,...data})
      if(mine===turn)view.value=seen
      return true
    }catch(e){
      if(mine===turn)error.value=e.name==='TimeoutError'?'太久沒有回應，請再試一次':e.message
      return false
    }finally{if(op!=='view')busy.value=''}
  }
  onMounted(()=>call('view'))
  // The Hub reports each change of the address by itself.
  watch(()=>props.beat,()=>{if(!busy.value)call('view')})
  return {view,busy,error,call}
}
