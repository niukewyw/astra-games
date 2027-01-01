import * as THREE from 'three'
import {Model,Paint,P,accent,skin,carbon,iron,titanium,amber,cyan,white,recess,glass} from './model'
import {arc} from './gates'
import {metal} from './metal'
import {T,random,clamp} from './math'
import {curve} from './course'
import type {Uniforms} from './scene'
import type {LandField} from './terrain'

const blink:Paint=[0xff3511,.3,.1,9]
const fair:Paint=[0x999d97,.529,.339]
const windows:Paint=[0x142934,.097,.89,3]
const orange:Paint=[0xaf5630,.487,.327]
const zinc:Paint=[0x73797c,.44,.583]
const concrete:Paint=[0x90887d,.771,.105]
const nav:Paint=[0xeb9746,.41,.2,10]
function liftTower(){
  const b=new Model()
  const tower=(y:number,y2:number,r1:number,r2:number,m:Paint)=>b.rod([0,y,0],[0,y2,0],r1,m,r2,28)
  tower(-31,5,19,15,concrete)
  tower(5,8,16,16,zinc)
  tower(8,11,15.5,10.5,iron)
  tower(10,56,8.6,4.5,fair)
  tower(51,58,5.6,5.55,carbon)
  tower(58,60,4.8,5.3,orange)
  tower(60,67,3.95,2.981,zinc)
  for(let k=0;k<10;k++){
    const a=k*T/10,c=Math.cos(a),s=Math.sin(a)
    b.rod([c*14,6,s*14],[c*5.9,39,s*5.9],1.136,concrete,.743,6)
    b.rod([c*12.2,8,s*12.2],[c*5.9,42,s*5.9],1.137,carbon,.659,7)
    b.rod([c*4.553,32,s*4.553],[c*12.7,42,s*12.7],1.08,iron,.568,6)
    b.box([c*8.42,13,s*8.42],[.929,5.804,2.643],zinc,[0,-a,0])
    b.box([c*13.64,8.76,s*13.64],[.33,.167,1.441],nav,[0,-a,0])
  }
  for(let k=0;k<3;k++){
    const y=41+k*3.81
    tower(y,y+1.2,10.07+k*1.372,12.34+k*1.39,k===1?iron:fair)
    tower(y+1.2,y+3.822,11.78+k*1.337,12.09+k*1.413,windows)
    tower(y+1.163,y+1.338,12.41+k*1.417,12.41+k*1.417,carbon)
    for(let j=0;j<36;j++){
      const a=T*j/36,r=12.063+k*1.48
      b.box([Math.cos(a)*r,y+2.581,Math.sin(a)*r],[.328,2.629,.216],titanium,[0,-a,0])
      if(j%5===2)b.box([Math.cos(a-.073)*r,y+2.156,Math.sin(a-.073)*r],[.141,.232,1.529],nav,[0,-a+.073,0])
    }
  }
  tower(52.644,54.28,15.14,14.8,fair)
  tower(54.29,55.19,13.64,8.18,iron)
  tower(56.21,57.38,6.57,6.52,zinc)
  for(const s of [-1,1]){
    b.rod([s*3.79,58.5,0],[s*5.88,68,2.5],2.218,iron,1.963,8)
    b.rod([s*4.16,59,-1],[s*6.35,66,-4.42],1.334,titanium,.74,7)
    b.box([s*5.871,67,2.453],[3.62,4.176,6.913],zinc)
    const h=s<0?79:73
    b.rod([s*13,54,1],[s*13,h,1],.311,iron,.081,8)
    b.rod([s*13,h,1],[s*13,h+.561,1],.205,blink)
    b.rod([s*13,54,3.5],[s*13,h-5,1],.14,titanium,.061,7)
    for(let j=0;j<4;j++)b.box([s*13,h-2.6-j*1.298,1],[.166,.144,2.416],iron)
    b.rod([s*12,8,2],[s*12,56,2],.817,zinc,.432,9)
    for(let i=0;i<7;i++){
      const y=15+i*3.77
      b.box([s*11.7,y,1.772],[2.35,.24,2.98],iron)
      b.rod([s*12.1,y-3.53,1.943],[s*8.97,y,1.899],.141,titanium,.123)
    }
  }
  for(const h of [12.13,21.04,31.04,39.105]){
    const r=9.87-h*.086
    tower(h,h+.82,r,r,iron)
    tower(h+.84,h+1.17,r-.112,r-.112,zinc)
  }
  return b.geometry()
}
function orbital(){
  const b=new Model()
  const n=54,R=25.423
  const pos=(t:number,f:number,depth=0):P=>[Math.cos(t)*R*f,Math.sin(t)*R*f,f*f*7.67+depth]
  b.rod([0,0,-5],[0,0,-.14],5.334,iron,6.43,20)
  b.rod([0,0,-2.758],[0,0,-1.917],6.086,orange,6.086,24)
  for(let i=0;i<n;i++){
    const a=T*i/n,hi=a+T/n-.0021
    for(let j=0;j<10;j++){
      const u=Math.max(.006,j*.1),w=j*.1+.099
      b.quad(pos(a,u),pos(hi,u),pos(hi,w),pos(a,w),i%7===2?zinc:j%4===0?fair:skin)
    }
    b.rod(pos(a,1,-.407),pos(hi,1,-.407),.327,i%4===0?orange:iron,.327,6)
    b.rod(pos(a,.89,-1.48),pos(hi,.89,-1.48),.128,titanium,.129,6)
    b.rod(pos(a,.207,-2.822),pos(a,.664,-2.134),.212,iron,.153,6)
    b.rod(pos(a,.664,-2.134),pos(a,1,-.337),.153,iron,.083,6)
    if(i%3===0){
      b.rod(pos(a,.998,-.284),pos(a,.817,-2.15),.219,iron,.132,6)
      b.rod(pos(a,.817,-2.15),pos(a,.211,-4.17),.212,carbon,.29,7)
      b.rod(pos(a,.87,-1.717),pos(a+T/18,.644,-1.793),.09,zinc,.09,5)
    }
    if(i%9===0){
      b.rod(pos(a,.873),[0,0,19.071],.139,iron,.096,7)
      b.rod(pos(a,.999),[0,0,18.75],.073,carbon,.075,5)
      b.rod(pos(a,1,0),pos(a,1.014,.027),.191,blink,.157,7)
    }
  }
  b.rod([0,0,16.18],[0,0,20.72],1.331,fair,1.01,16)
  b.rod([0,0,17.3],[0,0,18.53],1.38,carbon)
  b.rod([0,0,20.611],[0,0,21.44],.37,blink)
  return b.geometry()
}
function platform(){
  const b=new Model()
  b.rod([0,-14,0],[0,4.7,0],6.8,iron,5,10)
  b.rod([0,4.7,0],[0,8.03,0],5.4,fair,8.29,10)
  b.rod([0,8.03,0],[0,12.64,0],8.3,carbon,8.23,10)
  b.rod([0,12.64,0],[0,13.5,0],8.84,skin,8.824,10)
  for(let j=0;j<4;j++){
    const y=8.6+j*1.07
    b.rod([0,y,0],[0,y+.49,0],8.35,windows,8.35,10)
  }
  b.rod([0,13.52,0],[0,14.53,0],7.8,iron,6.78)
  b.rod([0,14.53,0],[0,15.01,0],6.8,orange)
  for(let k=0;k<4;k++){
    const x=k*1.98-3.6
    b.rod([x,14.9,0],[x,17+k*2.41,0],.21,iron,.16,7)
    b.rod([x,17+k*2.41,0],[x,17.4+k*2.41,0],.22,blink,.18,7)
  }
  return b.geometry()
}

function span(suspension:boolean){
  const b=new Model()
  const ht=suspension?67:52
  const dx=suspension?97:62
  const w=890
  b.box([0,ht,0],[w,2.894,10.668],iron)
  b.box([0,ht+1.816,0],[w,1.049,11.72],concrete)
  for(const s of [-1,1]){
    b.box([0,ht-1.262,s*5.299],[w,.772,.483],zinc)
    b.box([0,ht-3.971,s*4.227],[w,.658,.922],carbon)
    b.box([0,ht+2.621,s*5.633],[w,.623,.458],zinc)
    b.box([0,ht+3.464,s*5.621],[w,.129,.147],titanium)
    b.box([0,ht+2.861,s*3.836],[w,.113,.123],carbon)
    b.rod([-w*.5,ht-2.123,s*3],[w*.5,ht-2.123,s*3],.429,iron,.429,10)
    b.rod([-w*.5,ht-2.77,s*3],[w*.5,ht-2.77,s*3],.195,orange,.195,8)
  }
  for(let j=-29;j<=29;j++){
    const x=j*6.29
    b.box([x,ht-2.177,0],[.47,2.572,10.526],iron)
    b.box([x,ht-3.506,0],[.816,.513,10.68],zinc)
    b.rod([x,ht-3.62,4.819],[x+6.27,ht-3.62,-4.819],.137,titanium,.137,5)
    for(const s of [-1,1]){
      b.box([x,ht+.337,s*5.531],[.673,3.263,.427],zinc)
      b.rod([x,ht-3.74,s*4.451],[x+6.291,ht-1.274,s*5.317],.171,titanium,.171,6)
      b.rod([x,ht-1.277,s*5.317],[x+6.291,ht-3.74,s*4.451],.171,iron,.171,6)
      b.rod([x,ht+2.459,s*5.626],[x,ht+3.509,s*5.626],.092,iron,.096,6)
      if(j%2===0)b.box([x+3.16,ht+.776,s*5.447],[1.929,.216,.617],nav)
      if(j%4===1)b.box([x+1.56,ht-3.728,s*4.408],[2.69,.133,.633],white)
    }
    if(j%3===0){
      b.rod([x,ht+2.6,4.32],[x+.39,ht+8.511,4.31],.128,titanium,.085,7)
      b.rod([x+.39,ht+8.511,4.31],[x+1.406,ht+8.633,4.312],.113,nav,.112,6)
    }
  }
  for(const k of [-1,1]){
    b.sign=k
    for(let i=1;i<=4;i++){
      const x=dx+i*68
      b.rod([x,-16,0],[x,ht-2,0],4.34,fair,3.425,8)
      b.rod([x,ht-20,0],[x+14,ht-2,0],2.24,iron,1.65,6)
      b.rod([x,ht-20,0],[x-14,ht-2,0],2.24,iron,1.65,6)
    }
    b.rod([dx+13,-19,0],[dx,ht,0],8.91,fair,4.8,7)
    b.rod([dx+13,-4,0],[dx,ht,0],9.69,iron,4.1,7)
    b.rod([dx+6.9,28,0],[dx-15,ht,0],2.4,fair,1.29,5)
    b.box([dx,ht-2.46,0],[7.437,6.454,15.436],iron)
    b.box([dx,ht-4.26,0],[9.28,1.255,16.477],zinc)
    b.box([dx,ht-.872,0],[9.621,.69,16.921],concrete)
    b.box([dx,ht+.511,0],[8.943,1.843,16.29],zinc)
    b.box([dx,ht+.746,8.239],[4.789,.324,.427],orange)
    for(let j=0;j<7;j++){
      const u=dx+(j-3)*1.092
      b.rod([u,ht-4.178,7.89],[u,ht+.451,7.89],.217,carbon,.19,6)
      b.rod([u,ht-4.178,-7.89],[u,ht+.451,-7.89],.217,carbon,.19,6)
    }
    for(let j=0;j<7;j++){
      const r=7.982-.447*j,x=dx+12-j*1.346,h=5.611+j*6.861
      b.rod([x,h,0],[x-.129,h+.786,0],r,zinc,r,12)
      b.rod([x,h+.819,0],[x-.212,h+1.102,0],r-.147,carbon,r-.147,12)
    }
    for(let j=0;j<3;j++){
      const z=-2.93+j*2.93
      b.rod([dx+4.112,8,z],[dx-4,ht-4.07,z],.25,zinc,.211,6)
    }
    if(suspension){
      for(const side of [-1,1]){
        const z=side*6.9
        b.rod([dx,ht,z],[dx-5,ht+66,side*2.53],3.64,skin,1.323,6)
        b.rod([dx+5,ht,z],[dx-5,ht+66,side*2.53],2.26,iron,1.38,6)
        b.rod([dx+9,ht,z],[dx-5,ht+66,side*2.53],1.31,orange,.62,6)
        b.rod([dx-5,ht+66,side*2.53],[dx-5.24,ht+68,side*2.43],.59,blink,.52,6)
        for(let j=0;j<13;j++){
          b.rod([dx-5,ht+65-j*1.78,side*(2.76+j*.104)],[6+j*6.41,ht+2,z],.153,skin,.143,5)
          if(j%2===0)b.rod([dx-4,ht+64-j*1.86,side*3.1],[162-j*3.61,ht+2,z],.17,titanium,.146,5)
        }
      }
    }else{
      b.box([dx,ht+5.4,0],[6.4,6.387,10.328],iron)
      b.box([dx,ht+6.448,0],[6.499,1.183,10.353],windows)
      b.box([dx,ht+8.773,0],[7.221,.453,11.481],zinc)
      b.rod([dx-1.8,ht+8.86,4.138],[dx-1.8,ht+21.074,4.138],.224,zinc,.091,7)
      b.rod([dx-1.8,ht+21.074,4.138],[dx-1.8,ht+21.697,4.138],.21,blink)
      for(let i=0;i<13;i++){
        const x=dx-i*5.2,X=x-5.2
        const y=ht+14.342-7.72*(1-Math.min(1,x/dx)**2)
        const yy=ht+14.342-7.72*(1-Math.min(1,X/dx)**2)
        const point=(z:number,h:number,a:number):P=>[z,h,a]
        b.rod(point(x,y,4.024),point(X,yy,4.024),.313,zinc,.313,7)
        b.rod(point(x,y,4.024),point(x,ht+2.486,4.024),.172,iron,.172,7)
        b.rod(point(x,y,4.024),point(X,ht+2.483,4.024),.137,iron,.137,6)
        b.rod(point(x,y,-4.024),point(X,yy,-4.024),.308,iron,.308,7)
        b.rod(point(x,y,-4.024),point(x,y,4.024),.189,iron,.189,6)
        b.rod(point(x,y,-4.024),point(x,ht+2.476,-4.024),.174,zinc,.174,6)
      }
    }
  }
  return b.geometry()
}

function turbine(){
  const b=new Model()
  b.rod([0,-8,0],[0,3.01,0],4.7,iron,3.6,12)
  b.rod([0,3,0],[0,6,0],3.6,orange,3.07,12)
  b.rod([0,6,0],[0,58,0],2.94,skin,.879,12)
  b.box([0,58,0],[3.42,3.21,9.67],skin,[0,0,0],.79)
  b.box([0,58,-3.7],[3.51,3.24,1.53],orange)
  b.rod([0,59,0],[0,60.813,0],.215,blink)
  const r=new Model()
  r.rod([0,0,-1.1],[0,0,1.28],2.28,carbon,2.07,12)
  r.rod([0,0,1.28],[0,0,3.48],2.07,skin,.423,12)
  for(let i=0;i<3;i++){
    const a=i*T/3
    const p=(x:number,y:number,z=0):P=>[x*Math.cos(a)-y*Math.sin(a),x*Math.sin(a)+y*Math.cos(a),z]
    r.panel([p(-.8,1.3),p(-1.4,7.6),p(.37,25.68,.914),p(1.341,25.68,1.09),p(1.68,7.17,.73),p(.72,2.1)],
      [0,0,-.499],skin,iron)
    r.panel([p(.35,25.62,.94),p(.93,30.38,1.33),p(1.323,30.31,1.37),p(1.411,25.59,1.123)],
      [0,0,-.463],orange,iron)
  }
  return [b.geometry(),r.geometry()]
}

export class Landmarks {
  private props:THREE.Object3D[]=[]
  private wind:THREE.Object3D[]=[]
  private dishes:THREE.Object3D[]=[]
  constructor(scene:THREE.Scene,common:Uniforms,land:LandField){
    const mat=metal(common)
    const rng=random(7645)
    const station=liftTower(),ring=orbital(),lab=platform()
    const add=(geo:THREE.BufferGeometry,x:number,y:number,s:number,scale=1)=>{
      const m=new THREE.Mesh(geo,mat)
      m.scale.setScalar(scale)
      m.position.set(x,y,-s)
      this.props.push(m);scene.add(m)
      return m
    }
    for(const [x,s,size] of [[217,329,1.24],[-122,1602,1.13],[214,4390,1.6],[-285,4535,1.01],[-158,6270,1.43],[167,6435,.96]]){
      const y=Math.max(0,land.at(x,s)-3)
      add(station,x,y,s,size)
      land.foundation(x,s,size*13,y+57*size)
      const dish=add(ring,x,y+68*size,s,size)
      dish.rotation.set(-.667,-.87,.163,'YXZ')
      this.dishes.push(dish)
      for(let i=0;i<6;i++){
        const px=x+(i-2.5)*17*size,ps=s-13-rng()*35
        const py=Math.max(0,land.at(px,ps)-3)
        const scale=(.42+rng()*.53)*size
        add(lab,px,py,ps,scale)
        land.foundation(px,ps,6.96*scale,py+15*scale)
      }
    }
    const tall=span(true),short=span(false)
    for(const s of [1822,2617,2693,2769,3890,4695,5910]){
      const m=add([1822,4695,5910].includes(s)?tall:short,curve(s),0,s)
      m.rotation.y=-Math.atan((curve(s+83)-curve(s-83))/166)
      for(const k of [-1,1]){
        const offset=([1822,4695,5910].includes(s)?97:62)+6
        land.foundation(curve(s)+k*offset*Math.cos(m.rotation.y),s+k*offset*Math.sin(m.rotation.y),8.7,54)
      }
    }
    const [stem,blade]=turbine()
    for(const [x,s,k] of [
      [117,367,.93],[153,440,.79],[203,492,.98],[244,571,1.23],
      [122,1575,.94],[174,1679,.92],[218,1743,1.19],
      [-61,4129,.98],[-93,4216,1.18],[-154,4321,1.18],[-229,4421,1.39],
      [101,6072,1.09],[158,6127,.75],[-131,6551,1.45]
    ]){
      const y=Math.max(0,land.at(x,s)-2)
      const m=add(stem,x,y,s,k)
      land.foundation(x,s,3.32*k,y+58*k)
      m.rotation.y=.41
      const fan=new THREE.Mesh(blade,mat)
      fan.position.set(0,58,5.59);fan.rotation.z=rng()*T
      m.add(fan);this.wind.push(fan)
    }
  }
  move(s:number,time:number){
    for(const m of this.props){
      const delta=-m.position.z-s
      m.visible=delta>-238&&delta<2070
    }
    for(let i=0;i<this.wind.length;i++)this.wind[i].rotation.z=time*(.71+.05*(i%4))+i*1.61
    for(let i=0;i<this.dishes.length;i++)this.dishes[i].rotation.y=-.914+.39*Math.sin(time*.109+i*3.11)
  }
}
