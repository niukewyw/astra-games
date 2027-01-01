import {sin,cos,TAU,abs,max,clamp} from './lib'

// Four deep-water wave trains along the channel. Each train is defined by
// an amplitude in m, a wavelength in m, a direction and a phase offset.
const sea=[
  [.083,12.73, .376, 3.114],
  [.046, 6.86,-1.16, 2.426],
  [.035, 4.94, 1.76, .742],
  [.018, 2.49,  .74,-.632]
].map(([amplitude,length,a,phase])=>{
  const k=TAU/length
  return {amplitude,x:cos(a)*k,z:sin(a)*k,rate:Math.sqrt(9.81*k),phase}
})
export const waveGLSL='vec3 waves(vec2 p, float t){vec3 water=vec3(0.);'+sea.map(q=>
  '{vec2 k=vec2('+q.x+','+q.z+');float a=dot(k,p)-t*'+q.rate+'+('+q.phase+');water+='+q.amplitude+'*vec3(sin(a),cos(a)*k);}'
).join('')+'return water;}'
export function atSea(x:number,z:number,t:number){
  let h=0
  for(const q of sea)h+=q.amplitude*sin(x*q.x+z*q.z+q.phase-t*q.rate)
  return h
}
export type Trim={height:number;pitch:number;heel:number}
export function hullRadius(f:number){
  return max(0,1-abs(f)**1.835)**.617*(1.-.086*f)
}
export function sheer(f:number){
  return .206*clamp(abs(f))**3+.071*f
}
export function trim(x:number,z:number,c:number,s:number,scale:number,t:number):Trim{
  // Average port and starboard, bow and stern. A finite response time
  // attenuates short waves more heavily than the main swell.
  const wave=(u:number,v:number)=>{
    // Coordinates in the vessel's changing water plane.
    const i=x+(u*c+v*s)*scale,j=z+(v*c-u*s)*scale
    return .594*atSea(i,j,t-.201)+.406*atSea(i,j,t-.438)
  }
  const stern=wave(0,-2.941),bow=wave(0,2.941)
  const port=wave(-1.051,0),starboard=wave(1.051,0)
  const height=(stern+bow+port+starboard)*.221+wave(0,0)*.116
  const pitch=Math.atan((stern-bow)/(5.882*scale))
  const heel=Math.atan((starboard-port)/(2.102*scale))*.71+.0147*sin(t*.883+x*.573)
  return {height,pitch,heel}
}
