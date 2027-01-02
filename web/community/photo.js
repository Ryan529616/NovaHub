// Decode in the browser and re-encode to strip metadata before sending a local preview.
export async function photo(file) {
  if(file.size>12*1024*1024||!['image/jpeg','image/png','image/webp'].includes(file.type))throw Error()
  const bitmap=await createImageBitmap(file)
  try{
    const canvas=document.createElement('canvas')
    const ctx=canvas.getContext('2d',{willReadFrequently:true})
    function draw(size){
      const scale=Math.min(1,size/Math.max(bitmap.width,bitmap.height))
      canvas.width=Math.max(1,Math.round(bitmap.width*scale))
      canvas.height=Math.max(1,Math.round(bitmap.height*scale))
      ctx.fillStyle='#fff';ctx.fillRect(0,0,canvas.width,canvas.height)
      ctx.drawImage(bitmap,0,0,canvas.width,canvas.height)
    }
    draw(1450)
    let jpeg=canvas.toDataURL('image/jpeg',.83).split(',')[1]
    if(jpeg.length>1390000){draw(960);jpeg=canvas.toDataURL('image/jpeg',.77).split(',')[1]}
    if(jpeg.length>1390000)throw Error()
    draw(80)
    const pixels=ctx.getImageData(0,0,canvas.width,canvas.height).data
    const bins=new Map()
    for(let i=0;i<pixels.length;i+=4){
      const [r,g,b]=pixels.subarray(i,i+3)
      const key=(r>>5)*64+(g>>5)*8+(b>>5)
      const bin=bins.get(key)||[0,0,0,0]
      bin[0]+=r;bin[1]+=g;bin[2]+=b;bin[3]++;bins.set(key,bin)
    }
    const samples=[]
    for(const [r,g,b,count] of [...bins.values()].sort((a,b)=>b[3]-a[3])){
      const rgb=[r,g,b].map(v=>Math.round(v/count))
      if(samples.every(s=>Math.hypot(...s.map((x,i)=>x-rgb[i]))>52))samples.push(rgb)
      if(samples.length===5)break
    }
    const palette=samples.map(rgb=>'#'+rgb.map(v=>v.toString(16).padStart(2,'0')).join('').toUpperCase())
    return {jpeg,palette}
  }finally{bitmap.close()}
}
