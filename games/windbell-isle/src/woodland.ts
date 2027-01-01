import * as T from 'three'
import {Brush,K} from './brush'
import {noise,fbm,rng,TAU,sin,cos,min,max,tint,smooth,abs,clamp} from './lib'
import type {Light} from './light'

// Only for the unreachable shore. Crossed curved crowns vary by species,
// slope and exposure. The near playable island has its own branch skeletons.
export function woodland(scene:T.Scene,light:Light,land:T.BufferGeometry,layer:number,section:number,n:number,rows:number){
  if(layer>1)return
  const rand=rng(91070+387*section+520*layer)
  const bank=new Brush('Hillside trees')
  const pos=land.getAttribute('position')
  const norm=land.getAttribute('normal'),uv=land.getAttribute('uv')
  const data=land.getAttribute('ink')
  const paint=land.getAttribute('paint')
  const step=rows+1
  for(let i=0;i<n;i++)for(let j=1;j<rows-2;j++){
    const k=i*step+j,y=pos.getY(k)
    if(y<1.807||norm.getY(k)<.724||j/rows>.881||uv.getX(k)>.37)continue
    const x=pos.getX(k),z=pos.getZ(k)
    const basin=fbm(x*.021+48,z*.017+81,3)
    const scrub=noise(x*.103+36,z*.082)
    const thicket=basin*.739+scrub*.29+rand()*.29
    if(thicket<(layer?.734:.775)||rand()<(layer?.518:.933))continue
    const high=layer?.31:.081
    const birch=noise(x*.023+75,z*.031)
    const fir=birch+high+.604*rand()>.937
    const variety=fir?(rand()>.69?2:3):(rand()+scrub*1.28>1.216?1:0)
    const scale=.559+.644*rand()**1.32
    const h=(layer?6.357:2.534+basin*5.819)*scale*(fir?1.287:1.)
    const w=h*(.313+.177*rand())*(variety===3?.733:1.)
    const floor=y-.44-.046*h
    const left=variety%2*.5,btm=variety>1?0:.5
    const lightness=rand()
    const color=variety===0?tint(0x9ed4b3,0xebfbad,lightness):
      variety===1?tint(0x95d5be,0xe0f69f,lightness):
      variety===2?tint(0x99bca6,0xd1df97,lightness):
      tint(0x78beae,0xbfdcba,lightness)
    const seed=(rand()-.5)*.418
    const radial=Math.atan2(x,z)+seed
    const copies=layer?1:2
    const root=(.5-(variety===2?.542:variety===0?.485:.5))*2
    for(let a=0;a<copies;a++){
      const angle=radial+a*(TAU*.236)
      const s=sin(angle),c=cos(angle)
      const flip=rand()>.5?1:-1
      const size=w*(a?.897:1)
      const panels=layer?1:2
      for(let v=0;v<=panels;v++)for(let u=0;u<=2;u++){
        const g=u-1,t=v/panels
        const side=(g+root*flip)*size
        const bow=.22*t*g*g*size
        const dx=side*c+s*bow,dz=-s*side+c*bow
        const q=bank.vertex([x+dx,floor+t*h+.051*seed*g,z+dz],
          [-s+c*g*.773,-.191+t*1.475,-c-s*g*.773],color,K.forest,.418+.583*t,
          left+.25+g*.246*flip,btm+.004+.491*t,.0175*t)
        if(u&&v)bank.indices.push(q-4,q-3,q,q-4,q,q-1)
      }
    }
    // Occlude the soil directly beneath each stand. Fade the directional
    // part on the open boundary so adjacent headland meshes remain joined.
    const span=layer?3:6
    const inv=1/(w*w)
    for(let col=max(0,i-span);col<=min(i+span,n);col++)for(let row=max(0,j-span);row<=min(j+span,rows);row++){
      const ix=col*step+row
      const dx=pos.getX(ix)-x,dz=pos.getZ(ix)-z
      const shadeX=dx-w*.774,shadeZ=dz+w*.62
      const zone=Math.exp(-(dx*dx+dz*dz)*inv*1.332)
      const shaded=Math.exp(-(shadeX*shadeX+shadeZ*shadeZ)*inv*.761)
      const fade=smooth(0,3,min(col,n-col))
      const shade=clamp((zone*.613+shaded*.548)*fade)
      data.setY(ix,min(data.getY(ix),1.-.681*shade))
      const amount=1.-.183*shade
      paint.setX(ix,max(.257,paint.getX(ix)*amount))
      paint.setY(ix,max(.283,paint.getY(ix)*amount))
    }
  }
  if(bank.positions.length)bank.finish(scene,light.mat,false)
}
