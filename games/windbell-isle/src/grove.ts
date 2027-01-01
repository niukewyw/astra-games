import * as THREE from 'three'
import {V,TAU,sin,cos,max,min,abs,clamp,lerp,smooth,floor,rng,noise,fbm,tone,tint,canvasTexture,Pair,P} from './lib'
import {Brush,K} from './brush'
import {City,land,paved,gapAt,radius,trail,DECK,LEVEL,HIGH,DRAFTS} from './island'
import {C} from './kit'
import type {Light} from './light'

// The branch and twig geometry carries tension all the way to the last fork.
// The leafy sprays use four separate cutouts, wrapped over convex, twisted fans.
const colors=[0xa7bd94,0x75966e,0x8da975,0x9aa96d,0xf6cfcb,0xebaa5f,0x617b65,0xc5ab64]
export const GROVE:[number,number,number,number][]=[
  [-11.46,104.91,1.405,0],[10.41,98.21,1.05,2],[-16.87,92.3,.841,1],
  [-24,87,1.388,3],[14,86.8,1.27,0],[28.1,94,1.52,6],
  [18,113.8,1.37,3],[9,121,1.344,4],[-26,116,1.522,6],[-36.6,98.1,.884,1],
  [-13.58,34.71,.97,1],[-16.67,32.46,1.22,2],[-19.03,36.97,.69,3],
  [10.76,36.27,.847,0],[13.82,34.61,1.18,2],[18.26,34.718,.681,0],
  [-33.691,32.876,1.434,1],[-37.81,31.79,.837,2],[32.883,32.316,.916,0],[34.149,33.041,.69,1],
  [38.719,31.716,.813,3],[47.479,27.414,.793,2],
  [-14.19,26.18,.94,0],[14.91,25.12,1.099,1],[-24.03,23.4,.798,3],[24.1,23.82,.891,4],
  [-36.83,23.88,.991,2],[37.54,23.68,1.256,0],
  [-11.81,13.37,.931,4],[13.426,12.581,.918,1],[-23.185,12.81,1.171,2],
  [30.92,11.92,1.194,0],[-28.42,-2.787,.831,3],[29.163,.214,1.262,4],
  [15.621,-4.1,1.317,1],[-14.493,-2.184,1.19,3],
  [-15.187,-14.582,.975,4],[16.982,-15.951,.86,0],
  [-8.633,-15.585,.673,2],[-24.614,-16.422,1.15,1],[25.68,-15.82,.89,3],
  [-5.903,-24.655,.753,1],[7.348,-22.29,.999,4],
  [-16.55,-26.54,1.41,3],[17.246,-25.944,1.329,2],
  [-26.802,-23.864,1.217,4],[27.876,-23.17,1.02,2],
  [-17.61,-39.94,1.063,6],[18.735,-37.79,1.524,4],
  [-11.561,-45.139,.861,4],[12.48,-44.422,.766,4],
  [-26.156,-45.39,1.191,0],[28.261,-48.18,1.33,4],
  [-38.826,-47.729,1.27,1],[40.892,-40.425,1.366,1],
  [-42.467,-36.71,1.14,0],[-39.8,-21.821,1.312,3],[49.792,-26.476,1.791,3],
  [-46.18,-15.79,1.51,3],[-49,-1.537,1.341,2],[-42.615,12.401,1.201,0],
  [35.827,-17.682,.774,6],[43.512,-11.659,1.304,0],[33.9,2.303,.944,2],[43.472,2.082,1.101,3],
  [-24.351,-5.471,1.081,1],[25.332,-5.436,1.174,2],
  [-32.14,13.28,.923,0],[34.923,16.14,1.168,4],[51.7,14.967,.889,1],
  [41.101,-33.69,1.019,4],[-30.04,-51.337,.965,4]
]
function tuft(b:Brush,p:P,w:number,h:number,a:number,pitch:number,c:number,n:P,kind=3,wind=.064,ao=1){
  const [x,y,z]=p,s=sin(a),d=cos(a)
  const u=sin(pitch),v=cos(pitch)
  const left=.003+(kind%2)*.5,btm=.003+(kind<2?.5:0)
  // Anchor each spray at its twig. The vanes spread, curl down under
  // their own weight and twist in the wind at the tips.
  const nx=w>.47?2:1,ny=h>.74?3:h>.33?2:1
  const fan=sin(x*51.431+z*12.82)
  const turn=cos(y*11.31+x*24.578)
  for(let row=0;row<=ny;row++)for(let col=0;col<=nx;col++){
    const f=row/ny,g=col/nx
    const a=2*g-1,r=2*f-1
    const lateral=w*(a*(.933+.16*f)+r*.271*fan)
    const curl=r*r*.163*h+.237*w*(.41-a*a)+turn*r*a*w*.226
    const long=h*(r+.106*a*fan)
    const out=u*long+v*curl
    const point:P=[x+lateral*d+out*s,y+v*long-u*curl-(.214+.112*turn)*w*a*a,z-lateral*s+out*d]
    const normal:P=[n[0]+.58*a*d+.38*s*r,n[1]+r*.554-.431*a*a,n[2]-.58*a*s+.38*d*r]
    const i=b.vertex(point,normal,c,K.foliage,ao*(.671+.329*f),left+.494*g,btm+.494*f,wind*(.228+.772*f))
    if(row&&col)b.indices.push(i-nx-2,i-nx-1,i,i-nx-2,i,i-1)
  }
}
function crown(b:Brush,edge:Brush,rand:()=>number,x:number,y:number,z:number,r:number,green:number,h:number,count:number){
  const flower=green===colors[4],cypress=h>1.21
  const small=count<12
  const sprays=small?13:cypress?23:count+15
  for(let i=0;i<sprays;i++){
    const a=TAU*rand(),u=(rand()-.37)*1.471,l=Math.sqrt(1-u*u)
    const xx=sin(a)*l,zz=cos(a)*l
    const size=r*(small?.361+rand()*.493:.228+rand()*.432)
    const t=(i%4?.464+.443*rand():.045+.45*rand())
    const dx=x+xx*r*t,dy=y+u*r*t*h,dz=z+zz*r*.913*t
    const bright=clamp((u+.795)*.543+rand()*.346)
    const shade=tone(green,.748+.497*bright)
    const kind=flower?(rand()>.213?2:0):cypress?0:rand()<.497?0:1
    const pitch=small?.247+rand()*.81:cypress?.319+rand()*.391: .487-.526*u+rand()*1.226
    const wind=.023+.07*size+.029*rand()
    const normal:P=[xx+.49*(rand()-.5),u+.415,zz+.51*(rand()-.5)]
    const yaw=a+rand()*1.79-.927
    const show=()=>tuft(edge,[dx,dy,dz],size*(cypress?.656:1),size*(small?h:.91*h+.379),yaw,pitch,shade,normal,kind,wind,.631+.374*t)
    if(!small&&i%4===2)edge.detail(1,show)
    else show()
    if(i%5===0&&!small&&!cypress){
      const x1=x+xx*r*t*.49,y1=y+u*r*t*.31*h,z1=z+zz*r*.525*t
      b.pole([x,y-.137*r,z],[x1,y1,z1],.032*r,.016*r,0x524332,K.bark,5,false)
      b.pole([x1,y1,z1],[dx,dy,dz],.016*r,.0037*r,0x75624b,K.bark,4,false)
    }
  }
}
function tree(b:Brush,edge:Brush,city:City,rand:()=>number,x:number,z:number,s:number,style:number){
  const y=land(x,z),green=colors[style]
  if(y<=0)return
  city.circle(x,z,s*.288,y+s*3.471,'trunk')
  b.push(x,y,z,0,s,()=>{
    const bark=tint(0x674638,0xa38964,rand()*.55)
    const r=rng(Math.round((x+72)*943.9+z*8653.52))
    const tilt=.335*(r()-.5),lean=.418*(r()-.5),scar=TAU*r()
    const trunk=(h:number):P=>[h*tilt+.129*sin(2.356*h+scar),h,h*lean+.114*cos(1.693*h+scar)]
    const ring:number[][]=[]
    for(let i=0;i<=25;i++){
      const y=i<6?-.576+.228*i:.564+(i-5)*.278
      const [cx,,cz]=trunk(y)
      const radius=.265+.277*Math.exp(-max(0,y)*3.76)-.0374*y
      const ids:number[]=[]
      for(let j=0;j<=19;j++){
        const a=TAU*j/19
        const bough=(.103+.287*Math.exp(-max(.0,y)*2.031))*sin(a*7+scar+y*.481)
        const d=radius*(1+bough+.087*sin(a*3.-y*.764))
        const k=b.vertex([cx+d*sin(a),y,cz+d*cos(a)],[sin(a),.115,cos(a)],bark,K.bark,.681+.32*smooth(-.12,1.01,y),j/19*1.591,y)
        ids.push(k)
        if(i&&j)b.indices.push(ring[i-1][j-1],ring[i-1][j],k,ring[i-1][j-1],k,k-1)
      }
      ring.push(ids)
    }
    for(let i=0;i<5;i++){
      const a=i*TAU/5+rand()*.855
      const [cx,,cz]=trunk(.27),east=sin(a),south=cos(a)
      b.path([trunk(.71),[cx+.279*east,.211,cz+.245*south],[cx+.593*east,.081,cz+.536*south],[cx+1.29*east,-.217,cz+1.116*south]],.144,bark,K.bark,8,8,.022)
    }
    for(let i=0;i<7;i++){
      const a=(i+.573*rand())*TAU/7
      const h=3.462+rand()*2.106,dist=1.078+rand()*1.634
      const heel=trunk(1.974+rand()*1.091)
      const endX=sin(a)*dist+heel[0],endZ=cos(a)*dist+heel[2]
      const root:P=[lerp(heel[0],endX,.387),lerp(heel[1],h,.417),lerp(heel[2],endZ,.378)]
      const fork:P=[lerp(heel[0],endX,.739),lerp(heel[1],h,.606),lerp(heel[2],endZ,.733)]
      b.path([heel,root,fork,[endX,h,endZ]],.113,bark,K.bark,9,10,.027)
      for(const sign of [-1,1]){
        const f=a+sign*(.399+.512*r())
        const tip:P=[endX+.91*sin(f),h-.791+.999*r(),endZ+.798*cos(f)]
        const base:P=[fork[0]+.581*sin(f),fork[1]+.386*r(),fork[2]+.639*cos(f)]
        b.path([fork,base,tip],.058,bark,K.bark,6,6,.018)
        b.detail(1,()=>{
          for(let j=0;j<3;j++){
            const g=f-1.26+1.36*j+.443*r()
            const end:P=[tip[0]+.657*sin(g),tip[1]+.341*r(),tip[2]+.679*cos(g)]
            b.pole(tip,end,.016,.004,bark,K.bark,4,false)
            edge.detail(1,()=>tuft(edge,end,.467,.447,g,.316+r()*1.362,tone(green,.97+.097*r()),[sin(g),.09,cos(g)],style===4?2:j%2,.119))
          }
        })
      }
      crown(b,edge,rand,endX,h,endZ,1.047+rand()*.796,green,.707+rand()*.219,28)
    }
    crown(b,edge,rand,tilt*6.,5.726,lean*6.,2.284,green,.85,49)
    for(let j=0;j<4;j++){
      const a=j*1.569+rand()*.52
      crown(b,edge,rand,sin(a)*1.391+tilt*5,5.317+rand()*1.59,cos(a)*1.41+lean*5,1.324,green,.812,24)
    }
  })
}
function cypress(b:Brush,e:Brush,city:City,rand:()=>number,x:number,z:number,h:number){
  const y=land(x,z)
  if(y<1)return
  const c=rand()>.5?0x617c67:0x697447
  city.circle(x,z,.24,y+h*.711,'trunk')
  b.cylinder(x,y-.244,z,.259,h*.856,0x714b33,K.bark,7,.067)
  for(let i=0;i<5;i++)crown(b,e,rand,x,y+(i*.143+.319)*h,z,(1-i*.146)*h*.176,c,1.33,17)
}
export function grove(scene:THREE.Scene,light:Light,city:City){
  const rand=rng(897)
  for(let index=0;index<GROVE.length;index+=3){
    const b=new Brush('Sea cherries and linden'),e=new Brush('Moving leaves')
    for(let j=index;j<min(index+3,GROVE.length);j++){
      const [x,z,s,type]=GROVE[j]
      e.push(x,land(x,z),z,0,s,()=>tree(b,e,city,rand,x,z,s,type))
    }
    b.finish(scene,light.mat)
    e.finish(scene,light.mat)
  }
  const b=new Brush('Cypress walks'),e=new Brush('Young growth')
  for(const [x,z,h] of [
    [-7.68,14.329,4.314],[7.131,14.422,5.74],[-17.534,13.69,6.7],[25.91,12.88,4.492],
    [-5.304,-4.05,5.65],[5.306,-3.234,4.562],[-5.358,-20.882,6.978],[5.828,-26.511,6.43],
    [5.26,-33.683,7.36],[-5.078,-32.141,6.431],[5.484,-46.326,7.819],[-7.709,-45.097,7.126],
    [-15.447,-29.947,6.32],[16.262,-33.173,8.61],[27.748,-10.911,6.23],
    [-34.541,-13.69,5.37],[32.519,-5.195,8.371],[-33.41,13.665,5.08],
    [20.985,-43.881,5.56],[-26.614,-35.072,6.51],[35.594,-18.238,4.974],
    [-7.96,89.987,4.814],[-20,91.481,7.131],[21,88.5,5.516]
  ])cypress(b,e,city,rand,x,z,h)
  const free=(x:number,z:number,r:number)=>paved(x,z)<.31&&!city.near(x,z).some(o=>gapAt(o,x,z)<r&&o.tag!=='trunk')
  for(let i=0;i<2854;i++){
    const hill=i>2361
    const x=hill?-23+45*rand():rand()*109-54.5,z=hill?83+rand()*38:rand()*106-60.5
    const y=land(x,z)
    if(y<.64||!free(x,z,.327)||DRAFTS.some(d=>Math.hypot(x-d.x,z-d.z)<d.r))continue
    if((abs(x)<7&&z<31&&!hill)||abs(x+35)<2&&abs(z)<5)continue
    if(hill&&abs(x-trail(z))<4.546)continue
    const s=(.211+rand()**1.7*.837)*(hill?.907:1)
    const col=colors[[0,1,2,3,6][floor(rand()*5)]]
    crown(b,e,rand,x,y+s*.26,z,s,col,.793,10)
    if(i%6===1)tuft(e,[x,y+s*.862,z],s*.749,s*.631,rand()*TAU,rand(),0xd3be99,[.1,.8,.07],2,.05)
  }
  // Ivy falls over the course of the outer masonry, broken at the banners.
  for(let i=0;i<132;i++){
    const side=i%2?-1:1,u=8.729+rand()*21.64,x=u*side,z=29.752-.166*(u-8.84)
    if(abs(u-17.621)<1.36||abs(u-23.63)<1.34)continue
    const y=DECK+(u>26.8?2.546:3.644)
    const n=2+floor(rand()*8)
    for(let j=0;j<n;j++){
      const s=.24+rand()*.358
      const col=rand()>.5?0xa0ba8d:0x98b387
      tuft(e,[x+sin(j*.49)*.249,y-j*.263,z+rand()*.167],s,s*1.21,side*.183,-.062,col,[0,.58,1])
      if(!j)tuft(e,[x,y-.056,z-.126],s*1.142,s*1.12,side*.463,.288,col,[.03,.56,.89],3,.043)
    }
  }
  b.finish(scene,light.mat)
  e.finish(scene,light.mat)
}
