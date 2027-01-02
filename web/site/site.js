import './site.css'
const root=document.documentElement,frame=document.querySelector('iframe'),lines=[...document.querySelectorAll('[data-open]')]
const show=key=>frame.contentWindow?.postMessage({locate:key},location.origin)
function choose(line){
  for(const l of lines)l.setAttribute('aria-pressed',String(l===line))
  show(line.dataset.open)
}
for(const line of lines)line.addEventListener('click',()=>choose(line))
addEventListener('message',e=>{
  if(e.origin!==location.origin||e.data?.demo!=='ready')return
  show(lines.find(l=>l.getAttribute('aria-pressed')==='true').dataset.open)
})
function speak(lang){
  root.lang=lang
  document.title=lang==='en'?'NovaHub: LINE, Instagram, Messenger and Threads in one Windows inbox':'NovaHub：LINE、Instagram、Messenger、Threads 的來訊，在 Windows 一次看完'
  try{localStorage.setItem('hub.language',lang)}catch{}
}
document.querySelector('#language').addEventListener('click',()=>{
  speak(root.lang==='en'?'zh-Hant':'en')
  frame.contentWindow.location.reload()
})
speak(root.lang)
