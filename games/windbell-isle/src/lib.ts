import * as THREE from 'three'
export const TAU=Math.PI*2
export const {min,max,abs,pow,sin,cos,atan2,hypot,floor,ceil,sqrt,round}=Math
export const lerp=(a:number,b:number,f:number)=>a+(b-a)*f
export const clamp=(v:number,a=0,b=1)=>max(a,min(v,b))
export const smooth=(a:number,b:number,v:number)=>{const t=clamp((v-a)/(b-a));return t*t*(3-2*t)}
export const damp=(v:number,b:number,k:number,dt:number)=>lerp(v,b,1-Math.exp(-k*dt))
export const normAngle=(angle:number)=>atan2(sin(angle),cos(angle))
export const V=(x=0,y=0,z=0)=>new THREE.Vector3(x,y,z)
export type P=[number,number,number]
export type Pair=[number,number]
export const vec=(p:P)=>V(...p)
export const arr=(v:THREE.Vector3)=>[v.x,v.y,v.z] as P
export const point=(x:number,z:number,a:number,u:number,v:number):Pair=>[x+u*cos(a)+v*sin(a),z-u*sin(a)+v*cos(a)]
export function rng(seed:number){
  return function(){
    seed=(seed+0x6D2B79F5)|0
    let t=Math.imul(seed^(seed>>>15),1|seed)
    t=(t+Math.imul(t^(t>>>7),61|t))^t
    return ((t^(t>>>14))>>>0)/4294967296
  }
}
const seeds=Float32Array.from({length:65536},rng(629))
export function noise(x:number,y:number){
  const i=floor(x),j=floor(y)
  let a=x-i,b=y-j;a=a*a*(3-2*a);b=b*b*(3-2*b)
  const k=(i+j*487)&65535
  return lerp(lerp(seeds[k],seeds[(k+1)&65535],a),lerp(seeds[(k+487)&65535],seeds[(k+488)&65535],a),b)
}
export function fbm(x:number,z:number,levels=5){
  let v=0,w=.516
  for(let i=0;i<levels;i++){
    v+=w*noise(x,z)
    const t=x;x=1.8*x-1.21*z+12;z=1.8*z+1.21*t+68
    w*=.495
  }
  return v
}
export function color(c:number):P{return [((c>>16)&255)/255,((c>>8)&255)/255,(c&255)/255]}
export function tone(c:number,k:number){
  const r=clamp(round(((c>>16)&255)*k),0,255),g=clamp(round(((c>>8)&255)*k),0,255),b=clamp(round((c&255)*k),0,255)
  return (r<<16)|(g<<8)|b
}
export const tint=(c:number,b:number,f:number)=>{
  const [x,y,z]=color(c),[r,g,u]=color(b)
  return (round(255*lerp(x,r,f))<<16)|(round(255*lerp(y,g,f))<<8)|round(255*lerp(z,u,f))
}
export function canvasTexture(w:number,h:number,paint:(c:CanvasRenderingContext2D)=>void){
  const a=document.createElement('canvas');a.width=w;a.height=h
  paint(a.getContext('2d')!)
  const t=new THREE.CanvasTexture(a)
  t.wrapS=t.wrapT=THREE.RepeatWrapping;t.anisotropy=4
  return t
}
