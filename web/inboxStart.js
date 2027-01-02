import {ref} from 'vue'

// Local per-browser preference. Old installations keep their previous startup.
const key='hub.startInSocialInbox'
export const startInInbox=ref(false)
try{startInInbox.value=localStorage.getItem(key)==='1'}catch{}
export function preferInbox(on){
  startInInbox.value=!!on
  try{localStorage.setItem(key,on?'1':'0')}catch{}
}
