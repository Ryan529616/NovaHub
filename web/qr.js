// A QR code for a short address, drawn on this computer so the address goes nowhere else.
// ISO/IEC 18004: byte mode, error correction level M, versions 1 to 10 (up to 213 bytes).
const CHECK=[10,16,26,18,24,16,18,22,22,26],BLOCKS=[1,1,1,2,2,4,4,4,5,5]
const total=v=>{const n=Math.floor(v/7)+2;return Math.floor(((16*v+128)*v+64-(v>1?(25*n-10)*n-55:0)-(v>6?36:0))/8)}
const room=v=>total(v)-CHECK[v-1]*BLOCKS[v-1]
function times(a,b){let r=0;for(let i=7;i>=0;i--)r=r<<1^(r>>>7)*0x11d^(b>>>i&1)*a;return r}
function remainder(data,degree){
  const divisor=Array(degree).fill(0);divisor[degree-1]=1
  for(let i=0,root=1;i<degree;i++,root=times(root,2))for(let j=0;j<degree;j++)divisor[j]=times(divisor[j],root)^(divisor[j+1]||0)
  const out=Array(degree).fill(0)
  for(const byte of data){const f=byte^out.shift();out.push(0);divisor.forEach((d,i)=>{out[i]^=times(d,f)})}
  return out
}
function codewords(bytes,v){
  const bits=[],put=(value,n)=>{for(let i=n-1;i>=0;i--)bits.push(value>>>i&1)}
  put(4,4);put(bytes.length,v<10?8:16);for(const b of bytes)put(b,8)
  put(0,Math.min(4,room(v)*8-bits.length));put(0,(8-bits.length%8)%8)
  const data=[];for(let i=0;i<bits.length;i+=8)data.push(parseInt(bits.slice(i,i+8).join(''),2))
  for(let pad=0xec;data.length<room(v);pad^=0xfd)data.push(pad)
  const blocks=BLOCKS[v-1],short=blocks-total(v)%blocks,size=Math.floor(total(v)/blocks)-CHECK[v-1],parts=[]
  for(let i=0,at=0;i<blocks;i++){const part=data.slice(at,at+=size+(i<short?0:1));parts.push([part,remainder(part,CHECK[v-1])])}
  const weave=lists=>Array.from({length:Math.max(...lists.map(l=>l.length))},(_,i)=>lists.filter(l=>i<l.length).map(l=>l[i])).flat()
  return [...weave(parts.map(p=>p[0])),...weave(parts.map(p=>p[1]))]
}
const MASKS=[(x,y)=>(x+y)%2,(x,y)=>y%2,x=>x%3,(x,y)=>(x+y)%3,(x,y)=>(Math.floor(x/3)+Math.floor(y/2))%2,(x,y)=>x*y%2+x*y%3,(x,y)=>(x*y%2+x*y%3)%2,(x,y)=>((x+y)%2+x*y%3)%2]
function penalty(m){
  const n=m.length,lines=[...m,...m.map((_,x)=>m.map(row=>row[x]))].map(l=>l.map(Number).join(''))
  let score=0,dark=0
  for(const line of lines){
    for(const run of line.match(/0{5,}|1{5,}/g)||[])score+=run.length-2
    for(let i=0;i<=n-11;i++)if(['10111010000','00001011101'].includes(line.slice(i,i+11)))score+=40
  }
  for(let y=0;y<n;y++)for(let x=0;x<n;x++){
    dark+=m[y][x]
    if(x&&y&&m[y][x]===m[y-1][x]&&m[y][x]===m[y][x-1]&&m[y][x]===m[y-1][x-1])score+=3
  }
  return score+Math.floor(Math.abs(dark*20-n*n*10)/(n*n))*10
}
export function qr(text,mask){
  const bytes=[...new TextEncoder().encode(text)],v=CHECK.findIndex((_,i)=>4+(i<9?8:16)+bytes.length*8<=room(i+1)*8)+1
  if(!v)throw Error('Too long for a QR code')
  const n=17+4*v,grid=Array.from({length:n},()=>Array(n).fill(null))
  const set=(x,y,on)=>{if(x>=0&&y>=0&&x<n&&y<n)grid[y][x]=+!!on}
  for(let i=0;i<n;i++){set(6,i,i%2===0);set(i,6,i%2===0)}
  for(const [cx,cy] of [[3,3],[n-4,3],[3,n-4]])for(let y=-4;y<=4;y++)for(let x=-4;x<=4;x++){const d=Math.max(Math.abs(x),Math.abs(y));set(cx+x,cy+y,d!==2&&d!==4)}
  const count=v>1?Math.floor(v/7)+2:0,step=count?Math.floor((v*8+count*3+5)/(count*4-4))*2:0,at=[...Array(count).keys()].map(i=>i?n-7-(count-1-i)*step:6)
  at.forEach((cx,i)=>at.forEach((cy,j)=>{
    if(!i&&!j||!i&&j===count-1||i===count-1&&!j)return
    for(let y=-2;y<=2;y++)for(let x=-2;x<=2;x++)set(cx+x,cy+y,Math.max(Math.abs(x),Math.abs(y))!==1)
  }))
  const code=(data,generator,length)=>{let r=data;for(let i=0;i<length;i++)r=r<<1^(r>>>length-1)*generator;return data<<length|r}
  if(v>6){const bits=code(v,0x1f25,12);for(let i=0;i<18;i++){const a=n-11+i%3,b=Math.floor(i/3),on=bits>>>i&1;set(a,b,on);set(b,a,on)}}
  const format=k=>{
    const bits=code(k,0x537,10)^0x5412,bit=i=>bits>>>i&1
    for(let i=0;i<=5;i++)set(8,i,bit(i))
    set(8,7,bit(6));set(8,8,bit(7));set(7,8,bit(8))
    for(let i=9;i<15;i++)set(14-i,8,bit(i))
    for(let i=0;i<8;i++)set(n-1-i,8,bit(i))
    for(let i=8;i<15;i++)set(8,n-15+i,bit(i))
    set(8,n-8,1)
  }
  format(0)
  const free=grid.map(row=>row.map(x=>x===null)),words=codewords(bytes,v)
  let i=0
  for(let right=n-1;right>=1;right-=2){
    if(right===6)right=5
    for(let k=0;k<n;k++)for(const x of [right,right-1]){
      const y=(right+1&2)===0?n-1-k:k
      if(free[y][x]){set(x,y,i<words.length*8&&words[i>>>3]>>>7-i%8&1);i++}
    }
  }
  const plain=grid.map(row=>[...row]),made=(mask===undefined?[0,1,2,3,4,5,6,7]:[mask]).map(k=>{
    plain.forEach((row,y)=>row.forEach((on,x)=>{grid[y][x]=free[y][x]?on^+!MASKS[k](x,y):on}));format(k)
    return grid.map(row=>[...row])
  })
  return made.reduce((best,m)=>penalty(m)<penalty(best)?m:best)
}
// One path for an <svg>, with the empty border that a camera needs.
export function qrPath(text){
  const m=qr(text)
  return {size:m.length+8,path:m.flatMap((row,y)=>[...row.join('').matchAll(/1+/g)].map(r=>`M${r.index+4} ${y+4}h${r[0].length}v1h-${r[0].length}z`)).join('')}
}
