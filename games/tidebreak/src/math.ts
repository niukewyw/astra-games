export const T = Math.PI * 2
export const clamp = (v:number, a=0, b=1) => Math.min(b, Math.max(a,v))
export const mix = (a:number,b:number,t:number) => a+(b-a)*t
export const damp = (x:number, goal:number,rate:number,dt:number) => mix(x,goal,1-Math.exp(-dt*rate))
export const smooth = (lo:number,hi:number,v:number) => {
  const t=clamp((v-lo)/(hi-lo))
  return t*t*(3-2*t)
}
export function random(seed:number) {
  return function(){
    seed=(seed+0x6D2B79F5)|0
    let t=Math.imul(seed^(seed>>>15),1|seed)
    t=(t+Math.imul(t^(t>>>7),61|t))^t
    return ((t^(t>>>14))>>>0)/4294967296
  }
}

const table=Float32Array.from({length:65536},random(78))
export function noise(x:number,y=0) {
  const ix=Math.floor(x), iy=Math.floor(y)
  let a=x-ix,b=y-iy
  a=a*a*(3-2*a)
  b=b*b*(3-2*b)
  const j=(ix+453*iy)&65535
  return mix(mix(table[j],table[(j+1)&65535],a),
             mix(table[(j+453)&65535],table[(j+454)&65535],a),b)
}
export function fbm(x:number,y:number, count=5){
  let v=0, amplitude=.51
  for(let i=0;i<count;i++){
    v+=noise(x,y)*amplitude
    const t=x
    x=1.64*x-1.22*y+73.14
    y=1.22*t+1.64*y+27.91
    amplitude*=.504
  }
  return v
}
export function formatTime(value:number){
  if(!Number.isFinite(value)||value<0) return '––:––.––'
  const c=Math.floor(value*100+.00001)
  const pad=(v:number)=>String(v).padStart(2,'0')
  return pad(Math.floor(c/6000))+':'+pad(Math.floor(c/100)%60)+'.'+pad(c%100)
}
export const pad=(v:number)=>String(v).padStart(2,'0')
