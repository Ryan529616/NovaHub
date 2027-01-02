// Model data -> a small set of drawing primitives. Never interpret code, URLs,
// CSS, SVG fragments or arbitrary tag/attribute names from a message.
function need(v){if(!v)throw Error('Invalid figure')}
function label(v,max=32){
  need(typeof v==='string' && v.trim() && v.length<=max && !/[\u0000-\u001f\u202a-\u202e\u2066-\u2069]/.test(v))
  return v.trim()
}
function list(v,n,max){need(Array.isArray(v)&&v.length>=n&&v.length<=max);return v}
function num(v){need(Number.isFinite(v)&&Math.abs(v)<=1e15);return v}
const hues=['var(--chart-a)','var(--chart-b)','var(--chart-c)','var(--chart-d)']
const ink='var(--chart-ink)', muted='var(--chart-note)', grid='var(--chart-grid)', paper='var(--chart-paper)'
const fmt=x=>x===0?'0':String(+x.toPrecision(4))
function ticks(low,high){
  if(high===low){const gap=Math.abs(high)*.1||1;low-=gap;high+=gap}
  const step=(high-low)/5,scale=10**Math.floor(Math.log10(step))
  const delta=([1,2,2.5,5,10].find(m=>m*scale>=step)||10)*scale
  const lo=Math.floor(low/delta),hi=Math.ceil(high/delta)
  need(hi>lo&&hi-lo<=10&&Number.isSafeInteger(lo)&&Number.isSafeInteger(hi))
  return Array.from({length:hi-lo+1},(_,i)=>(lo+i)*delta)
}
export function makeFigure(raw){
  if(!raw || raw.length>18000)return null
  try{
    const s=JSON.parse(raw),title=label(s.title,90),marks=[]
    let width=520,height=286,legend=[],kind='',description=''
    const add=(tag,attrs,text)=>marks.push({tag,attrs,text})
    const line=(x1,y1,x2,y2,stroke=ink,w=2,dash)=>add('line',{x1,y1,x2,y2,stroke,'stroke-width':w,'stroke-dasharray':dash})
    const path=(d,stroke=ink,w=2,fill='none')=>add('path',{d,stroke,'stroke-width':w,fill})
    const circle=(cx,cy,r,fill=ink,stroke='none',w=1.6)=>add('circle',{cx,cy,r,fill,stroke,'stroke-width':w})
    const rect=(x,y,w,h,fill,stroke='none',rx=7)=>add('rect',{x,y,width:w,height:h,fill,stroke,rx,'stroke-width':1.5})
    const text=(x,y,value,fill=ink,anchor='middle',size=15,weight=500,space=400)=>{
      const n=Array.from(value).reduce((a,c)=>a+(c.charCodeAt(0)>255?1:.56),0)
      const fit=n*size>space?{textLength:space,lengthAdjust:'spacingAndGlyphs'}:{}
      add('text',{x,y,fill,'text-anchor':anchor,'font-size':size,'font-weight':weight,...fit},value)
    }
    const arrow=(x,y,u,v,color=hues[0])=>{
      const a=Math.atan2(v-y,u-x)
      line(x,y,u,v,color,2.5)
      for(const d of [-.52,.52])line(u,v,u-9*Math.cos(a+d),v-9*Math.sin(a+d),color,2.5)
    }
    if(s.type==='plot'){
      kind='曲線圖'
      const series=list(s.series,1,4)
      const points=series.flatMap((a,i)=>{
        legend.push(label(a.name))
        const pts=list(a.points,2,100)
        pts.forEach((p,j)=>{
          list(p,2,2);p.forEach(num)
          need(!j || p[0]>=pts[j-1][0])
        })
        return pts
      })
      const axis=k=>ticks(Math.min(...points.map(p=>p[k])),Math.max(...points.map(p=>p[k])))
      const xs=axis(0),ys=axis(1),xLabel=label(s.xLabel),yLabel=label(s.yLabel)
      const X=x=>68+(x-xs[0])/(xs.at(-1)-xs[0])*422
      const Y=y=>232-(y-ys[0])/(ys.at(-1)-ys[0])*196
      text(8,17,yLabel,muted,'start',15,600)
      text(279,279,xLabel,muted,'middle',15,600)
      for(const n of ys){
        line(68,Y(n),490,Y(n),grid,1.2)
        text(56,Y(n)+5,fmt(n),muted,'end',14,500,52)
      }
      for(const n of xs){
        line(X(n),36,X(n),232,grid,1,'3 5')
        text(X(n),254,fmt(n),muted,'middle',14,500,Math.min(57,400/(xs.length-1)))
      }
      line(68,36,68,232,muted,1.4);line(68,232,490,232,muted,1.4)
      series.forEach((a,i)=>{
        path(a.points.map(([x,y],j)=>(j?'L':'M')+X(x)+' '+Y(y)).join(' '),hues[i],3)
        if(a.points.length<=24)for(const [x,y] of a.points)circle(X(x),Y(y),3.7,paper,hues[i],2.2)
      })
      description=series.map(a=>a.name+'：'+a.points.map(p=>p.join(', ')).join(' / ')).join('。')
    }else if(s.type==='timing'){
      kind='時序圖'
      const rows=list(s.signals,1,8)
      const count=rows[0][1]?.length
      need(count>=2 && count<=40)
      height=43+rows.length*53;width=Math.max(width,105+count*20)
      const step=(width-104)/count
      for(let i=0;i<=count;i++){
        line(86+i*step,28,86+i*step,height-10,grid,1.3,'3 4')
        if(i<count)text(86+(i+.5)*step,18,String(i+1),muted,'middle',13)
      }
      rows.forEach((row,i)=>{
        const [name,bits]=list(row,2,2)
        label(name,20);need(typeof bits==='string'&&/^[01xz]+$/i.test(bits)&&bits.length===count)
        const y=37+i*53,c=hues[i%4]
        text(75,y+20,name,ink,'end',15,600,70)
        let last=null
        Array.from(bits.toLowerCase()).forEach((bit,j)=>{
          const x=86+j*step,n=y+(bit==='1'?0:bit==='0'?29:14.5)
          if(last!==null && last!==n)line(x,last,x,n,c,2.8)
          if(bit==='x'){
            line(x,y,x+step,y+29,c);line(x,y+29,x+step,y,c);last=null
          }else{line(x,n,x+step,n,c,2.8,bit==='z'?'4 4':undefined);last=n}
        })
      })
      description=rows.map(r=>r.join(' ')).join('。')
    }else if(s.type==='flow'){
      kind='流程圖'
      const steps=list(s.steps,2,8).map(v=>label(v,42))
      height=steps.length*59+4
      steps.forEach((v,i)=>{
        const y=i*59+11
        if(i)arrow(260,y-19,260,y-3,muted)
        rect(40,y,440,39,'var(--chart-soft)',grid,10)
        circle(65,y+19.5,13,hues[0]);text(65,y+24,String(i+1),paper,'middle',13,700)
        text(92,y+25,v,ink,'start',16,600,370)
      })
      description=steps.join(' → ')
    }else if(s.type==='sketch'){
      kind='示意圖';width=480;height=280
      for(const row of list(s.items,1,80)){
        const [type,x,y,a,b]=list(row,4,5)
        need(num(x)>=0&&x<=width&&num(y)>=0&&y<=height)
        if(type==='text')text(x,y,label(a,42),ink,'middle',16,550,Math.min(430,Math.max(30,2*Math.min(x,width-x))))
        else if(type==='circle'){need(num(a)>0&&a<=240);circle(x,y,a,'none',hues[1],2.4)}
        else{
          need(num(a)>=0&&a<=width&&num(b)>=0&&b<=height)
          if(type==='line')line(x,y,a,b,ink,2)
          else if(type==='arrow')arrow(x,y,a,b)
          else if(type==='rect')rect(Math.min(x,a),Math.min(y,b),Math.abs(a-x),Math.abs(b-y),'var(--chart-soft)',hues[0])
          else throw Error()
        }
      }
    }else if(s.type==='circuit'){
      kind='電路圖'
      const parts=list(s.parts,1,42),labels=list(s.labels||[],0,20),coords=[]
      const xy=(x,y)=>{
        need([x,y].every(v=>Number.isInteger(v)&&v>=0&&v<=12));coords.push([x,y])
      }
      for(const p of parts){
        list(p,3,6);xy(p[1],p[2])
        if(p[0]==='GND'){need(p.length===3);continue}
        need(['wire','R','L','C','I','V','D'].includes(p[0]))
        xy(p[3],p[4]);need((p[1]===p[3])!==(p[2]===p[4]))
        if(p[5])label(p[5],24)
      }
      for(const [x,y,v] of labels){xy(x,y);label(v,22)}
      const left=Math.min(...coords.map(p=>p[0])),top=Math.min(...coords.map(p=>p[1]))
      const dx=Math.max(...coords.map(p=>p[0]))-left,dy=Math.max(...coords.map(p=>p[1]))-top
      const sx=Math.max(78,330/(dx||1)),sy=Math.max(76,132/(dy||1))
      width=Math.max(380,dx*sx+175);height=Math.max(156,dy*sy+108)
      const X=x=>68+(x-left)*sx+(width-dx*sx-175)/2,Y=y=>47+(y-top)*sy
      const nodes=new Map()
      const terminal=(x,y)=>nodes.set(x+','+y,[x,y])
      for(const [type,x1,y1,x2,y2,name] of parts){
        const x=X(x1),y=Y(y1);terminal(x,y)
        if(type==='GND'){
          line(x,y,x,y+18);for(let j=0;j<3;j++)line(x-14+5*j,y+18+6*j,x+14-5*j,y+18+6*j)
          continue
        }
        const u=X(x2),v=Y(y2),mx=(x+u)/2,my=(y+v)/2
        terminal(u,v)
        if(type==='wire')line(x,y,u,v)
        else{
          const half=Math.hypot(u-x,v-y)/2,deg=Math.atan2(v-y,u-x)*180/Math.PI
          const drawings={
            R:'M-24 0 L-20 -8 -12 8 -4 -8 4 8 12 -8 20 8 24 0',
            C:'M-24 0 H-5 M-5 -15 V15 M5 -15 V15 M5 0 H24',
            L:'M-24 0 a6 8 0 0 1 12 0 a6 8 0 0 1 12 0 a6 8 0 0 1 12 0 a6 8 0 0 1 12 0',
            D:'M-24 0 H-10 M-10 -12 V12 L10 0 Z M10 -12 V12 M10 0 H24',
            I:'M-24 0 H-17 M17 0 H24 M-10 0 H10 M4 -5 L10 0 4 5',
            V:'M-24 0 H-17 M17 0 H24'
          }
          if(type==='I'||type==='V')circle(mx,my,17,paper,hues[0],2)
          const transform='translate('+mx+' '+my+') rotate('+deg+')'
          add('path',{d:'M-'+half+' 0 H-24 M24 0 H'+half,transform,stroke:ink,'stroke-width':2,fill:'none'})
          add('path',{d:drawings[type],transform,stroke:hues[0],'stroke-width':2.6,fill:'none'})
          if(type==='V'){
            const a=(u-x)/(2*half),b=(v-y)/(2*half)
            text(mx-a*8,my-b*8+5,'+',ink,'middle',14);text(mx+a*8,my+b*8+5,'−',ink,'middle',14)
          }
        }
        if(name)text(mx+(x===u?25:0),my+(x===u?5:-23),name,ink,x===u?'start':'middle',16,600,x===u?78:Math.max(70,Math.abs(x-u)-16))
      }
      for(const [x,y] of nodes.values())circle(x,y,3.5,ink)
      for(const [x,y,v] of labels)text(X(x),Y(y)-13,v,hues[1],'middle',15,600,94)
      description=parts.map(p=>p.join(' ')).join('。')
    }else return null
    return {title,type:s.type,kind,width,height,marks,legend,description}
  }catch{return null}
}
