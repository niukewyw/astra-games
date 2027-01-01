import {Brush,K} from './brush'
import {P,TAU,rng,tone,tint,sin,cos,lerp,clamp,min,max,abs} from './lib'

export function bloom(b:Brush,p:P,r:number,az:number,pitch:number,hue:number,wind:number,petals=9){
  // A curved calyx surface. The material cuts a polar petal outline from it.
  const s=sin(az),c=cos(az),sp=sin(pitch),cp=cos(pitch)
  const vec=(u:number,v:number,z=0):P=>[c*u+s*(sp*v+cp*z),-cp*v+sp*z,-s*u+c*(sp*v+cp*z)]
  const at=(u:number,v:number,d:number):P=>{
    const [x,y,z]=vec(u*r,v*r,d*r)
    return [p[0]+x,p[1]+y,p[2]+z]
  }
  const center=b.vertex(at(0,0,.017),vec(0,0,1),hue,K.petal,.93,petals*4,0,wind)
  const slices=12
  for(let i=0;i<slices;i++){
    const t=i*TAU/slices,q=sin(t),a=cos(t)
    const f=.173+.151*sin(3*t+az)+.089*sin(t*5)
    const n=vec(-q*f,-a*f,1.)
    const j=b.vertex(at(q*1.096,a*1.096,f),n,hue,K.petal,1,petals*4+1.096*q,1.096*a,wind)
    if(i>0)b.indices.push(center,j-1,j)
  }
  b.indices.push(center,center+slices,center+1)
}

export function leaflet(b:Brush,p:P,a:number,d:number,y:number,width:number,c:number,wind=0){
  const [x,h,z]=p,s=sin(a),k=cos(a)
  const vec=(r:number,v:number,w:number):P=>[x+d*r*s+k*w,h+y*r+v,z+d*r*k-s*w]
  const stem=vec(0,0,0),tip=vec(1,0,0),n:P=[-.176*s,.858,-.176*k]
  const mid=b.vertex(vec(.516,.156*d,0),n,tone(c,1.076),K.leaves,.952,.5,.5,wind*.51)
  b.vertex(stem,n,tone(c,.641),K.leaves,.859,.5,0,0)
  for(const side of [-1,1]){
    const n1:P=[side*k*.291-.32*s,.88,-side*s*.291-.32*k]
    const n2:P=[side*k*.222+.14*s,.931,-side*s*.222+.14*k]
    const o=b.vertex(vec(.353,.104*d,side*width),n1,c,K.leaves,.96,0,.35,wind*.38)
    b.vertex(vec(.67,.076*d,side*width*.843),n2,tone(c,1.031),K.leaves,.98,0,.67,wind*.691)
    b.vertex(tip,n2,tone(c,1.106),K.leaves,.99,.5,1,wind)
    b.indices.push(mid,mid+1,o,mid,o,o+1,mid,o+1,o+2)
  }
}
export function trailing(b:Brush,start:P,length:number,seed:number,flowers=false){
  const r=rng(seed),[x,y,z]=start
  const lateral=.095+length*.089,phase=r()*TAU
  const v=(t:number):P=>[x+lateral*sin(t*5.041+phase)*t,y-length*t,z+.09*sin(t*6.71+phase)+.019]
  b.path([v(0),v(.22),v(.5),v(.714),v(1)],.009,0x675434,K.bark,4,9,.0026)
  const steps=Math.ceil(14*length)
  for(let i=0;i<steps;i++){
    const t=i/steps,a=(i%2?-1:1)*(.581+r()*1.262)
    const d=(.06+.156*r())*(1-t*.514)
    const c=tint(0x2d482c,0x92a039,r())
    const p=v(t)
    leaflet(b,p,a,d,-.063-r()*.078,d*.342,c,t*.042)
    if(flowers&&r()>.793){
      bloom(b,[p[0]+.1*sin(a),p[1]-.025,p[2]+.103],.043+r()*.022,a*.42,.218+r()*.251,0xe7a695,.017,6)
    }
  }
}
export function flowerTrough(b:Brush,x:number,y:number,z:number,width:number,seed:number){
  const rand=rng(seed)
  const oak=0x8a5433,trim=0xb17848,metal=0x493e32
  b.box([x,y,z],[width,.225,.374],oak,K.wood)
  b.box([x,y+.107,z],[width+.044,.051,.384],trim,K.wood)
  b.box([x,y+.138,z],[width-.058,.018,.329],0x30241a,K.stone)
  for(const s of [-1,1]){
    b.box([x+s*width*.344,y-.021,z+.192],[.055,.247,.021],metal,K.metal)
    b.box([x+s*width*.344,y-.136,z],[.062,.071,.433],metal,K.metal)
    for(const k of [-1,1])b.orb([x+s*width*.344,y+k*.068,z+.206],[.011,.011,.011],0xae7c45,K.gold,0)
  }
  const main=[0xe76f70,0xffedc0,0xf8a842,0xde4057,0x9b89ce,0xd23f32][Math.floor(rand()*6)]
  const foliage=[0x617532,0x465f2f,0x668044,0x899543,0x88903d]
  const count=Math.ceil(width/.139)
  for(let i=0;i<count;i++){
    const xx=x-width*.447+width*.894*(i+.163*rand())/count
    const zz=z+(rand()-.38)*.242
    const h=y+.229+.163*rand()
    const root:P=[xx,y+.127,zz]
    for(let j=0;j<11;j++){
      const a=rand()*TAU,d=.059+.137*rand()
      const leaf=foliage[Math.floor(rand()*foliage.length)]
      leaflet(b,[xx,y+.14+rand()*.047,zz],a,d,.181*rand()-.037,d*.271,leaf,.027)
    }
    for(let j=0;j<3;j++){
      const a=rand()*TAU,s=.099*rand()
      const p:P=[xx+s*sin(a),h+.056*rand(),zz+s*cos(a)]
      const c=rand()>.247?main:tint(main,0xfff8e9,rand()*.81)
      b.pole(root,p,.004,.0026,0x809445,K.leaves,4,false)
      bloom(b,p,.041+rand()*.045,a*.893-2.474,.268+rand()*1.016,tone(c,.87+.183*rand()),.016,7)
    }
  }
  for(let i=0;i<3;i++)trailing(b,[x+(rand()-.5)*width*.773,y+.187,z+.202],.19+rand()*.347,seed+i*712)
}
