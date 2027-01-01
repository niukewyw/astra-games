import * as THREE from 'three'
import { Model,Paint,P,skin,accent,titanium,carbon,iron,recess,cyan,amber,white } from './model'
import {metal,badge,numberBlack} from './metal'
import {Uniforms} from './scene'
import {curve,gates,slope,Gate} from './course'
import {T,clamp,smooth} from './math'
import type {LandField} from './terrain'

const light:Paint=[0xffffff,.23,.24,5]
const blink:Paint=[0xff3707,.5,.1,9]
const dark:Paint=[0x13202a,.32,.55]
export function arc(b:Model,r:number,R:number,back:number,front:number,lo:number,hi:number,mat:Paint,segments=12){
  const p=(a:number,rad:number,z:number):P=>[Math.cos(a)*rad,Math.sin(a)*rad,z]
  for(let i=0;i<segments;i++){
    const a=lo+(hi-lo)*i/segments,q=lo+(hi-lo)*(i+1)/segments
    b.quad(p(a,r,front),p(a,R,front),p(q,R,front),p(q,r,front),mat)
    b.quad(p(a,r,back),p(q,r,back),p(q,R,back),p(a,R,back),mat)
    b.quad(p(a,R,back),p(q,R,back),p(q,R,front),p(a,R,front),mat)
    b.quad(p(a,r,back),p(a,r,front),p(q,r,front),p(q,r,back),mat)
    if(i===0)b.quad(p(a,r,back),p(a,R,back),p(a,R,front),p(a,r,front),mat)
    if(i===segments-1)b.quad(p(q,r,back),p(q,r,front),p(q,R,front),p(q,R,back),mat)
  }
}

function makeGate(finish:boolean){
  const b=new Model()
  const count=12
  const width=finish?1.67:1.08
  arc(b,15,15+width,-.66,.432,0,T,dark,108)
  arc(b,14.98,15.31,.433,.565,0,T,light,108)
  arc(b,14.954,15.18,-.49,.194,0,T,light,108)
  for(let i=0;i<count;i++){
    const a=(i+.5)*T/count
    const delta=T/count
    const d=delta*.458
    arc(b,15.43,15.18+width,-.517,.581,a-d,a+d,finish?skin:(i%3===1?iron:skin),10)
    arc(b,15.61,15.53+width*.49,.587,.645,a-d*.91,a+d*.91,i%3===1?light:carbon,10)
    arc(b,15.48,15.4+width,-.875,.443,a-d*.95,a-d*.63,accent,4)
    arc(b,15.49,15.52+width*.46,.589,.651,a-d*.68,a-d*.52,accent,3)
    const x=Math.cos(a),y=Math.sin(a)
    for(let j=-1;j<=1;j++){
      const f=a+j*.08
      b.box([Math.cos(f)*15.148,Math.sin(f)*15.148,.538],[.41,.096,.129],titanium,[0,0,f])
    }
    if(i%3===1)b.box([x*16.1,y*16.1,.02],[.57,1.93,1.73],iron,[0,0,a])
  }
  for(const k of [-1,1]){
    b.sign=k
    b.loft([[-1.792,16.13,0,.46,1.99],[-.75,16.27,0,1.01,3.82],[.672,16.27,0,1.193,3.72],
      [1.348,16.25,0,.72,2.57]],(j)=>j===0||j===6?accent:j===3||j===9?skin:iron)
    b.box([16.186,0,1.372],[1.886,5.49,.423],recess)
    for(const sign of [-1,1]){
      b.box([16.65,3.47*sign,.366],[1.98,1.46,2.61],iron,[0,0,sign*.23])
      b.box([16.42,4.03*sign,1.766],[1.52,.263,.24],white,[0,0,sign*.23])
      b.box([16.287,sign*1.793,1.637],[1.414,1.147,.18],skin)
      b.box([16.287,sign*1.793,1.786],[.817,.303,.14],dark)
      b.rod([16.64,.77*sign,1.768],[15.687,0,1.784],.225,light,.26,7)
    }
    b.box([17.647,0,.284],[.238,4.55,.52],light)
    b.box([17.206,0,.064],[.387,5.398,.986],dark)
    b.box([15.07,0,1.02],[.534,6.2,.593],light)
    b.rod([16.821,3.735,.192],[16.821,5.57,.192],.092,titanium,.053)
    b.rod([16.821,5.57,.192],[16.821,6.137,.192],.12,blink)
    b.box([16.094,-3.896,.092],[.831,1.084,1.41],carbon)
    b.box([16.094,-4.461,.092],[.676,.22,1.139],light)
    if(finish){
      for(let j=0;j<14;j++)for(let k=0;k<2;k++){
        const a=.217+j*.081+k*.0
        arc(b,15.36+k*.658,16.02+k*.658,.66,.728,a,a+.081,(j+k)%2===0?skin:carbon,2)
      }
    }
  }
  return b.geometry()
}
function emitter(){
  const b=new Model()
  b.rod([0,-1.12,0],[0,.481,0],.996,dark,.941,14)
  b.rod([0,.481,0],[0,.673,0],.962,iron,.88,14)
  b.rod([0,.674,0],[0,.867,0],.864,accent,.636,14)
  b.rod([0,.867,0],[0,1.021,0],.569,titanium,.511,14)
  b.rod([0,1.021,0],[0,2.526,0],.137,carbon,.116,8)
  b.rod([0,2.488,0],[0,2.746,0],.23,white,.218,10)
  b.rod([0,2.746,0],[0,2.81,0],.241,dark,.23,10)
  for(let j=0;j<4;j++){
    const x=Math.sin(j*T/4)*.476,z=Math.cos(j*T/4)*.476
    b.rod([x,.875,z],[x*.318,2.47,z*.318],.045,iron,.033,5)
    b.box([x*.664,1.524,z*.664],[.381,.42,.052],iron,[.211,j*T/4,0])
  }
  return b.geometry()
}
function turnMarker(){
  const b=new Model()
  b.box([0,0,0],[5,5.2,.39],recess)
  for(const k of [-1,1]){
    b.rod([-1.37,k*1.79,.29],[1.33,0,.29],.37,amber,.37,6)
    b.box([0,2.42*k,.19],[4.81,.254,.31],accent)
    b.box([0,3.056*k,.01],[2.54,.87,.23],iron)
    b.rod([0,-4.63,0],[0,-3.42,0],.156,iron)
    b.rod([0,-4.71,0],[0,-4.63,0],.158,cyan)
  }
  return b.geometry()
}
export class Circuit {
  rings:THREE.Mesh<THREE.BufferGeometry,THREE.ShaderMaterial>[]=[]
  balises:THREE.Mesh[]=[]
  markers:THREE.Mesh[]=[]
  constructor(scene:THREE.Scene,common:Uniforms,land:LandField){
    const ring=makeGate(false),finish=makeGate(true)
    const shared=metal(common)
    for(const g of gates){
      const mat=metal(common)
      const mesh=new THREE.Mesh(g.finish?finish:ring,mat)
      mesh.position.set(g.x,g.y,-g.s)
      mesh.scale.setScalar(g.r/15)
      scene.add(mesh);this.rings.push(mesh)
    }
    const light=emitter()
    const sign=turnMarker()
    for(let s=87;s<6310;s+=113){
      const x=curve(s)
      const w=clamp(Math.min(land.edge(s,1,2)-x,x-land.edge(s,-1,2))-6,21,37)
      for(const k of [-1,1]){
        if(land.at(x+k*w,s)>-1)continue
        const buoy=new THREE.Mesh(light,shared)
        buoy.position.set(x+k*w,0,-s)
        scene.add(buoy);this.balises.push(buoy)
      }
    }
    for(const s of [683,1270,1680,2330,2770,3220,3690,4050,4840,5180,5780]){
      const side=Math.sign(slope(s+131))
      for(let j=0;j<3;j++){
        const pos=s+j*28
        const m=new THREE.Mesh(sign,shared)
        m.position.set(curve(pos)-side*27,Math.max(curve(pos,2),8)+j*.27,-pos)
        m.scale.x=side
        m.rotation.y=.317*side
        scene.add(m);this.markers.push(m)
      }
    }
  }
  update(s:number,id:number,t:number,menu:boolean){
    for(let i=0;i<this.rings.length;i++){
      const m=this.rings[i]
      const d=-m.position.z-s
      m.visible=!menu&&d>-24&&d<1360
      if(!m.visible)continue
      m.material.uniforms.uGate.value.set(gates[i].finish?0xffc664:i===id?0x90eae4:0x7499a2)
      m.material.uniforms.uPulse.value=(id===i?.63+.25*Math.sin(t*3.343):.05)
    }
    for(const b of this.balises){
      const d=-b.position.z-s
      b.visible=!menu&&d>-45&&d<569
      if(!b.visible)continue
      b.position.y=.109*Math.sin(t*1.79+b.position.z)+.035
      b.rotation.z=.072*Math.sin(t*1.81+b.position.z*.183)
    }
    for(const m of this.markers){
      const d=-m.position.z-s
      m.visible=!menu&&d>-35&&d<546
    }
  }
}
