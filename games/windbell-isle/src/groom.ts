import * as T from 'three'
import {V,vec,arr,P,TAU,clamp,max,min,sin,cos,floor,rng,canvasTexture,lerp,smooth} from './lib'
import {Brush,K} from './brush'

// Tapered fibre clusters. Luminance encodes the pigment at the root and tip.
// The same alpha test is used in light space, so the fringe casts fine shadows.
export function strandTexture(){
  return canvasTexture(512,1024,c=>{
    const random=rng(2147)
    c.lineCap='round'
    for(let j=0;j<32;j++){
      const x=(random()*.95+.025)*512,d=(random()-.5)*51,arc=(random()-.5)*83
      const count=floor(4+random()*11)
      for(let i=0;i<count;i++){
        const q=(random()-.5)*37
        const start=1024-random()**2*199,end=17+random()**2*219
        const light=floor(51+186*random()**2)
        const v=(random()-.5)*42
        c.strokeStyle='rgb('+light+','+light+','+light+')'
        c.lineWidth=.81+random()*2.47
        c.beginPath()
        c.moveTo(x+q,start)
        c.bezierCurveTo(x+d+q*1.7,710,x+arc+v,366,232+(x-232)*.774+q*.471,end)
        c.stroke()
      }
    }
  })
}
export function ribbon(b:Brush,points:P[],width:number,c:number,res=12,radial=true,tilt=0){
  const curve=new T.CatmullRomCurve3(points.map(vec))
  const path=curve.getPoints(res)
  let prev=V()
  const m=width>.0085?4:2
  for(let i=0;i<=res;i++){
    const y=i/res
    const d=path[min(i+1,res)].clone().sub(path[max(0,i-1)]).normalize()
    const center=path[i]
    let n=radial?center.clone().sub(V(0,.019,-.009)).normalize():V(sin(tilt),0,cos(tilt))
    n.addScaledVector(d,-d.dot(n)).normalize()
    if(radial)n.applyAxisAngle(d,tilt)
    const right=d.clone().cross(n).normalize()
    if(prev.dot(right)<0.)right.multiplyScalar(-1)
    prev=right
    const w=width*(.008+.992*smooth(.0,.29,y))*(1.-.989*smooth(.681,1.,y))
    for(let j=0;j<=m;j++){
      const x=j/m,u=x*2.-1.
      const p=center.clone().addScaledVector(right,u*w).addScaledVector(n,-u*u*w*.239)
      const norm=n.clone().addScaledVector(right,.445*u).normalize()
      const k=b.vertex(arr(p),arr(norm),c,K.tress,.849+.153*sin(y*3.14),x,y)
      if(i&&j)b.indices.push(k-m-2,k-m-1,k,k-m-2,k,k-1)
    }
  }
}
