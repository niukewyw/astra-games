import {Brush,K} from './brush'
import {arr,vec,min,max,sin,cos,clamp,lerp,P,tone} from './lib'
type Cut=(u:number,v:number)=>P
type Tension=(u:number,v:number)=>number
// Design in normalized material coordinates. All the selvages, seams and
// dyed designs follow the deformed cloth, including at steep camera angles.
export function sheet(b:Brush,p:Cut,c:number,k:number,n:number,m:number,weight:Tension=()=>0,albedo?:(u:number,v:number)=>number){
  for(let i=0;i<=m;i++)for(let j=0;j<=n;j++){
    const u=j/n,v=i/m
    const a=vec(p(min(1,u+.001),v)).sub(vec(p(max(0,u-.001),v)))
    const d=vec(p(u,min(1,v+.001))).sub(vec(p(u,max(0,v-.001))))
    const normal=arr(a.cross(d).normalize())
    const idx=b.vertex(p(u,v),normal,albedo?albedo(u,v):c,k,.983,u,v,weight(u,v))
    if(i&&j)b.indices.push(idx-n-2,idx-n-1,idx,idx-n-2,idx,idx-1)
  }
}
export function flutter(b:Brush,x:number,y:number,z:number,w:number,h:number,c:number,side=1){
  const p:Cut=(u,v)=>{
    const free=.912-.167*cos(u*4.76)-.383*u**4
    const arc=.211*h*u*sin(9.731*u+2*v+z+x*.816)
    return [x+side*w*u,y-h*(free*(v-.5)+.127*u+.054*u*sin(u*9)),z+arc-.131*w*u]
  }
  sheet(b,p,c,K.flag,21,6,(u,v)=>.316*h*(.36+.79*v)*u**1.28)
}
export function standard(b:Brush,x:number,y:number,z:number,w:number,h:number,c:number){
  const p:Cut=(u,v)=>{
    const a=Math.abs(u-.5)*2
    const end=.852+.148*(1-a)
    const rip=.013*w*sin(u*44+v*4.7)
    const pleat=sin(19.61*u+.69*v)*.041*w*(.353+.614*v)
    const fold=.021*w*sin(7.24*u+2.471*v)
    return [x+w*((u-.5)*(.995-.056*v)+.026*v*v),y-h*v*end+fold*v*.543,z+.047+pleat+fold+rip+.025*h*v*v]
  }
  sheet(b,p,c,K.sail,32,27,(u,v)=>v*v*.036*h)
  for(let j=0;j<6;j++){
    const q=p(.039+.922*j/5,0)
    b.torus([q[0],y+.002,z+.021],.078,.011,0x987047,K.gold,14,[0,Math.PI/2,0])
  }
}
export function garland(b:Brush,a:P,end:P,sag:number,num:number,colors:number[]){
  const p=(t:number):P=>[lerp(a[0],end[0],t),lerp(a[1],end[1],t)-sag*t*(1-t)*4,lerp(a[2],end[2],t)]
  b.path([a,p(.25),p(.5),p(.75),end],.016,0x8d724d,K.rope,5,num*3)
  for(let j=0;j<num;j++){
    const t=(j+.5)/num
    const cut:Cut=(u,v)=>{
      const [x,y,z]=p(t+(u-.5)*(.838-.798*v)/num)
      return [x+v*v*.081,y-(.61+.156*sin(j*1.739))*v,z+v*.138*sin(4.*t+u*.731+j*2.411)+.017*sin(u*12+v)]
    }
    sheet(b,cut,tone(colors[j%colors.length],.937+.067*cos(j*3.17)),K.flag,4,7,(u,v)=>.119*v)
  }
}
