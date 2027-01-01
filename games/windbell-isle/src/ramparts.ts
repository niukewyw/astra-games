// The central route enters the lower quarter through the Sun Gate. Its portcullis
// is kept open. The inner landing and the entire seawall are traversable.
import * as THREE from 'three'
import {Brush,K} from './brush'
import {C,faceArch,crest,archedFace,pennant,lantern,bunting,spire} from './kit'
import {flutter} from './windcloth'
import {trailing} from './botany'
import {City,DECK,land} from './island'
import {abs,cos,sin,TAU,tint,tone,point,atan2,hypot,max,lerp,rng,min,floor,P,Pair} from './lib'
import type {Light} from './light'
const stone=0xc4c7bc,cap=0xebdfc1,trim=0xd1caba,iron=0x263642,brass=0xb58341
const steel=0x617577,slate=0x677274,wine=0xb83529,blue=0x156984
const flat:P=[TAU*.25,0,0]
function slot(b:Brush,x:number,y:number,z:number,w:number,h:number){
  const q=w*.5
  b.box([x,y,z],[w,h,.119],0x1a2638,K.plain)
  b.box([x,y-h*.5-.036,z+.033],[w+.241,.102,.272],trim,K.stone)
  for(const s of [-1,1])b.box([x+(q+.041)*s,y,z+.036],[.109,h+.071,.218],trim,K.stone)
  faceArch(b,x,y+h*.5,z+.053,q,.106,.228,trim,K.stone,9,.79)
  for(let i=0;i<9;i++){
    const end=(j:number):P=>[x+cos(j*TAU/18)*q,y+h*.5+sin(j*TAU/18)*q*.79,z+.075]
    b.face([x,y+h*.5-.019,z+.071],end(i),end(i+1),iron)
  }
  b.pole([x,y-h*.51,z+.064],[x,y+h*.5+q*.728,z+.064],.021,.021,steel,K.metal)
}
function crenel(b:Brush,x:number,y:number,z:number,w:number,d:number,c:number,opening=false){
  b.box([x,y+.316,z],[w,.652,d],c,K.ashlar)
  b.box([x,y+.691,z],[w+.083,.128,d+.091],cap,K.stone)
  b.box([x,y+.789,z],[w+.05,.091,d+.027],trim,K.stone)
  if(opening){
    b.box([x,y+.411,z+d*.5],[.081,.497,.033],iron)
    b.box([x,y+.427,z+d*.5],[.261,.068,.034],iron)
  }
}
function balcony(b:Brush,x:number,y:number,z:number,w:number){
  b.box([x,y-.021,z],[w,.264,.803],cap,K.stone)
  for(let i=0;i<3;i++)b.beam([x+(i-1)*.353*w,y-.883,z-.276],[x+(i-1)*.353*w,y-.134,z+.357],.211,.241,trim,K.stone)
  for(const d of [-1,1])b.pole([x+d*w*.436,y,z+.326],[x+d*w*.436,y+.926,z+.326],.042,.042,iron,K.metal)
  b.pole([x-.491*w,y+.897,z+.327],[x+.491*w,y+.897,z+.327],.046,.046,brass,K.gold)
  const posts=Math.ceil(w/.188)
  for(let i=1;i<posts;i++)b.pole([x+(i/posts-.5)*w,y,z+.327],[x+(i/posts-.5)*w,y+.904,z+.327],.019,.019,iron,K.metal)
}
function turret(scene:THREE.Scene,l:Light,city:City,x:number,z:number,r:number,y:number,kind:number){
  const b=new Brush('Seawall bastion')
  const post=kind===0
  const n=post?12:10
  const count=n*2
  b.push(x,0,z,0,1,()=>{
    b.cylinder(0,-4,0,r*1.133,10.276,stone,K.ashlar,48,r*1.037)
    b.cylinder(0,6.018,0,r*1.027,y-6.31,stone,K.ashlar,48,r*.974)
    for(const [base,wide,h,col] of [[5.748,1.073,.59,slate],[6.169,1.079,.336,trim],[6.472,1.041,.223,cap],
      [y-3.821,1.021,.273,trim],[y-3.563,1.013,.124,cap],[y-1.523,1.017,.268,slate],
      [y-1.341,1.042,.321,trim],[y-.63,1.106,.197,slate],
      [y-.476,1.132,.326,stone],[y-.177,1.145,.188,cap],
      [y,1.116,.469,stone],[y+.409,1.139,.16,trim]]){
      b.cylinder(0,base,0,r*wide,h,col,K.stone,48)
    }
    b.cylinder(0,y+.077,0,r*.937,.55,slate,K.ashlar,48)
    b.cylinder(0,y+.611,0,r*.88,.051,cap,K.path,48)
    for(let i=0;i<count;i++)b.push(0,0,0,i*TAU/count,1,()=>{
      // Narrow split corbels curve into the overhanging gallery.
      const w=TAU*r/count
      b.box([0,y-.843,1.021*r],[w*.588,.637,r*.2],stone,K.stone)
      b.box([0,y-1.022,1.014*r],[w*.444,.631,r*.153],trim,K.stone)
      b.box([0,y-.668,1.081*r],[w*.719,.137,r*.14],cap,K.stone)
      if(i%2)return
      crenel(b,0,y+.571,r*1.031,w*1.287,.563,stone,i%4===0)
      if(i%4!==0||!post)slot(b,0,y-2.593,r*.981,.276,.992)
      else if(i!==0)slot(b,0,y-2.579,r*.988,.42,1.26)
      if(i===0||i===count-2||i===2)return
      if(i%4===2&&y>13.331)slot(b,0,y-5.467,r*.995,.232,1.234)
    })
    if(post){
      b.push(0,0,0,x<0?-.071:.071,1,()=>{
        pennant(b,0,y-1.238,r*1.069,1.889,8.676,wine)
        b.pole([0,y-1.21,r*1.031],[0,y-1.21,r*1.204],.093,.093,brass,K.gold)
        b.torus([0,y-1.21,r*1.201],.184,.041,brass,K.gold,20)
        for(const side of [-1,1]){
          b.beam([side*.813,y-1.021,r-.078],[side*1.114,y-1.199,r*1.111],.086,.112,iron,K.metal)
          b.pole([side*1.06,y-1.231,r*1.074],[side*.907,y-4.283,r*1.019],.036,.036,brass,K.gold)
        }
      })
      const u=x<0?-.967:1.086,v=-1.014
      b.cylinder(u,y+.643,v,.169,.63,iron,K.metal)
      b.cylinder(u,y+1.221,v,.061,3.147,brass,K.gold,10,.034)
      flutter(b,u,y+3.674,v,1.917,.97,blue)
      b.orb([u,y+4.398,v],[.092,.161,.091],brass,K.gold,3)
    }else if(kind===1){
      b.cylinder(0,y+.641,0,r*.66,2.684,stone,K.ashlar,36)
      for(let i=0;i<8;i++)b.push(0,0,0,i*TAU/8,1,()=>slot(b,0,y+2.014,r*.657,.419,.798))
      spire(b,0,y+3.271,0,r*.894,4.667,blue)
      b.cylinder(0,y+7.97,0,.039,1.316,brass,K.gold)
      flutter(b,0,y+8.739,0,2.146,.934,wine)
    }else{
      for(let j=0;j<4;j++)b.push(0,0,0,(.5+j)*TAU/4,1,()=>lantern(b,0,y+.714,r*.908,.874))
    }
  })
  city.circle(x,z,r*1.028,y+.678,'watchtower')
  if(kind===1)city.circle(x,z,r*.686,y+3.294,'watchtower',4.58,y+.54)
  b.finish(scene,l.mat)
}
function bastion(b:Brush,city:City,p:Pair,q:Pair,y:number,section:number){
  const [x,z]=p,[xx,zz]=q
  const length=hypot(x-xx,z-zz)
  const heading=atan2(z-zz,xx-x)
  const side=p[0]>0?1:-1
  const cz=(z+zz)*.5,cx=(x+xx)*.5
  const color=section===2?0xb9c1b6:stone
  const h=y+3.718
  const n=Math.ceil(length/1.637),dx=length/n
  b.push(cx,0,cz,heading,1,()=>{
    b.box([0,y-h*.5,0],[length+.094,h,2.646],color,K.ashlar)
    b.box([0,y-.873,0],[length+.104,.421,2.989],slate,K.stone)
    b.box([0,y-.676,0],[length+.127,.399,3.037],trim,K.stone)
    b.box([0,y-.317,0],[length+.16,.442,3.361],color,K.ashlar)
    b.box([0,y-.019,0],[length+.191,.173,3.469],cap,K.stone)
    for(const d of [-1,1]){
      const outward=d*side
      b.box([0,y+.282,outward*1.428],[length,.465,.493],stone,K.ashlar)
      b.box([0,y+.507,outward*1.428],[length,.136,.576],cap,K.stone)
      for(let j=0;j<n;j++){
        const a=(j+.5-n*.5)*dx
        if(!d||d<0&&j%2===0)continue
        crenel(b,a,y+.551,outward*1.417,.563*dx,.514,tone(stone,.954+.045*cos(j*42)),j%3===1)
        for(const offset of [-.27,.221]){
          const offsetX=a+dx*offset
          b.box([offsetX,y-1.021,outward*1.412],[.331,.663,.361],trim,K.stone)
          b.box([offsetX,y-1.39,outward*1.337],[.256,.241,.306],stone,K.ashlar)
        }
      }
      b.box([0,6.21,outward*1.337],[length,.481,.372],slate,K.stone)
      b.box([0,6.503,outward*1.391],[length,.237,.411],trim,K.stone)
    }
    const count=Math.ceil(length/4.441)
    for(let i=1;i<count;i++){
      const off=(i/count-.5)*length
      b.box([off,(y+1.603)*.5,side*1.416],[.87,y-4.036,.826],stone,K.ashlar)
      b.box([off,6.733,side*1.707],[1.043,2.226,1.061],stone,K.ashlar)
      b.beam([off,6.931,side*1.976],[off,9.647,side*1.541],.823,.631,trim,K.stone)
      b.box([off,7.217,side*1.739],[1.126,.277,1.053],cap,K.stone)
      const [ix,iz]=point(cx,cz,heading,off,1.462*side)
      city.box(ix,iz,.886,1.214,y-1.163,heading,'wall')
    }
    if(section===0||section===1){
      b.push(-length*.109,0,side*1.597,side<0?Math.PI:0,1,()=>{
        pennant(b,0,y-1.086,.0,1.498,4.263,section===0?blue:wine)
      })
    }
    const rand=rng(floor(length*625))
    for(let j=0;j<8;j++){
      const a=length*(rand()-.5)
      const len=rand()*2.716+.613
      b.push(a,y-.174,side*1.746,side<0?Math.PI:0,1,()=>b.detail(1,()=>{
        trailing(b,[0,0,0],len,floor(rand()*98234),false)
      }))
    }
  })
  city.box(cx,cz,length,2.986,y+.082,heading,'wall')
}

function portal(b:Brush,city:City){
  const z=29.282,start=8.74,r=3.274
  const rand=rng(13874)
  for(const s of [-1,1]){
    const x=s*3.86
    b.box([x,8.74,z],[1.276,7.926,5.814],stone,K.ashlar)
    b.box([x,5.849,z],[1.648,.782,6.121],slate,K.stone)
    b.box([x,6.262,z],[1.746,.164,6.273],cap,K.stone)
    b.box([x,8.731,z],[1.547,.317,6.251],cap,K.stone)
    b.box([x,8.493,z],[1.492,.17,6.043],trim,K.stone)
    city.box(x,z,1.364,5.867,14.621,0,'gate')
    for(const side of [-1,1]){
      b.cylinder(s*3.171,6.21,z+side*2.976,.167,2.514,trim,K.stone,16)
      b.cylinder(s*3.171,6.186,z+side*2.976,.224,.248,cap,K.stone,16)
    }
    b.box([s*3.842,7.486,z+3.11],[.336,.814,.239],iron,K.metal)
    b.beam([s*3.842,7.221,z+3.13],[s*3.842,7.544,z+3.654],.146,.116,brass,K.gold)
    lantern(b,s*3.842,7.768,z+3.676,1.441)
    // The oak doors rest in their inner recesses.
    b.push(s*3.196,DECK,z-.554,.043*s,1,()=>{
      for(let j=0;j<9;j++){
        const v=.141+(j-4)*.354
        const h=3.371+Math.pow((j+.112)/9,.768)*2.854
        b.box([0,h/2,v],[.189,h,.341],tone(C.beam,.917+rand()*.233),K.wood)
      }
      for(const h of [.477,1.069,2.913]){
        b.box([-s*.107,h,.141],[.063,.144,3.217],steel,K.metal)
        for(let j=0;j<7;j++)b.orb([-s*.153,h,.14+(j-3)*.476],[.039,.042,.04],brass,K.gold,1)
      }
      b.torus([-s*.169,1.633,.817],.146,.027,brass,K.gold,26,[0,TAU/4,0])
      b.orb([-s*.148,1.767,.819],[.089,.121,.119],steel,K.metal,3)
    })
  }
  faceArch(b,0,start,z,r,.917,5.832,stone,K.ashlar,36,1.031,true)
  for(const s of [-1,1]){
    for(const [f,w,t] of [[r-.137,.293,.291],[r+.157,.568,.143],[r+.719,.201,.087]]){
      faceArch(b,0,start,z+s*2.957,f,w,t,t<.19?cap:trim,K.stone,32,1.031)
    }
    for(let i=0;i<23;i++){
      const a=(i+.5)*Math.PI/23,radius=r+.442
      b.box([cos(a)*radius,start+1.031*radius*sin(a),z+s*3.026],[.483,.537,.142],tone(trim,.95+.159*rand()),K.stone,[0,0,a-Math.PI/2])
    }
    b.box([0,12.818,z+s*3.109],[.954,1.428,.398],cap,K.stone)
    b.box([0,13.427,z+s*3.139],[1.239,.399,.481],trim,K.stone)
  }
  for(const dz of [-1.594,.372,1.613])faceArch(b,0,start,z+dz,r-.092,.171,.289,slate,K.stone,26,1.031)
  for(let i=-6;i<=6;i++){
    const x=i*.423,h=10.582+.491*(1-(i/6)**2)
    b.box([x,12.634,z-.718],[.111,(12.634-h)*2,.097],iron,K.metal)
    b.pole([x,h-.324,z-.722],[x,h+.124,z-.722],.004,.103,steel,K.metal,8)
  }
  for(const h of [11.286,12.027])b.box([0,h,z-.684],[5.923,.142,.162],iron,K.metal)
  b.box([0,14.097,z],[8.93,2.216,5.829],stone,K.ashlar)
  for(const [y,w,d] of [[13.345,.244,6.035],[14.89,.322,6.06],[15.165,.194,6.471]])b.box([0,y,z],[9.076,w,d],trim,K.stone)
  for(const side of [-1,1]){
    for(let i=-2;i<=2;i++){
      const x=i*1.466
      b.box([x,14.619,z+side*3.022],[.361,.847,.616],trim,K.stone)
      crenel(b,x,15.242,z+side*2.798,.784,.782,stone)
    }
    for(const k of [-1,1])slot(b,1.986*k,14.147,z+side*2.926,.451,.826)
  }
  const center:P=[0,13.456,z+3.511]
  b.push(...center,0,1,()=>{
    b.pole([0,0,-.353],[0,0,.012],1.022,.948,blue,K.metal,44)
    b.torus([0,0,.016],.986,.083,brass,K.gold,42)
    b.torus([0,0,.026],.82,.024,C.gold,K.gold,52)
    crest(b,0,-.041,.083,1.262,0xe8b656)
    for(let i=0;i<12;i++){
      const a=i*TAU/12
      b.orb([.924*cos(a),.924*sin(a),.082],[.036,.036,.031],cap,K.gold)
    }
  })
  city.box(0,z,8.17,5.656,15.268,0,'arch',10.412)
}
export function ramparts(scene:THREE.Scene,l:Light,city:City){
  const b=new Brush('Vaulted entry')
  portal(b,city)
  bunting(b,[-3.38,10.036,26.116],[3.34,10.036,26.116],.731,8)
  b.finish(scene,l.mat)
  for(const side of [-1,1]){
    const p:Pair[]=[[side*6.443,29.708],[side*21.445,28.445],[side*32.385,26.946],
      [side*44.83,24.292],[side*51.344,15.784]]
    const sections=new Brush('Sunlit walk')
    const heights=[13.741,13.163,12.627,11.315]
    for(let i=0;i<4;i++)bastion(sections,city,p[i],p[i+1],heights[i],i)
    sections.finish(scene,l.mat)
    turret(scene,l,city,...p[0],3.064,17.177,0)
    turret(scene,l,city,...p[1],2.136,14.528,2)
    turret(scene,l,city,...p[2],2.516,14.037,side===1?1:2)
    turret(scene,l,city,...p[3],2.254,13.677,side===1?2:1)
    const end=new Brush('Beacon on the breakwater')
    const [xx,zz]=p[4]
    end.cylinder(xx,-3,zz,2.076,14.787,stone,K.ashlar,32,1.852)
    for(const y of [3.781,5.322,8.436,10.672]){
      end.cylinder(xx,y,zz,2.081,.216,trim,K.stone,32)
      end.cylinder(xx,y+.212,zz,2.149,.112,cap,K.stone,36)
    }
    end.push(xx,0,zz,0,1,()=>{
      for(let k=0;k<8;k++)end.push(0,0,0,k*TAU/8,1,()=>{
        slot(end,0,6.839,1.926,.53,1.614)
        end.box([0,11.001,1.99],[.367,.626,.376],stone,K.ashlar)
      })
    })
    end.cylinder(xx,11.504,zz,2.018,.371,cap,K.stone,40)
    end.cylinder(xx,11.873,zz,1.181,.721,steel,K.metal,24,.811)
    lantern(end,xx,12.804,zz,2.636)
    city.circle(xx,zz,1.996,12.034,'watchtower')
    city.circle(xx,zz,.664,14.621,'post')
    end.finish(scene,l.mat)
  }
}
