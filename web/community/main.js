import {createApp} from 'vue'
import Community from './Community.vue'
import {h} from './hub.js'
import './community.css'
import './studio.css'
if(document.documentElement.dataset.invitationsOnly && !h.invite && !sessionStorage.getItem('community.guest')){
  document.querySelector('meta[name="referrer"]').content='origin'
  location.replace('http://127.0.0.1:8780/')
}else{
  createApp(Community).mount('#app')
}
