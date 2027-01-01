import * as THREE from 'three'
import {rng,TAU,sin,cos,min,max,abs,lerp,tone,tint,floor,Pair,P} from './lib'
import {Brush,K} from './brush'
import {sheet} from './windcloth'
import {City,land,ground,fullHeight,DECK,LEVEL,HIGH} from './island'
import {C,archedFace,crest,pennant,lantern,barrel,crate,flowerbox,copperBell} from './kit'
import type {Light} from './light'
const PI=Math.PI

// Individual fruit in two offset courses. Variation in ripeness, stems and
// leaves makes the piles readable from the ground as well as overhead.
function produce(b:Brush,x:number,y:number,z:number,kind:number,rand:()=>number){
  b.push(x,y,z,0,1,()=>{
    b.box([0,.031,0],[.959,.043,.818],0x58422e,K.wood)
    for(const k of [-1,1]){
      for(const h of [.087,.172]){
        b.box([0,h,.395*k],[.963,.073,.028],C.cedar,K.wood)
        b.box([.462*k,h,0],[.032,.073,.754],C.oak,K.wood)
      }
      for(const t of [-1,1]){
        b.box([t*.424,.137,k*.351],[.053,.219,.044],C.beam,K.wood)
        for(const h of [.094,.171])b.orb([t*.424,h,k*.411],[.011,.011,.005],C.grey,K.metal,0)
      }
    }
    const pear=kind===2,tomato=kind===0,plum=kind===3
    const col=[0xc53322,0xf59819,0xadc346,0x702750,0xefbc65,0xa9322c][kind]
    const r=plum?.068:pear?.08:.084
    const nx=plum?6:5,nz=plum?5:4
    for(let m=0;m<2;m++)for(let i=0;i<nx-m;i++)for(let j=0;j<nz-m;j++){
      const u=2*i-(nx-m-1),v=2*j-(nz-m-1)
      if(m&&rand()<.179)continue
      const s=r*(.868+.151*rand())
      const ripe=tint(col,pear?0xc5a635:plum?0x49325f:kind===5?0x7cae39:0xffae47,rand()*.482)
      const hue=tone(ripe,.808+rand()*.268)
      const [a,bend]=[rand()*TAU,(rand()-.5)*.717]
      const h=.062+r*(1.151+1.508*m)+(rand()-.5)*.018
      const pos:P=[u*r*1.04,h,v*r*1.066]
      const f=tomato?.857:pear?1.293:plum?1.13:1
      b.local(pos,[bend,a,.543*rand()],[s,s*f,s],()=>{
        b.loft([[-.96,.267,.267],[-.816,.591,.591],[-.437,.887,.887],[-.074,1,1],
          [.411,pear?.747:.923,pear?.747:.923],[.782,pear?.447:.719,pear?.447:.719],
          [1.002,pear?.247:.417,pear?.247:.417],[.826,.111,.111]],hue,K.produce,13,true,
          (p,t)=>[p[0],p[1]+.029*sin(5*t),p[2]])
        if(m===0||kind===1||kind===4||plum&&rand()<.77)return
        b.pole([0,.826,0],[.124,1.331,.025],.047,.029,0x503d1a,K.bark,7)
        if(rand()<.72){
          const leaf=(u:number,v:number):P=>[u*1.011+.043,1.06+.14*sin(u*PI)+.12*u-.059*Math.abs(2*v-1),(.354*v*2-.354)*sin(PI*u)]
          sheet(b,leaf,0x53722b,K.leaves,5,2)
        }
      })
    }
    // A slate label held in a small brass clip.
    b.local([0,.222,.437],[-.269,.041,-.03],[1,1,1],()=>{
      b.box([0,0,0],[.242,.142,.017],0x32282a,K.wood)
      b.box([0,0,.01],[.224,.121,.007],0x183b3f,K.plain)
      b.orb([0,-.056,.019],[.023,.021,.012],C.bronze,K.gold,1)
      const marks=(kind%3)+1
      for(let j=0;j<marks;j++)b.pole([.033*(j-marks/2),-.023,.016],[.033*(j-marks/2)+.014,.031,.016],.006,.004,C.wall,K.plain,5)
    })
  })
}
function awning(b:Brush,color:number){
  for(let j=0;j<9;j++){
    const hue=j%2?0xf4ecd5:color
    const x=(u:number)=>(j+u-4.5)*.447
    const arc=(t:number)=>.152*(1.-(t/2.012)**2)
    const pleat=(u:number,t:number)=>.022*sin(u*2*PI+.331*t)*sin(PI*t)
    const roof=(u:number,t:number,front:boolean):P=>[
      x(u),3.743-.801*t-arc(x(u))*(.84+.064*t)-.143*sin(PI*t)+pleat(u,t),
      -.301+(front?1.599:-1.061)*t]
    for(const f of [true,false])sheet(b,(u,t)=>roof(u,t,f),hue,K.canvas,8,12,(_,t)=>.012*sin(PI*t))
    const hem=(u:number,v:number):P=>{
      const [a,y,z]=roof(u,1,true)
      const edge=.216+.208*Math.sqrt(Math.max(0,1-(u*2-1)**2))
      return [a,y-edge*v,z+.014*sin(u*6.283)+.049*v*v*sin(a*4.03)+.042*v]
    }
    sheet(b,hem,hue,K.canvas,16,6,(_,t)=>.057*t*t)
    if(j%2===0){
      const [a,y,z]=hem(.5,1)
      b.pole([a,y,z],[a,y-.071,z],.009,.008,C.bronze,K.rope,7)
      b.orb([a,y-.092,z],[.026,.028,.026],C.gold,K.gold,1)
    }
  }
  for(const sign of [-1,1]){
    b.beam([1.678*sign,2.628,.774],[1.99*sign,2.915,1.29],.081,.087,C.beam)
    b.path([[1.678*sign,2.341,.771],[1.831*sign,2.522,1.049],[1.99*sign,2.904,1.305]],.024,C.bronze,K.metal,7,11)
  }
}
function stall(b:Brush,city:City,x:number,z:number,a:number,c:number,kind:number){
  const y=ground(x,z)
  const rand=rng(Math.abs(x*391)|0)
  b.push(x,y,z,a,1,()=>{
    for(const k of [-1,1]){
      for(const s of [-1,1]){
        b.cylinder(k*1.683,-.176,.774*s,.088,3.073,C.wood,K.wood,18)
        b.cylinder(k*1.683,2.681,.774*s,.113,.116,C.gold,K.gold,18)
      }
      b.beam([k*1.683,2.645,.774],[k*1.683,3.693,-.282],.136,.123,C.wood)
      b.beam([k*1.683,2.665,-.774],[k*1.683,3.66,-.282],.126,.128,C.wood)
    }
    b.beam([-1.996,3.573,-.299],[2,3.573,-.299],.135,.124,C.wood)
    awning(b,c)
    lantern(b,1.678,2.042,1.11,.742)
    b.box([0,.42,.458],[3.296,.884,.905],C.wood,K.wood)
    b.box([0,.867,.481],[3.484,.152,1.019],C.cedar,K.wood)
    for(let j=-1;j<=1;j++){
      const swatch=(u:number,v:number):P=>[j+(u-.5)*.988,.834-(.578+.054*sin(u*PI))*v,.949+.014*sin(14*u+v*.21)+.042*v]
      sheet(b,swatch,j===0?c:C.wall,K.canvas,16,9,(_,v)=>.013*v)
      crest(b,j,.537,.996,.374,j===0?C.gold:c)
      b.detail(1,()=>produce(b,j*1.054,.947,.477,(kind+j+1)%6,rand))
    }
    for(const k of [-1,1])b.box([k*1.597,.481,.932],[.136,.894,.099],C.beam,K.wood)
    b.box([0,.119,.927],[3.29,.18,.115],C.wood,K.wood)
    barrel(b,-1.325,0,-.504,.926)
    crate(b,1.091,0,-.592,.798)
  })
  city.box(x,z,3.622,1.989,y+1.239,a,'market',y-.48)
  city.box(x,z,3.942,2.515,y+3.624,a,'canopy',y+2.684)
}
function bench(b:Brush,city:City,x:number,z:number,a:number){
  const y=ground(x,z)
  b.push(x,y,z,a,1,()=>{
    const iron=0x2c4543,wood=0xa96537
    for(const s of [-1,1]){
      const x=s*1.079
      for(const k of [-1,1]){
        b.path([[x,.49,k*.214],[x,.296,k*.122],[x,.104,k*.222],[x,.038,k*.308]],.042,iron,K.metal,9,11,.031)
        b.cylinder(x,0,k*.306,.079,.033,C.bronze,K.metal,12,.054)
      }
      b.path([[x,1.101,-.396],[x,.587,-.301],[x,.483,-.229],[x,.478,.294]],.037,iron,K.metal,9,13)
      b.orb([x,1.11,-.395],[.054,.051,.054],C.bronze,K.gold,2)
      b.detail(1,()=>{
        b.torus([x,.252,0],.124,.018,iron,K.metal,18,[0,PI/2,0])
        b.path([[x,.782,-.295],[x,.769,.07],[x,.69,.228],[x,.555,.211]],.034,iron,K.metal,10,16)
        b.path([[x,.819,-.289],[x,.807,.073],[x,.784,.173]],.039,wood,K.wood,9,11,.027)
      })
    }
    for(let j=0;j<4;j++){
      const p=(j-1.5)*.163
      b.box([0,.541+.192*p*p,p],[2.794,.078,.146],tone(wood,1.+.113*cos(j*4.1)),K.wood)
      for(const s of [-1,1])b.orb([s*1.079,.582+.192*p*p,p],[.014,.008,.014],C.bronze,K.metal,0)
    }
    for(let j=0;j<3;j++){
      const z=-.277-.029*j,y=.71+j*.153
      b.box([0,y,z],[2.804,.135,.064],tone(wood,1.07-.05*j),K.wood,[-.179,0,0])
      for(const s of [-1,1])b.orb([s*1.079,y,z+.033],[.016,.016,.008],C.bronze,K.metal,1)
    }
    b.pole([-1.079,.271,0],[1.079,.271,0],.038,.038,iron,K.metal,10)
    b.box([0,1.,-.289],[.362,.096,.022],C.bronze,K.gold,[-.179,0,0])
  })
  city.box(x,z,2.836,.691,y+.629,a,'seat')
}
function signpost(b:Brush,city:City,x:number,z:number,a:number,west:number,east:number){
  const y=land(x,z)
  const bronze=0xbc8046,foil=0xf6c675,edge=0x805437,oak=0x77422b
  const flat:P=[PI/2,0,0]
  b.push(x,y,z,a,1,()=>{
    b.cylinder(0,-.252,0,.105,3.826,oak,K.wood,18,.083)
    b.loft([[0,.172,.172],[.053,.188,.188],[.104,.176,.176],[.494,.128,.128],[.542,.14,.14],
      [.582,.129,.129],[.676,.102,.102]],C.grey,K.metal,24)
    for(const h of [.1,.544,1.93,3.109,3.52])b.torus([0,h,0],h<.11?.174:h<1?.135:.098,.017,bronze,K.gold,25,flat)
    b.loft([[3.53,.103,.103],[3.617,.149,.149],[3.701,.073,.073],[3.78,.041,.041]],C.peacock,K.metal,22)
    b.orb([0,3.804,0],[.066,.092,.066],foil,K.gold,3)
    for(const s of [-1,1])b.push(0,2.551+.265*s,0,.115*s,1,()=>{
      const index=s===1?east:west
      const blue=[0x743832,0x1e4f68,0x246457,0x3e4161,0x2e6755,0x814433,0x205771][index]
      b.dressed([.605*s,0,0],[1.681,.441,.134],oak,K.wood,.028)
      // A solid tapered tip with a metal shoe wrapping around the end grain.
      for(const side of [-1,1])b.face([1.417*s,.217,.057*side],[1.417*s,-.217,.057*side],[1.696*s,0,.057*side],oak,K.wood)
      for(const h of [-1,1])b.beam([1.415*s,h*.205,0],[1.684*s,0,0],.029,.132,bronze,K.gold)
      b.orb([s*1.679,0,0],[.033,.032,.07],foil,K.gold,2)
      for(const dir of [-1,1])b.push(0,0,0,dir<0?PI:0,1,()=>{
        const q=s*dir
        const p=(u:number,v:number,t=.093):P=>[q*u,v,t]
        b.dressed(p(.752,0,.071),[1.208,.343,.024],bronze,K.gold,.011)
        b.dressed(p(.752,0,.083),[1.169,.311,.013],blue,K.plain,.006)
        const cx=q*.752
        b.quad([cx-.559,-.136,.091],[cx+.559,-.136,.091],[cx+.559,.136,.091],[cx-.559,.136,.091],
          blue,K.inlay,1,[.223,1-(index+.978)/8,.777,1-(index+.022)/8])
        for(const v of [-1,1]){
          b.beam(p(1.39,v*.126),p(1.552,0),.035,.018,foil,K.gold)
          for(const u of [.188,1.316])b.orb(p(u,.122*v),[.012,.012,.006],foil,K.gold,1)
          b.beam(p(.384,v*.129),p(1.12,v*.129),.005,.006,foil,K.gold)
        }
        b.orb(p(0,0,.075),[.137,.139,.064],edge,K.gold,3)
        b.torus(p(0,0,.121),.104,.014,foil,K.gold,27)
        b.orb(p(0,0,.123),[.097,.097,.018],blue,K.enamel,3)
        crest(b,0,0,.144,.133)
      })
    })
    b.dressed([.301,3.505,.008],[1.043,.069,.093],C.wood,K.wood,.01)
    b.path([[.098,3.116,.021],[.141,3.246,.021],[.349,3.391,.021],[.526,3.458,.021]],.019,bronze,K.gold,8,14)
    b.torus([.653,3.442,.022],.046,.011,bronze,K.gold,22,[0,1.571,0])
    copperBell(b,.653,3.243,.022,.29)
    // Recess the feet in the ground on the hillside. Strap centres match
    // the iron bands under the trough, even when the post is rotated.
    for(const side of [-1,1]){
      const u=.127+side*.344*1.303
      const v=.29
      const grade=land(x+u*cos(a)+v*sin(a),z-u*sin(a)+v*cos(a))-y
      b.dressed([u,.071,v],[.217,.116,.404],C.slate,K.stone,.026)
      b.dressed([u,Math.min(grade,.0)*.5-.011,v],[.246,.117-Math.min(grade,.0),.439],C.grey,K.stone,.021)
      b.beam([u,.127,v-.176],[u,.127,v+.176],.081,.046,bronze,K.metal)
      b.beam([u,.156,.116],[u*.057,.108,.051],.061,.071,C.grey,K.metal)
    }
    flowerbox(b,.127,.295,.29,1.303,71)
  })
  city.circle(x,z,.139,y+3.89,'sign')
  city.box(x+.127*cos(a)+.29*sin(a),z-.127*sin(a)+.29*cos(a),1.335,.412,y+.463,a,'trough',y-.34)
  for(const s of [-1,1]){
    const yaw=a+.115*s
    city.box(x+cos(yaw)*.741*s,z-sin(yaw)*.741*s,1.81,.142,y+2.778+s*.265,yaw,'fingerboard',y+2.329+s*.265)
  }
}
function fence(b:Brush,city:City,from:Pair,to:Pair,n:number,stone=false){
  const dx=to[0]-from[0],dz=to[1]-from[1]
  const p=(i:number,h:number):P=>{
    const x=from[0]+dx*i/n,z=from[1]+dz*i/n
    return [x,land(x,z)+h,z]
  }
  for(let i=0;i<=n;i++){
    const [x,y,z]=p(i,0)
    const w=stone?.367:.187
    b.box([x,y+.513,z],[w,1.273,w],stone?C.limestone:C.wood,stone?K.stone:K.wood)
    b.box([x,y+1.142,z],[w*1.268,.116,w*1.268],stone?C.corner:C.cedar,stone?K.stone:K.wood)
    if(stone&&i%3===0)lantern(b,x,y+1.293,z,.83)
    if(i===n)break
    for(const h of [.419,.902])b.beam(p(i,h),p(i+1,h),.156,.115,stone?C.slate:C.cedar,stone?K.metal:K.wood)
    const [xx,yy,zz]=p(i+.5,0)
    city.box(xx,zz,Math.hypot(dx,dz)/n+.142,w,yy+1.031,Math.atan2(-dz,dx),'fence')
  }
}
export function market(scene:THREE.Scene,light:Light,city:City){
  const b=new Brush('Merchants and harbour')
  for(const [x,z,a,c,k] of [
    [-8.74,9.807,1.499,C.red,0],[8.986,9.221,-1.454,C.teal,3],
    [20.942,12.801,3.147,0xf5a539,2],[-16.93,4.257,.091,C.flag,1],
    [-17.772,-22.526,.101,0xdd6250,3],[49.191,4.712,.03,0x35648c,1]
  ]){
    const counter=new Brush('Market awning')
    stall(counter,city,x,z,a,c,k);counter.finish(scene,light.mat)
  }
  for(const [x,z,a] of [[-5.587,13.616,2.503],[5.75,13.539,-2.365],[-6.318,4.901,.89],[6.207,4.733,-.811],
    [9.826,-22.203,0],[-10.14,-22.083,.031],[-8.281,-16.556,3.089],[-4.416,90.798,1.132],[13.741,4.603,.127],
    [-26.436,12.141,3.139],[-41.955,-4.289,0]])bench(b,city,x,z,a)
  // Landmark indices at either end, in the same order as the atlas.
  for(const [x,z,a,l,r] of [[-5.919,95.6,1.113,5,6],[3.617,24.194,-.163,2,1],[-3.376,1.289,.519,2,3],
    [31.682,5.19,.163,0,1],[4.669,-13.806,-.145,3,4],[-28.21,5.121,1.242,0,2]])signpost(b,city,x,z,a,l,r)
  for(const [x,z] of [[-13.387,5.109],[17.682,11.549],[-20.743,7.193],[-28.298,12.117],
    [-35.03,-2.114],[26.265,8.866],[8.861,15.869],[38.86,-17.569],[-5.55,18.531]]){
    const y=land(x,z)
    barrel(b,x,y,z,.932);city.circle(x,z,.403,y+.912,'barrel')
    crate(b,x+.805,y,z+.36,.779);city.box(x+.805,z+.36,.764,.786,y+.658,0,'crate')
  }
  fence(b,city,[-9.692,100.8],[-6.413,89.4],5)
  fence(b,city,[2.716,101.8],[3.524,88.51],6)
  fence(b,city,[-8.567,84.806],[-18.36,85.716],4)
  fence(b,city,[8.71,85.427],[21.941,86.811],5)
  fence(b,city,[-44.221,11.397],[-35.724,11.874],4)
  fence(b,city,[31.711,-34.633],[30.964,-26.48],4,true)
  fence(b,city,[-27.422,-16.285],[-17.859,-16.841],4,true)
  fence(b,city,[19.234,-16.589],[27.016,-16.317],3,true)
  for(const k of [-1,1]){
    fence(b,city,[k*5.19,-29.427],[k*5.174,-37.119],4,true)
    fence(b,city,[k*8.664,-42.896],[k*17.793,-43.521],4,true)
  }
  b.finish(scene,light.mat)
}
