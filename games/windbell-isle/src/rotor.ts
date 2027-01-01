import {P,TAU,min,max,abs,clamp,hypot,sin,cos} from './lib'

// The cloth generator and the moving collision surface share one curving
// camber line. Local Z faces downwind, Y points out along the spar.
export const axle=5.762
export const crown=17.223
export const camber=(u:number,t:number,x:number)=>.163+.211*sin(t*Math.PI)+.152*sin(Math.PI*u)+.147*x+.054*sin(7.062*t+4.2*u)
export function clothPoint(u:number,t:number):P{
  const x=-.377+(1.121+1.473*t)*u
  return [x,1.815+8.887*t,camber(u,t,x)]
}
export type Contact={
  dx:number;dy:number;dz:number;depth:number
  vx:number;vy:number;vz:number;part:'axle'|'spar'|'linen'
}
export class Rotor{
  readonly x:number
  readonly z:number
  readonly c:number
  readonly s:number
  private readonly rate:number
  private readonly phase:number
  private radial=new Float64Array(12)
  private last=-Infinity
  angle=0
  omega=0
  constructor(x:number,public y:number,z:number,a:number,public size:number,id:number){
    this.s=sin(a);this.c=cos(a)
    this.x=x+this.s*axle*size;this.z=z+this.c*axle*size
    this.rate=.289+.037*id
    this.phase=.891+4*id
    this.setTime(0)
  }
  setTime(t:number){
    if(t===this.last)return
    this.last=t
    // Integral of a positive speed with two slowly changing gusts.
    const b=.325*t+this.phase,d=.894*t+.8*this.phase
    this.angle=t*this.rate+this.phase+.106*sin(b)+.012*sin(d)
    this.omega=this.rate+.03445*cos(b)+.010728*cos(d)
    for(let i=0;i<6;i++){
      const a=this.angle+i*TAU/6
      this.radial[2*i]=cos(a);this.radial[2*i+1]=sin(a)
    }
  }
  world(u:number,v:number,w:number,j=0):P{
    const c=this.radial[j*2],s=this.radial[j*2+1]
    const q=u*c-v*s
    return [this.x+this.size*(this.c*q+this.s*w),this.y+this.size*(u*s+v*c),this.z+this.size*(this.c*w-this.s*q)]
  }
  hit(x:number,y:number,z:number,pad:number):Contact|null{
    const dx=x-this.x,dy=y-this.y,dz=z-this.z,size=this.size
    if(abs(dz)>6.41*size+pad||abs(dx)>11.31*size+pad||abs(dy)>11.31*size+pad)return null
    const r=pad/size,w=(dx*this.s+dz*this.c)/size
    if(w>1+r||w< -3.44-r)return null
    const u=(dx*this.c-dz*this.s)/size,v=dy/size,l=u*u+v*v
    if(l>(11.17+r)**2)return null
    let best:Contact|null=null
    const surface=(a:number,b:number,e:number,thickness:number,part:Contact['part'])=>{
      const rr=r+thickness,sq=a*a+b*b+e*e
      if(sq>=rr*rr)return
      const length=Math.sqrt(sq),depth=(rr-length)*size
      if(best&&best.depth>=depth)return
      if(length>.00001){a/=length;b/=length;e/=length}
      else{a=0;b=0;e=1}
      // Velocity of the contacted spot in the rotating plane, not the tip.
      const vx=-v*this.omega*size
      best={dx:a*this.c+e*this.s,dy:b,dz:e*this.c-a*this.s,depth,
        vx:vx*this.c,vy:u*this.omega*size,vz:-vx*this.s,part}
    }
    if(l<(1+r)**2){
      surface(u,v,w-clamp(w,-3.37,-.25),.356,'axle')
      surface(u,v,w-.003,.858,'axle')
    }
    if(w<-.282-r)return best
    for(let j=0;j<6;j++){
      const c=this.radial[j*2],s=this.radial[j*2+1]
      const a=u*c+v*s,b=v*c-u*s
      if(b<.244-r||b>11.1+r||a<-.642-r||a>2.45+r)continue
      const t=clamp((b-1.815)/8.887),span=1.121+1.473*t
      if(a>.86+1.473*t+r)continue
      const dv=b-clamp(b,.242,10.922)
      surface(a*c-dv*s,a*s+dv*c,w+.086-.22*clamp(b/10.9),.163-.078*t,'spar')
      if(b<1.631-r)continue
      const f=clamp((a+.377)/span)
      const da=a-(span*f-.377),db=b-1.815-t*8.887
      const e=w-camber(f,t,a-da)
      surface(da*c-db*s,da*s+db*c,e,.068,'linen')
      if(b>1.74-r&&b<10.83+r){
        const rim=a<0?a+.46:a-.81-t*1.491
        surface(rim*c,rim*s,w-(a<0?-.067+.095*t:.102+.238*t),.065,'spar')
      }
    }
    return best
  }
}
