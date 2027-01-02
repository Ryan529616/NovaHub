import {computed,ref} from 'vue'

// Translate the owner's controls only, never names, messages or commands.
let saved=''
try{saved=localStorage.getItem('hub.language')||''}catch{}
const language=ref(saved==='en'?'en':'zh-Hant')
export const english=computed(()=>language.value==='en')
export const tr=(zh,en)=>english.value?en:zh
export function setEnglish(on){
  language.value=on?'en':'zh-Hant'
  document.documentElement.lang=language.value
  try{localStorage.setItem('hub.language',language.value)}catch{}
}
if(typeof document!=='undefined')document.documentElement.lang=language.value
