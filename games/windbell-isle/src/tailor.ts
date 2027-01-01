// Curved cloth panels. Every pattern piece is tessellated in material space,
// including edge bindings and topstitching, before attachment to the rig.
import {Brush,K,Ring} from './brush'
import {V,arr,vec,lerp,max,min,clamp,TAU,P,sin,cos,smooth,rng} from './lib'
export type Cut=(u:number,v:number,lift?:number)=>P
export function cloth(b:Brush,p:Cut,c:number,k=K.costume,m=28,n=14,lo=0,hi=1,start=0,end=1,lift=0){
  for(let i=0;i<=n;i++)for(let j=0;j<=m;j++){
    const x=lerp(lo,hi,j/m),y=lerp(start,end,i/n)
    const center=p(x,y,lift)
    const u=vec(p(min(hi,x+.00091),y,lift)).sub(vec(p(max(lo,x-.00091),y,lift)))
    const v=vec(p(x,min(end,y+.00091),lift)).sub(vec(p(x,max(start,y-.00091),lift)))
    const normal=arr(u.cross(v).normalize())
    const idx=b.vertex(center,normal,c,k,1,x,y)
    if(i&&j)b.indices.push(idx-m-2,idx-m-1,idx,idx-m-2,idx,idx-1)
  }
}
type Alter=(a:number,y:number,t:number)=>[number,number,number]
const mix4=(a:number,b:number,c:number,d:number,t:number)=>lerp(b,c,t*t*(3-2*t))+t*(1-t)*.5*((1-t)*(c-a)-t*(d-b))
export function tailor(rows:Ring[],alter?:Alter):Cut{
  const hi=rows.length-1
  const data=rows.map(([y,x,z,dx=0,dz=0])=>[y,x,z,dx,dz])
  return (u,v,h=0)=>{
    const t=clamp(v)*hi,k=min(hi-1,Math.floor(t)),a=u*TAU
    const m=data[max(0,k-1)],x=data[k],y=data[k+1],z=data[min(hi,k+2)]
    const f=(i:number)=>mix4(m[i],x[i],y[i],z[i],t-k)
    const cy=f(0)
    const [r,d,w]=alter?alter(a,cy,v):[0,0,0]
    return [f(3)+(f(1)+r+h)*sin(a),cy+d,f(4)+(f(2)+r+h)*cos(a)+w]
  }
}
export function piping(b:Brush,p:Cut,u:number,v:number,x:number,y:number,r:number,c:number,k=K.leather,n=16,h=.002){
  const seg=max(3,Math.round(n*.513))
  const a=Array.from({length:seg+1},(_,i)=>p(lerp(u,x,i/seg),lerp(v,y,i/seg),h))
  b.path(a,r,c,k,5,n)
}
export function stitch(b:Brush,p:Cut,u:number,v:number,x:number,y:number,c:number,count=16,h=.003){
  for(let i=0;i<count;i++){
    const a=i/count,q=(i+.63)/count
    b.pole(p(lerp(u,x,a),lerp(v,y,a),h),p(lerp(u,x,q),lerp(v,y,q),h),.00074,.00074,c,K.costume,3,false)
  }
}
export function buckle(b:Brush,pos:P,w:number,h:number,c:number,yaw=0,zRot=0){
  b.local(pos,[0,yaw,zRot],[1,1,1],()=>{
    const path:P[]=[]
    const radius=Math.min(.0078,.36*h),x=w*.5-radius,y=h*.5-radius
    for(let q=0;q<4;q++)for(let j=0;j<=4;j++){
      const a=(q+j/4)*TAU/4
      path.push([(q===0||q===3?x:-x)+radius*cos(a),(q<2?y:-y)+radius*sin(a),0])
    }
    path.push(path[0])
    b.path(path,.00267,c,K.gold,7,26)
    b.pole([-.006,-.5*h,.001],[-.006,.5*h,.001],.002,.002,c,K.gold,7)
    b.pole([-.006,0,.001],[.456*w,0,.003],.0026,.0014,c,K.gold,7)
  })
}
export function ribbonBand(b:Brush,points:P[],r:number,c:number,k=K.leather){
  // Build the strip and its two raised seams along a curved centerline.
  const curve=new THREE.CatmullRomCurve3(points.map(vec))
  const path:Cut=(u,t,h=0)=>{
    const center=curve.getPoint(t)
    const v=curve.getTangent(t)
    const outward=V(center.x*.7,0,center.z*1.459)
    const side=v.clone().cross(outward).normalize()
    const n=side.clone().cross(v).normalize()
    return arr(center.addScaledVector(side,(2*u-1)*r).addScaledVector(n,h+.0032*sin(u*3.14159)))
  }
  cloth(b,path,c,k,6,32)
  for(const x of [.042,.958]){
    piping(b,path,x,0,x,1,.00146,0x412b21,k,32,.001)
    stitch(b,path,x*.874+.064,0,x*.874+.064,1,0xb9996d,49,.0014)
  }
}
import * as THREE from 'three'
