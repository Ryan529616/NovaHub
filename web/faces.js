// Pictures that replace the drawn faces, shared by every place that shows one. The guest page never fills this in.
import {reactive} from 'vue'

export const faces=reactive({pictures:{},name:''})
export const official=['dot','duet','muse']
export const picture=who=>faces.pictures[who]?`/face/${who}?v=${faces.pictures[who].at}`:''

// The middle square, small enough for one request and without the file's own metadata.
export async function square(file){
  if(file.size>12*1024*1024)throw Error('圖片太大，請選 12 MB 以內的檔案')
  let bitmap
  try{bitmap=await createImageBitmap(file)}catch{throw Error('這張圖片打不開，請換一張 JPG、PNG 或 WebP')}
  try{
    const canvas=document.createElement('canvas'),side=Math.min(bitmap.width,bitmap.height)
    canvas.width=canvas.height=256
    const ctx=canvas.getContext('2d')
    ctx.imageSmoothingQuality='high'
    ctx.drawImage(bitmap,(bitmap.width-side)/2,(bitmap.height-side)/2,side,side,0,0,256,256)
    for(const quality of [.92,.8,.6]){
      const data=canvas.toDataURL('image/webp',quality).split(',')[1]
      if(data.length<60000)return data
    }
    throw Error('這張圖片太複雜，請換一張')
  }finally{bitmap.close()}
}
