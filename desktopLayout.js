import {computed, ref} from 'vue'
import {validGrid,rect} from './community/grid'

export const palette={iris:'#6554df',blue:'#386ccd',sea:'#167b71',sun:'#bd5924',rose:'#c24174',grape:'#9042c4'}
export const names={stream:'對話',people:'本房成員',agents:'AI 私訊',pins:'訊息與檔案',friends:'共享頻道',poll:'待處理',hub:'社群空間'}
export const defaults=()=>[rect('stream',0,0,8,12),rect('agents',8,0,4,4),rect('pins',8,4,4,4),rect('poll',8,8,4,4)]
export const isLocal=['localhost','127.0.0.1'].includes(location.hostname)&&location.protocol==='http:'
const key='hub.desk.preferences.v1'
const plain=()=>({tint:'iris',dense:false,grid:[]})
export const copy=x=>JSON.parse(JSON.stringify(x))
export function valid(grid){
  return validGrid(grid)&&grid.every(i=>Object.hasOwn(names,i.key))&&grid.some(i=>i.key==='stream'&&i.w>=5&&i.h>=6)
}
function read(){
  try{
    const p=JSON.parse(localStorage.getItem(key)||'{}')
    return {tint:Object.hasOwn(palette,p.tint)?p.tint:'iris',dense:p.dense===true,grid:valid(p.grid)?p.grid:[]}
  }catch{return plain()}
}
export const pref=ref(read()),draftLayout=ref(null),fullChat=ref(false),communityOpen=ref(false)
export const editing=computed(()=>!!draftLayout.value)
export const appearance=computed(()=>draftLayout.value||pref.value)
export function saveLayout(p){
  try{localStorage.setItem(key,JSON.stringify(p))}catch{return false}
  pref.value=copy(p);draftLayout.value=null;fullChat.value=false
  return true
}
export function editLayout(){
  draftLayout.value={...copy(pref.value),grid:pref.value.grid.length?copy(pref.value.grid):defaults()}
}
export function cancel(){draftLayout.value=null}
export function restore(){return saveLayout(plain())}

