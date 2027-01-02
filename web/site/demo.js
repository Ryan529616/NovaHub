import {createApp} from 'vue'
import DemoInbox from '../DemoInbox.vue'
import '../style.css'
import '../appearance.css'
import '../desktop.css'
document.documentElement.dataset.theme='dark'
const demo=createApp(DemoInbox,{getUrl:'https://github.com/Ryan529616/NovaHub/releases/latest'}).mount('#app')
addEventListener('message',e=>{
  if(e.origin===location.origin&&typeof e.data?.locate==='string')demo.locate(e.data.locate)
})
if(parent!==window)parent.postMessage({demo:'ready'},location.origin)
