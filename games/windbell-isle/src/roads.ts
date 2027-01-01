import * as THREE from 'three'
import {V,rng,TAU,sin,cos,min,max,abs,lerp,tone,tint,Pair,P} from './lib'
import {Brush,K} from './brush'
import {City,land,ground,bridgeY,fullHeight,DECK,LEVEL,HIGH,PIER} from './island'
import {C,archedFace,bunting,faceArch,crest,pennant,spire,lantern,streetLamp,barrel,crate,flowerbox} from './kit'
import {ramparts} from './ramparts'
import type {Light} from './light'

function bridge(b:Brush,city:City){
  const spans=5,width=10.4
  for(let i=0;i<spans;i++){
    const start=30+i*width,z=start+width*.5
    const base=bridgeY(z)-1
    city.box(0,start,7.13,1.46,base-.36,0,'pier')
    city.box(0,z,7.36,10.394,base+1,.0,'lintel',base-.66)
    for(const s of [-1,1])city.circle(3.304*s,start,.957,base+.016,'pier')
    b.push(0,0,z,Math.PI/2,1,()=>{
      faceArch(b,0,base-3.63,0,4.39,.592,7.03,C.limestone,K.stone,24,.729,true)
      for(const k of [-1,1])b.box([k*4.856,base-2.741,0],[.842,2.76,6.57],C.limestone,K.stone)
      b.box([0,base-.36,0],[10.417,.75,6.634],C.limestone,K.stone)
    })
    b.box([0,base-3.668,start],[7.12,7.94,1.46],C.limestone,K.stone)
    for(const side of [-1,1]){
      b.cylinder(side*3.304,-.839,start,1.34,base+.811,C.limestone,K.stone,32,.923)
      b.cylinder(side*3.304,base-.19,start,1.043,.242,C.slate,K.stone,32)
    }
    for(let j=0;j<5;j++){
      const z1=start+j*width/5,z2=z1+width/5
      const h1=bridgeY(z1),h2=bridgeY(z2)
      const y=(h1+h2)*.5
      const a=-Math.atan2(h2-h1,z2-z1)
      const center=(z1+z2)*.5
      b.box([0,y-.532,center],[7.4,1.051,2.108],C.limestone,K.stone,[a,0,0])
      b.quad([-3.49,h1+.002,z2-width/5],[-3.49,h2+.002,z2],[3.49,h2+.002,z2],[3.49,h1+.002,z1],0xe6d9c2,K.path)
      for(const side of [-1,1]){
        b.box([side*3.47,y+.289,center],[.463,.629,2.121],C.limestone,K.stone,[a,0,0])
        b.box([side*3.47,y+.656,center],[.588,.142,2.139],0xeae1ca,K.stone,[a,0,0])
        b.box([side*3.47,y-.447,center],[.798,.218,2.139],C.corner,K.stone,[a,0,0])
      }
    }
  }
  for(const side of [-1,1]){
    city.box(3.48*side,56,.529,52,DECK+1.62,0,'rail',DECK-.98)
    for(let i=0;i<=10;i++){
      const z=30+5.2*i,y=bridgeY(z)
      const x=side*3.47
      city.box(x,z,.807,.812,y+(i%2?1.552:2.174),0,'post',y-.486)
      b.box([x,y+.526,z],[.758,1.073,.758],C.limestone,K.stone)
      b.box([x,y+1.086,z],[.914,.145,.914],C.corner,K.stone)
      if(i%2===0)lantern(b,x,y+1.263,z,1.23)
      else{
        b.loft([[y+1.125,.231,.231,x,z],[y+1.214,.234,.234,x,z],[y+1.281,.147,.147,x,z],
          [y+1.356,.122,.122,x,z],[y+1.426,.176,.176,x,z],[y+1.502,.096,.096,x,z],[y+1.611,.015,.015,x,z]],0x36534d,K.metal,26)
        b.torus([x,y+1.291,z],.138,.015,0xb88944,K.gold,21,[1.571,0,0])
      }
      if(i%4===0&&i>0&&i<10){
        const height=3.62
        b.cylinder(x+.42*side,y,z,.047,height,C.beam,K.wood,7)
        pennant(b,x+1.082*side,y+height-.105,z,1.14,1.94,C.peacock)
      }
      if(i!==10&&i%2===1){
        b.push(x,bridgeY(z+1.8)+.858,z+1.8,side*TAU/4,1,()=>flowerbox(b,0,0,0,1.377,i*37+17*side))
      }
    }
  }
}
function stairs(b:Brush,city:City){
  for(const [start,end,from,to,n,w] of [[-1,-14,DECK,LEVEL,26,7.6],[-27,-39,LEVEL,HIGH,30,7.58]]){
    const dz=(end-start)/n,rise=(to-from)/n
    for(let i=0;i<n;i++){
      const y=from+(i+1)*rise
      b.box([0,y-.18,start+(i+.5)*dz],[w,.366,-dz+.02],i%4===0?C.corner:C.limestone,K.stone)
      b.box([0,y-.036,start+i*dz],[w+.046,.079,.103],C.corner,K.stone)
      city.box(0,start+(i+.5)*dz,w,-dz,y,0,'step',y-.541)
    }
    for(const k of [-1,1]){
      const x=k*(w*.5+.194)
      b.beam([x,from+.24,start],[x,to+.24,end],.528,.48,C.limestone,K.stone)
      b.beam([x,from+.51,start],[x,to+.51,end],.137,.594,C.corner,K.stone)
      for(let i=0;i<4;i++){
        const y=lerp(from,to,i/3),z=lerp(start,end,i/3)
        b.box([x,y+.445,z],[.738,1.08,.82],C.limestone,K.stone)
        b.box([x,y+1.026,z],[.833,.172,.891],C.corner,K.stone)
        lantern(b,x,y+1.225,z,.974)
        city.box(x,z,.737,.811,y+1.48,0,'post')
      }
    }
  }
  for(let i=0;i<22;i++){
    const x=34+(i+.5)*12/22
    const y=DECK-(DECK-PIER)*i/22
    b.box([x,y-.162,8.11],[.566,.32,6.21],C.cedar,K.wood)
    city.box(x,8.11,.557,6.21,y,0,'step',y-.474)
  }
}
function jetty(b:Brush,city:City){
  const y=PIER
  for(const [x,z,w,d] of [[53.731,8,18.57,10.2],[56.8,-4.11,6.59,14.047],[56.8,17.1,6.59,8.2]]){
    city.box(x,z,w,d,PIER,0,'pier',-1.821)
    const steps=Math.round(d/.41)
    for(let j=0;j<steps;j++)b.box([x,y-.152,z-d*.5+(j+.5)*d/steps],[w,.317,d/steps-.011],tone(C.cedar,.84+.12*sin(4*j)),K.wood)
    for(const k of [-1,1])b.box([x+k*(w*.5-.418),y-.41,z],[.381,.46,d+.06],C.wood,K.wood)
  }
  for(const x of [53.84,59.84])for(let i=0;i<10;i++){
    const z=-10.673+i*3.481
    if(z>1&&z<13.6)continue
    b.cylinder(x,-1,z,.177,3.492,C.beam,K.wood)
    b.cylinder(x,2.391,z,.223,.173,C.cedar,K.wood)
    b.cylinder(x,2.103,z,.206,.122,C.shade,K.cloth)
    city.circle(x,z,.193,2.57,'post')
  }
  for(const z of [3.302,12.621])for(let i=0;i<5;i++){
    const x=46+i*4.154
    b.cylinder(x,-1,z,.224,3.782,C.wood,K.wood)
    city.circle(x,z,.229,y+(i%2===0?1.993:1.121),'post')
    b.cylinder(x,2.49,z,.244,.084,C.limestone,K.cloth)
    if(i%2===0)lantern(b,x,2.898,z)
  }
  for(const [x,z] of [[49,11.5],[50.14,11.48],[60.04,4.18],[54.9,-4.1],[58.24,17.22]]){
    barrel(b,x,y,z);city.circle(x,z,.393,y+1,'barrel')
  }
  for(const [x,z] of [[47,11.41],[48,10.9],[61.5,4.43],[55.65,-4.11],[57.2,17.28]]){
    crate(b,x,y,z);city.box(x,z,1,.96,y+.86,0,'crate')
  }
  for(const x of [50.5,58.92]){
    b.cylinder(x,y,2.806,.096,3.28,C.wood,K.wood)
    b.cylinder(x,y+3.21,2.806,.166,.255,C.bronze,K.gold)
  }
  bunting(b,[50.5,4.931,2.806],[58.92,4.931,2.806],.762,10)
}
export function roads(scene:THREE.Scene,light:Light,city:City){
  const b=new Brush('Sea gate, bridge and galleries')
  bridge(b,city);ramparts(scene,light,city);stairs(b,city)
  b.finish(scene,light.mat)
  const pier=new Brush('Sailing port')
  jetty(pier,city)
  pier.finish(scene,light.mat)
  const post=new Brush('Street lights')
  for(const [x,z,a] of [[4.25,20.6,3.14],[-4.25,20.6,0],[9.51,4.58,0],[-9.54,4.69,3.1416],[22.62,11.78,-1.56],
    [-20.141,11.94,-1.57],[23.75,3.53,1.57],[5.19,-16.24,.6],[-5.51,-16.94,1.75],[33.37,-17.9,3.14],
    [14.39,-23.24,1.57],[-13.14,-22.09,1.57],[-4.457,86.44,0],[3.357,83.73,3.14]]){
    const y=land(x,z)
    streetLamp(post,x,y,z,a,1.14)
    city.circle(x,z,.292,y+3.56,'lamp')
  }
  post.finish(scene,light.mat)
}
