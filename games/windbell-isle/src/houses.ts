import * as THREE from 'three'
import {rng,TAU,sin,cos,min,max,abs,lerp,point,tone,tint,floor,Pair,P} from './lib'
import {Brush,K} from './brush'
import {City,land,fullHeight,DECK,LEVEL,HIGH} from './island'
import {C,archedFace,bunting,faceArch,crest,pennant,lantern,barrel,crate,flowerbox} from './kit'
import type {Light} from './light'

// Small joinery and tiled roofs are shared by the houses, mill and clock halls.
export function gable(b:Brush,w:number,d:number,y:number,h:number,tile:number,wall:number,trim=C.beam,e=.45){
  const u=w/2,v=d/2
  const x=u+e,z=v+e*.93,low=y-e*h/u,high=y+h
  for(const s of [1,-1]){
    b.face([-u,y,s*v],[u,y,s*v],[0,high,s*v],wall,K.plaster)
    const from:P=[s*x,low,-z],to:P=[s*x,low,z]
    const a:P=[0,high,z],back:P=[0,high,-z]
    b.quad(from,to,a,back,tile,K.shingle,1,[0,0,z*2,Math.hypot(x,h+.4)])
    b.beam([s*x,low-.085,-z],[s*x,low-.085,z],.168,.182,trim)
    b.beam([s*x*.94,low-.189,-v],[s*x*.94,low-.189,v],.261,.164,trim)
    for(const k of [-1,1]){
      b.beam([0,high-.042,z*k],[s*x*1.018,low-.101,z*k],.237,.17,trim)
      b.beam([0,high+.031,z*k],[s*x*1.026,low-.058,z*k],.074,.197,tone(tile,1.12),K.plaster)
      b.beam([s*u*.933,y+.039,k*(v+.058)],[0,y+h*.963,k*(v+.058)],.147,.136,trim)
    }
  }
  b.pole([0,high,-z-.18],[0,high,z+.18],.119,.119,tone(tile,.812),K.plaster,16)
  if(w>4)b.detail(1,()=>{
    const plates=Math.ceil(2*z/.467)
    for(let j=0;j<plates;j++){
      const start=lerp(-z-.063,z+.063,j/plates),end=lerp(-z-.063,z+.063,(j+1)/plates)
      b.pole([0,high+.017,start],[0,high+.017,end+.039],.147,.127,tone(tile,.897+.167*sin(17.19*j)),K.plaster,14,false)
    }
    for(const s of [-1,1]){
      b.pole([s*(x+.029),low-.113,-z],[s*(x+.029),low-.113,z],.094,.094,0x604d3f,K.metal,11)
      for(let j=-4;j<=4;j++){
        const a=j*z*.208
        b.beam([s*(x-.416),low-.311,a],[s*(x+.083),low-.223,a],.068,.056,0x4d4540,K.metal)
      }
    }
  })
}

import {windowPane,door,balcony,downspout} from './joinery'
import {trailing} from './botany'
type Parcel=[number,number,number,number,number,number,number?] // x,z,width,depth,yaw,stories,palette
export const HOUSES:Parcel[]=[
  [-9.43,20.1,7.42,8.27,1.524,2,0],[10.18,20.95,7.09,8.83,-1.66,2,1],
  [-18.93,20.91,8.08,8.63,2.98,2],[20.09,18.84,8.2,9.21,3.21,3],
  [-27.13,18.21,6.78,8.45,3.021,3],[28.93,17.61,6.14,7.65,3.31,2,4],
  [-37.28,17.76,7.26,7.2,.34,2],[38.81,17.84,6.82,6.94,-.317,2],
  [-10.24,-1.23,7.12,7.92,.049,2,2],[10.08,-1.39,7.4,7.61,-.093,3],
  [-19.85,-.66,8.21,8.43,-.08,3,1],[21.35,-.62,8.54,8.96,.066,2],
  [-9.02,-10.7,7.55,7.94,1.536,3],[9.33,-10.62,7.12,7.8,-1.607,2,4],
  [-19.23,-10.29,8.91,8.04,3.21,2,0],[21.06,-10.57,8.56,8.23,3.086,2,2],
  [38.35,-2.03,7.41,8.4,-.073,2],[46.25,-5.89,6.96,7.87,1.64,2],
  [-39.2,-10.8,7.3,7.29,.02,2,3],[-48.31,-9.13,7.21,8.03,.128,3,1],
  [-10.26,-28.62,8.52,8.66,.061,2],[11.91,-28.08,8.51,8.59,-.064,2,4],
  [-21.26,-28.26,8.87,8.2,-.117,3,0],[22.61,-29.08,8.84,9.15,.12,3],
  [-10.51,-38.78,8.4,8.49,1.684,2,4],[12.61,-38.11,7.31,7.86,-1.685,2],
  [-22.94,-40.36,7.59,9.51,-.091,2],[23.91,-40.7,8.63,8.79,.231,2,1],
  [-37.21,-29.33,7.36,9.68,1.664,2,0],[-45.32,-25.49,7.11,7.45,.09,2,2],
  [37.26,-11.85,7.19,7.3,-1.71,2,3],[47.68,-18.83,7.16,8.43,-1.26,2,0],
  [-34.5,-42.4,8.46,8.52,1.617,3,4],[35.6,-41.6,8.53,8.44,-1.43,2],
  [-46.56,-40.31,5.46,6.44,.31,2,3],[29.79,-52.13,6.1,7.18,-.113,2,2]
]
export const LIBRARY=HOUSES[21]
export const PALETTE=[
  [0xffe3ba,0xc5492a,0x714437,0x197571],[0xffebc5,0xdb6231,0x663638,0x963537],
  [0xffedcf,0xb93b2c,0x5b3640,0x398b85],[0xf6d793,0xd85c3d,0x794834,0x226580],
  [0xf4dfc3,0x236780,0x52333a,0xaa4a2b],[0xffe0ba,0xe1512d,0x713e32,0x458e67]
]
function house(b:Brush,city:City,parcel:Parcel,id:number){
  const [x,z,w,d,a,levels,preset]=parcel
  const random=rng(1277+id*31),y=fullHeight(x,z)
  const [plaster,tile,trim,accent]=PALETTE[preset??floor(random()*PALETTE.length)]
  const h=levels*3.036+1.043+random()*.5
  const roof=(.44+random()*.214)*w
  const base=3.35,second=(h-base)/(levels-1),u=w/2,v=d/2
  const rich=id<24
  city.box(x,z,w+.22,d+.22,y+h-.078,a,'house',-8,'gable',roof+.136)
  b.push(x,y,z,a,1,()=>{
    b.box([0,-2.54,0],[w-.122,6.416,d-.122],C.limestone,K.stone)
    b.box([0,.515,0],[w+.143,.336,d+.143],C.corner,K.stone)
    b.box([0,1.925,0],[w-.18,2.914,d-.18],plaster,K.plaster)
    b.box([0,(base+h)*.5,0],[w,h-base,d],plaster,K.plaster)
    for(const bottom of [base-.094,h-.153])b.box([0,bottom,0],[w+.367,.259,d+.367],trim,K.wood)
    for(let level=0;level<levels-1;level++){
      const yy=base+level*second
      b.box([0,yy+.516,0],[w+.172,.144,d+.172],tone(trim,1.08),K.wood)
      if(level>0)b.box([0,yy-.153,0],[w+.258,.232,d+.258],trim,K.wood)
    }
    for(let i=0;i<4;i++)b.push(0,0,0,i*TAU/4,1,()=>{ // front and sides
      const len=i%2?d:w,X=len/2,Z=i%2?u:v
      const detailed=i===0||i===1||rich&&i===3
      const veranda=id!==21&&id!==0&&(i===0&&id%3!==0||i===3&&(id===1||id===3)||i===1&&[2,4,9].includes(id))
      if(veranda)b.detail(1,()=>balcony(b,0,base+.271,Z+.067,len*(id%2?.612:.786),id%2,id*1271+37))
      if(i%2)b.detail(1,()=>downspout(b,X-.151,h,Z+.073,0,id%2?0x4a5f58:0x5b4939))
      if(i===0||(id+i)%4===0)b.detail(1,()=>{
        for(let j=0;j<7;j++){
          const tx=(id%2?1:-1)*(X-.119-j*.122)
          trailing(b,[tx,h-.018,Z+.237],1.838+1.29*sin(j*1.823+id*.671),id*3918+j*34,id%3===2)
        }
      })
      for(const s of [-1,1]){
        b.box([s*(X-.114),1.911,Z-.059],[.291,2.947,.261],trim,K.wood)
        b.box([s*(X-.071),(h+base)*.5,Z+.033],[.221,h-base,.178],trim,K.wood)
        b.beam([s*(X-.146),base-.868,Z+.032],[s*(X-.146),base-.172,Z+.434],.174,.15,trim)
        b.beam([s*(X-.127),base+.562,Z+.034],[s*(X-1.205),base+1.536,Z+.034],.146,.139,trim)
        b.beam([s*(X-.149),h-1.024,Z+.084],[s*(X-1.165),h-.143,Z+.084],.143,.136,trim)
      }
      if(i===0){
        door(b,Z-.048,accent)
        for(const s of [-1,1])windowPane(b,s*len*.325,1.064,Z-.05,.924,1.474,accent,rich?2:1)
      }else{
        for(const s of [-1,1])windowPane(b,s*len*.234,1.06,Z-.045,1.173,1.458,accent,1)
      }
      const count=len>7.68?3:2
      for(let j=0;j<count;j++){
        const xx=(j-(count-1)*.5)*len*.81/count
        if(j>0)b.box([xx-len*.405/count,(h+base)*.5,Z+.026],[.137,h-base,.154],trim,K.wood)
        for(let level=0;level<levels-1;level++){
          const yy=base+.87+level*second
          windowPane(b,xx,yy,Z+.037,1.021,1.674,accent,detailed&&rich?2:1,detailed&&rich&&random()>.596&&!(veranda&&level===0)?5301*id+i*173+j:0)
        }
      }
      if(i%2===1){
        for(let o=-2;o<=2;o++){
          const xx=o*(len-.498)/4
          b.beam([xx,h-.789,Z+.075],[xx,h-.311,Z+.561],.142,.15,trim)
        }
      }else{
        b.box([0,h+roof*.452,Z+.058],[.174,roof*.918,.128],trim,K.wood)
        for(const s of [-1,1]){
          b.box([s*w*.253,h+roof*.23,Z+.058],[.166,roof*.46,.12],trim,K.wood)
          b.beam([s*w*.333,h+.038,Z+.073],[s*w*.128,h+roof*.659,Z+.073],.134,.143,trim)
        }
        b.box([0,h+roof*.399,Z+.022],[w*.594,.166,.143],trim,K.wood)
        if(roof>3.05)windowPane(b,0,h+.343,Z+.156,.784,.889,accent,0)
        if(rich&&i===0){
          b.torus([0,h+roof*.607,Z+.153],.308,.053,C.bronze,K.gold,32)
          b.orb([0,h+roof*.607,Z+.168],[.287,.287,.035],accent,K.window,1)
        }
      }
    })
    gable(b,w,d,h,roof,tile,plaster,trim)
    const right=random()>.5?1:-1
    const cx=right*w*.229,cz=-d*.27
    b.box([cx,h+roof*.702,cz],[.753,roof*.678,.865],C.limestone,K.stone)
    b.box([cx,h+roof*1.036,cz],[.917,.256,1.051],C.beam,K.wood)
    b.cylinder(cx,h+roof*1.064,cz,.274,.386,C.roof,K.plaster,8)
    b.cylinder(cx,h+roof*1.064+.358,cz,.333,.131,0xae583c,K.stone,8)
    b.cylinder(cx,h+roof*1.064+.49,cz,.242,.014,0x302322,K.stone,19)
    b.detail(1,()=>{
      const foot=h+roof*.457,top=h+roof*1.045
      for(let j=0;j<4;j++){
        b.box([cx,lerp(foot,top,(j+.1)*.25),cz],[.784,.046,.894],0x997551,K.stone)
      }
      b.box([cx,top-.274,cz],[.861,.113,.967],0xbb8961,K.stone)
    })
    if(id%4!==1){
      const side=-right
      b.push(side*(u-.384),h+.16,d*.124,side*TAU/4,1,()=>{
        b.box([0,.584,-.84],[1.623,1.421,2.209],plaster,K.plaster)
        gable(b,1.703,2.282,1.281,.873,tile,plaster,trim,.214)
        windowPane(b,0,.209,.27,.825,.878,accent,1)
      })
    }
    if(id%3===1)pennant(b,w*.338,h-1.14,v+.5,.931,2.94,accent)
  })
}
export function houses(scene:THREE.Scene,light:Light,city:City){
  for(let j=0;j<HOUSES.length;j++){
    const b=new Brush('Terracotta roofs '+j)
    house(b,city,HOUSES[j],j)
    b.finish(scene,light.mat)
  }
  const b=new Brush('Festival ribbons')
  for(const [x,y,z,u,v,w,sag,num] of [
    [-5.58,12.491,23.1,5.92,12.61,17.5,1.314,14],[-6.24,12.631,17.5,5.95,12.02,23.09,1.23,14],
    [-6.91,13.34,2.81,6.71,12.491,2.21,2.06,18],[-18.84,12.355,3.4,-16.53,11.89,16.97,1.76,16],
    [17.81,13.5,3.53,21.39,12.59,14.46,1.74,14],[-5.18,14.74,-10.63,5.87,16.27,-12.94,1.955,13],
    [15.68,17.61,-23.66,18.44,16.844,-14.43,1.328,11],[-17.24,18.376,-23.91,-20.08,17.05,-14.45,1.539,12]
  ])bunting(b,[x,y,z],[u,v,w],sag,num)
  b.finish(scene,light.mat)
}
