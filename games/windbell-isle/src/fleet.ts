import * as T from 'three'
import {V,arr,abs,cos,sin,TAU,lerp,smooth,max,min,tone,tint,point,clamp,rng,P} from './lib'
import {Brush,K} from './brush'
import {hullRadius,sheer} from './tide'
import {City,Obstacle} from './island'
import {C,lantern} from './kit'
import {flutter,sheet} from './windcloth'
import type {Light} from './light'

// Beam, bow and deck are shared with the hull collider and the wave response.
// The boats are secured at their moorings. Only heave, heel and pitch are free.
const brass=0xa9793c,oak=0x754231,ebony=0x372525,wax=0x9c7942,canvas=0xf3e4c7
const claret=0x943024,sea=0x136669,blue=0x244969
const curveX=TAU*.25,flat:P=[curveX,0,0]
const fleet=[
  [65.492,6.814,.036,1.197,claret],
  [62.372,-5.571,.036,.971,sea],
  [74.413,-15.84,1.168,1.314,blue],
  [29.123,58.443,.978,1.071,sea],
  [-38.85,61.87,-.798,1.074,claret],
  [-73.83,49.46,.913,.931,blue],
  [101.613,29.331,-.531,1.366,sea]
]
const halfBeam=1.463,L=4.15
function shipwright(b:Brush,color:number,id:number,moored:boolean){
  const radians=Math.PI,rand=rng(8941+id*7231),trim=0xba7435,fast=0xc18e55
  const plank=(t:number,h:number,side:number,extra=0):P=>{
    const growth=1.-(1.-h)**1.734
    const x=halfBeam*hullRadius(t)*(.261+.739*growth)+extra
    return [side*x,lerp(-.561,1.116,h)+sheer(t),t*(L-.337*(1.-h))]
  }
  for(const side of [-1,1]){
    for(let j=0;j<12;j++){
      const lo=j/12,hi=(j+1)/12
      const c=j<3?ebony:j<8?tone(oak,.773+rand()*.29):j===8?trim:j===11?ebony:color
      // Each strake overlaps the one below it along its entire run.
      const m=32
      for(let i=0;i<=m;i++){
        const t=2*i/m-1
        for(let k=0;k<2;k++){
          const h=k?hi:lo-.002
          const p=plank(t,h,side,k?0:.022)
          const a=V(...plank(t,min(h+.004,1),side)).sub(V(...plank(t,max(0,h-.004),side)))
          const d=V(...plank(min(1,t+.003),h,side)).sub(V(...plank(max(-1,t-.003),h,side)))
          const n=arr(a.cross(d).normalize().multiplyScalar(side))
          const index=b.vertex(p,n,c,K.wood,.611+.351*h,h*.782,t*3.771)
          if(i&&k)b.indices.push(index-3,index-1,index,index-3,index,index-2)
        }
      }
    }
    for(const h of [.283,.728,.763,.961,1.016]){
      const pts:P[]=[]
      for(let k=0;k<=24;k++)pts.push(plank(k/12-1,clamp(h),side,.024))
      const r=h>.999?.064:h>.96?.019:.036
      b.path(pts,r,h>.741&&h<1.?fast:ebony,K.wood,7,37)
    }
    const inside=(t:number):P=>plank(t,1.,side,-.086)
    for(let j=0;j<30;j++){
      const a=inside(j/15-1),d=inside((j+1)/15-1)
      b.quad(a,d,[d[0],d[1]-.342,d[2]],[a[0],a[1]-.342,a[2]],oak,K.wood)
    }
    for(let j=0;j<17;j++){
      const t=(j/16-.5)*1.913
      const [x,y,z]=inside(t)
      b.box([x,y-.114,z],[.079,.32,.092],trim,K.wood)
      if(j>1&&j<16)b.detail(2,()=>{
        const u=plank(t,.807,side,.058)
        b.orb(u,[.027,.029,.029],brass,K.gold,1)
      })
    }
    for(let j=0;j<4;j++){
      const t=-.661+.393*j
      const [x,y,z]=plank(t,.626,side,.046)
      const tangent=.288*t
      b.torus([x,y,z],.109,.019,brass,K.gold,17,[0,curveX+tangent*side,0])
      b.pole([x-.036*side,y,z],[x+.014*side,y,z],.109,.104,0x142633,K.window,18)
    }
  }
  // Transverse laid deck, cambered sheer and a protective rub rail.
  for(let j=0;j<42;j++){
    const a=j/21-1,d=(j+1)/21-1
    const p=(t:number,s:number):P=>[s*hullRadius(t)*1.454,.836+sheer(t),L*t]
    b.quad(p(a,-1),p(a,1),p(d,1),p(d,-1),tone(0xb78252,.812+.223*rand()),K.wood,1,[0,0,1,.194])
    if(j>0)b.pole(p(a,-1),p(a,1),.0079,.0079,ebony,K.wood,4,false)
  }
  for(const s of [-1,1]){
    b.path([[0,-.606,3.614*s],[0,.147,3.858*s],[0,.973,4.108*s],[0,1.568,4.264*s]],.106,ebony,K.wood,8,12,.066)
    b.orb([0,1.571,s*4.264],[.093,.123,.104],brass,K.gold,2)
  }
  b.box([0,.917,-2.339],[1.351,.233,1.074],ebony,K.wood)
  for(let k=0;k<8;k++)b.box([(k-3.5)*.151,1.053,-2.339],[.116,.081,1.037],trim,K.wood)
  for(let j=0;j<3;j++)b.box([0,1.116,-2.734+j*.416],[1.359,.066,.106],fast,K.wood)
  b.pole([0,1.274,3.613],[0,1.927,5.613],.103,.052,oak,K.wood,11)
  for(const s of [-1,1]){
    b.pole([.872*s,.889,2.07],[.872*s,1.169,2.07],.064,.086,brass,K.gold,8)
    b.box([.865*s,1.218,2.07],[.176,.107,.416],ebony,K.wood)
    const [x,y,z]=plank(-.689,.966,s,-.137)
    b.pole([x,y,z],[x,1.696,z],.053,.042,brass,K.gold,8)
    b.detail(1,()=>lantern(b,x,1.766,z,.712))
  }
  if(moored){
    for(let k=0;k<9;k++)b.torus([.641,.889+k*.039,1.478],.202+.019*sin(9*k),.024,wax,K.rope,18,flat,[1,1.473,1])
    for(let j=0;j<4;j++){
      const p=plank(j*.332-.521,.781,-1,.083)
      b.path([[p[0]+.166,1.163,p[2]-.084],[p[0]-.089,.927,p[2]],[p[0]-.09,.25,p[2]]],.017,canvas,K.rope,5,8)
      b.orb([p[0]-.091,.431,p[2]],[.144,.361,.152],0xb0a184,K.rope,3)
      for(const y of [.19,.393,.69])b.torus([p[0]-.091,y,p[2]],y===.393?.154:.11,.019,wax,K.rope,17,flat)
    }
  }
  // Mast, hoops, gaff, shrouds, backstay, brails and reef points.
  b.cylinder(0,.766,.132,.126,7.385,oak,K.wood,16,.064)
  b.cylinder(0,.816,.132,.193,.332,ebony,K.wood,16)
  for(const y of [1.112,2.966,3.071,5.351,7.514,7.631,8.114]){
    b.torus([0,y,.132],.148-.009*y,.0187,brass,K.gold,18,flat)
  }
  b.pole([0,3.09,.138],[0,3.422,-3.917],.088,.061,oak,K.wood,12)
  b.pole([0,6.666,.131],[0,7.481,-2.194],.078,.053,oak,K.wood,12)
  for(const side of [-1,1]){
    const heel:P=[side*1.337,1.176,-.837]
    b.path([heel,[side*.514,5.158,-.279],[0,7.776,.133]],.019,wax,K.rope,5,14,.012)
    b.pole([side*1.231,1.167,.764],[.0,6.472,.142],.013,.009,wax,K.rope,5)
    for(let j=0;j<8;j++){
      const t=j/12
      b.pole([side*1.337*(1.-t),1.176+t*6.616,-.837+t*.99],[side*1.224*(1.-t),1.172+t*6.594,.724-.632*t],.014,.014,wax,K.rope,4)
    }
    b.orb(heel,[.053,.116,.061],ebony,K.wood,2)
  }
  b.path([[0,1.927,5.613],[0,4.417,3.179],[0,7.787,.134]],.022,wax,K.rope,6,14,.013)
  b.path([[0,7.773,.137],[.0,7.397,-2.183],[0,3.427,-3.941],[0,1.34,-4.121]],.019,ebony,K.rope,6,22,.014)
  b.orb([0,8.171,.132],[.086,.121,.086],brass,K.gold,2)
  flutter(b,0,7.802,.132,1.769,.62,color)
  const full=!moored||id===0
  if(full){
    const sail=(u:number,t:number):P=>{
      const curve=sin(radians*u),broad=sin(radians*t)
      const bulge=(.324+.211*broad)*curve+.044*sin(16.31*u)*t
      const foot=3.163+.308*u+.087*curve
      return [bulge+.076,lerp(foot,6.639+.766*u,t),.009-u*lerp(3.736,2.068,t)+.121*curve]
    }
    sheet(b,sail,canvas,K.mainsail,22,23,(u,v)=>.171*sin(radians*u)*sin(radians*v),
      (u,v)=>v<.064||v>.909||u<.041||u>.928?color:canvas)
    for(let j=0;j<8;j++){
      const h=j/7
      b.torus([0,lerp(3.195,6.599,h),.129],.145,.012,wax,K.rope,12,flat)
      b.pole([0,lerp(3.095,3.392,h),-3.766*h],sail(h,0),.016,.016,wax,K.rope,4)
    }
    for(const x of [.0,1.])b.path([sail(x,.0),sail(x,.476),sail(x,1.)],.022,brass,K.rope,5,14)
  }else{
    for(let k=0;k<6;k++){
      const path:P[]=[]
      for(let i=0;i<9;i++)path.push([.173*sin(k*2.471+i*.799),3.223+i*.041+.082*sin(k*2.113+i*2.339),-.114-i*.441])
      b.path(path,.126,k%4===0?color:canvas,K.costume,8,13,.079)
    }
    for(let k=0;k<5;k++)b.torus([0,3.138+k*.071,-.317-k*.79],.289,.021,wax,K.rope,22)
  }
  if(!moored){
    const jib=(u:number,t:number):P=>{
      const h=lerp(2.643+.387*(1.-u),7.431,t)
      return [.093+.327*sin(u*radians)*sin(t*radians),h,lerp(.423,4.621,u)*(1.-t)+.257*t]
    }
    sheet(b,jib,canvas,K.mainsail,14,17,(u,v)=>.087*sin(u*radians),(u,v)=>v<.083?color:canvas)
  }
}
export function fleetAtAnchor(scene:T.Scene,l:Light,city:City){
  const groups=fleet.map(([x,z,a,s,c],j)=>{
    const b=new Brush('Lugger '+(j+1))
    shipwright(b,c,j,j<2)
    const mesh=b.finish(scene,l.mat,false)
    mesh.scale.setScalar(s)
    mesh.position.set(x,0,z)
    mesh.rotation.set(0,a,0,'YXZ')
    const hull=city.box(x,z,halfBeam*2*s,L*2*s,.836*s,a,'boat',-1.197*s,'hull',.443*s)
    const [u,v]=point(x,z,a,0,.131*s)
    city.circle(u,v,.124*s,8.171*s,'mast',0,.769*s)
    const [hx,hz]=point(x,z,a,0,-2.339*s)
    hull.hatch=city.box(hx,hz,1.325*s,1.059*s,1.072*s,a,'hatch',.761*s)
    return {mesh,a,hull}
  })
  return ()=>{
    for(const {mesh,a,hull} of groups){
      const t=hull.trim
      if(!t)continue
      mesh.position.y=t.height
      mesh.rotation.set(t.pitch,a,t.heel,'YXZ')
    }
  }
}
