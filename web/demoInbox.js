// All sample state is owned by one dialog. No host, persistence or network.
export function createDemo(en=false,now=Date.now()){
  const samples=[
    ['line','米娜','Mina Lin','改成八點半在藍色大門見，好嗎？','Meet at the blue gate at 8:30 instead?',2],
    ['instagram','阿樂','Leo Park','咖啡店九點開，要幫你留位子嗎？','The café opens at nine. Save you a seat?',7],
    ['messenger','小君','June Wu','禮拜六我可以多帶一頂安全帽。','I can bring an extra helmet on Saturday.',13],
    ['threads','小任','Ren','回程可以走河堤旁邊的自行車道。','Try the riverside bike path on the way back.',26],
    ['line','小禾','Pip','我的煞車終於修好了！','The bike shop fixed my brakes!',45],
    ['instagram','日光工作室','Sunday Studio','照片洗好了，來拿吧。','Your prints are ready for pickup.',76],
    ['messenger','小莎','Sasha','新版海報剛傳過去了。','Just sent over the new poster.',122],
    ['threads','安安','Nell','那本書讓我開心了一整天。','That book made my day.',141]
  ]
  const items=samples.map(([source,zh,name,body,text,age],i)=>({
    source,title:en?name:zh,preview:en?text:body,at:now-age*60000,key:'sample-'+i,
    conversation:'example-'+i,direct:true,forThread:true,unread:i<3,pinned:i===0,muted:i===3
  }))
  for(const [i,age,zh,text] of [
    [0,17,'舊碼頭那邊在施工，入口封起來了。','The old pier entrance is closed for repairs.'],
    [0,31,'星期六還是八點去騎車嗎？','Are we still on for the Saturday ride at eight?'],
    [0,64,'這次我帶相機！','I’ll bring my camera this time!'],
    [1,21,'外面有停單車的地方，還有海景！','They have bike racks and a view of the water.'],
    [1,57,'我找到你之前問的那間咖啡店了！','I found that little place by the beach!']
  ])items.push({...items[i],key:'sample-'+items.length,at:now-age*60000,preview:en?text:zh,unread:false})
  for(const [i,age,zh,text] of [
    [0,24,'對，八點在舊碼頭見。','Yes, eight at the old pier.'],
    [1,40,'太好了，有地方停單車嗎？','Great! Is there somewhere to park the bikes?']
  ])items[i].sent=[{id:'sample-own-'+i,text:en?text:zh,at:now-age*60000,slack:0}]
  items.push({source:'line',title:en?'Bike shop':'單車小舖',preview:en?'Weekend offers':'週末優惠',
    at:now-6900000,key:'sample-offer',ignored:'promotion',unread:false})
  return {items,agreed:true,off:[],state:'ready',opens:false,sources:Object.fromEntries(samples.map(([id])=>[id,'ready']))}
}

// Accept only the same local gestures that the inbox offers. Never forward
// unsupported commands, even if a future button is accidentally shown here.
export function demoAction(items,cmd){
  const [act,key,value]=cmd.split(':')
  const hit=items.find(x=>x.key===key)
  if(act==='read-source'||cmd==='read'){
    for(const i of items)if(!i.ignored&&(cmd==='read'||i.source===key))i.unread=false
    return
  }
  if(act==='rule'){
    const i=items.find(x=>x.key===value)
    if(i&&['ignore','keep','auto'].includes(key)){
      for(const t of items)if(t===i||i.conversation&&t.conversation===i.conversation)t.ignored=key==='ignore'?'manual':null
    }
    return
  }
  if(!hit)return
  const group=items.filter(i=>i===hit||hit.conversation&&i.conversation===hit.conversation)
  if(act==='read')hit.unread=false
  else if(act==='read-thread')group.forEach(i=>i.unread=false)
  else if(act==='pin'||act==='mute'){
    const k=act==='pin'?'pinned':'muted',on=!hit[k]
    group.forEach(i=>i[k]=on)
  }else if(act==='remind'&&Number.isSafeInteger(+value)&&+value>=0)group.forEach(i=>i.remindAt=+value)
}
