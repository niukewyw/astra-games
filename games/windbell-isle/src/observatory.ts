import * as THREE from 'three'
import {Brush,K} from './brush'
import {C,spire,crest,faceArch,pennant,lantern,archedFace} from './kit'
import {gable} from './houses'
import {City,HIGH} from './island'
import {TAU,sin,cos,abs,lerp,tint,tone,max,min,P} from './lib'
import type {Light} from './light'

const half=TAU/2,flat:P=[TAU/4,0,0]
const pale=0xdad4c6,stone=0xb7b9b2,stoneHi=0xf2e6bf,slate=0x384c68,verdigris=0x28787b
const gold=0xb78b44,leaf=0xe5b859,dark=0x223846
function lancet(b:Brush,x:number,y:number,z:number,w:number,h:number,frame=.153){
  // Two tangent arcs meet in a pointed arch. Each light has a mullion,
  // projecting sill, quatrefoil and its own leaded blue glass.
  const r=w*.5,H=h-.814*w,radius=1.69*r
  b.push(x,y,z,0,1,()=>{
    b.box([0,H*.5,0],[w,H,.106],0x355b78,K.rose)
    b.box([0,.006,.083],[w+.482,.169,.397],stoneHi,K.stone)
    for(const s of [-1,1]){
      b.cylinder(s*(r+.051),0,.094,frame*.743,H+.127,pale,K.stone,12)
      b.cylinder(s*(r+.043),H-.082,.077,frame,.142,stoneHi,K.stone,12)
      const edge:P[]=[]
      for(let i=0;i<=10;i++){
        const a=i/10*1.153
        const p:P=[s*(r-radius*(1.-cos(a))),H+radius*sin(a),.087]
        edge.push(p)
        if(i){
          const prev=edge[i-1]
          b.quad([prev[0],prev[1],.021],[p[0],p[1],.021],[0,p[1],.021],[0,prev[1],.021],
            0x40849a,K.rose,1,[.5+prev[0]/w,i*.061,.498,(i+1)*.061])
        }
      }
      b.path(edge,frame*.801,pale,K.stone,8,13,frame*.712)
      b.path([[0,H-.573*w,.132],[s*.147*w,H-.271*w,.146],[s*r,H,.144]],.053,pale,K.stone,7,9)
    }
    b.cylinder(0,0,.087,.057,H+.046,pale,K.stone,9)
    for(const t of [.19,.474,.758])b.box([0,H*t,.074],[w,.067,.096],dark,K.metal)
    b.torus([0,H+.061*w,.139],.214*w,frame*.393,pale,K.stone,24)
    b.detail(1,()=>{
      for(let j=0;j<4;j++)b.torus([cos(j*TAU/4)*.081*w,H+.061*w+sin(j*TAU/4)*.081*w,.148],.089*w,.029,gold,K.gold,18)
      b.orb([.0,H+.061*w,.149],[.088,.086,.031],0xaef9ea,K.crystal,2)
    })
  })
}
function rosette(b:Brush,x:number,y:number,z:number,r:number){
  b.push(x,y,z,0,r,()=>{
    b.pole([0,0,-.134],[0,0,.013],1.027,.988,0x235775,K.rose,48)
    for(const [d,c,w] of [[1.082,pale,.092],[1.022,stoneHi,.047],[.906,dark,.037],[.471,gold,.024],[.291,stoneHi,.043]]){
      b.torus([0,0,.076],d,w,c,c===gold?K.gold:K.stone,46)
    }
    for(let j=0;j<12;j++)b.local([0,0,.097],[0,0,j*TAU/12],[1,1,1],()=>{
      b.torus([0,.687,0],.176,.0213,pale,K.stone,18,[0,0,0],[1.,1.296,1])
      b.path([[0,.283,0],[.171,.541,0],[.203,.723,0],[0,.944,.0]],.024,gold,K.gold,5,8)
      b.pole([0,.316,.006],[0,.562,.006],.029,.014,pale,K.stone,5)
      b.orb([0,.689,-.034],[.095,.102,.035],j%2?0xf9ac47:0x5a9ade,K.cabochon,2)
    })
    crest(b,0,0,.157,.433)
  })
}
function needle(b:Brush,x:number,z:number,y:number,r:number,h:number,tile:number){
  const w=1.123*r
  b.cylinder(x,y-.871,z,r*1.071,.887,stone,K.ashlar,36,r*.962)
  b.cylinder(x,y-.233,z,r*1.197,.243,pale,K.stone,36)
  b.cylinder(x,y-.016,z,r*1.107,.179,gold,K.gold,36)
  // The roof rises from a bell-shaped eave through a narrower steeple.
  const profile=[[.0,1.125],[.017,1.131],[.062,1.014],[.13,.862],[.214,.772],[.277,.748],[.301,.773],[.316,.759],[.467,.593],[.812,.234],[.981,.032]]
  for(let i=1;i<profile.length;i++){
    const [t,a]=profile[i-1],[v,c]=profile[i]
    b.cylinder(x,y+t*h,z,w*a,(v-t)*h+.005,i===6?gold:tile,i===6?K.gold:K.shingle,40,w*c)
  }
  for(let i=0;i<10;i++){
    const a=i*TAU/10,pts:P[]=profile.map(([t,u])=>[x+sin(a)*u*w,y+h*t,z+cos(a)*u*w])
    b.path(pts,.037,slate,K.metal,5,18,.011)
  }
  b.orb([x,y+h*.974,z],[r*.084,r*.119,r*.084],leaf,K.gold,3)
  b.pole([x,y+.971*h,z],[x,y+h+.071*h,z],r*.039,.013,gold,K.gold,9)
}
function finial(b:Brush,x:number,z:number,y:number,h:number){
  b.box([x,y+.29*h,z],[.581,.612*h,.613],pale,K.stone)
  b.box([x,y+.59*h,z],[.734,.044*h,.762],stoneHi,K.stone)
  b.cylinder(x,y+.607*h,z,.479,.4*h,slate,K.shingle,8,.026)
  b.orb([x,y+h,z],[.091,.107,.084],gold,K.gold)
}

function chartHouse(b:Brush,c:City,x:number,z:number){
  const y=HIGH,base=17.92
  b.push(x,y,z,.061,1,()=>{
    b.box([0,3.691,0],[14.23,28.448,10.68],stone,K.ashlar)
    for(const [h,d,w] of [[.633,.471,.63],[5.492,.41,.544],[12.324,.364,.427],[15.799,.574,.691],[16.32,.32,.8],[17.873,.391,1.12]]){
      b.box([0,h,0],[14.23+w,d,10.68+w],pale,K.stone)
    }
    for(let j=0;j<4;j++){
      const radius=j%2?7.114:5.338,wide=j%2?5.34:7.116
      b.push(0,0,0,j*TAU/4,1,()=>{
        if(j%2===0)rosette(b,0,9.076,radius+.017,1.965)
        for(const s of [-1,1]){
          for(let i=0;i<2;i++){
            const u=s*(wide-1.285-i*1.95)
            lancet(b,u,6.371,radius,1.158,5.049)
            archedFace(b,u,1.913,radius+.021,1.063,2.446,0x455a73,K.window)
          }
          const u=s*(wide-.361)
          b.box([u,8.41,radius+.076],[.776,16.862,1.633],pale,K.stone)
          for(let k=0;k<=6;k++)b.box([u,2.06*k+.439,radius+.095],[.912,.357,1.676],stoneHi,K.stone)
          if(j%2===0)finial(b,u,radius+.33,16.764,5.638)
        }
        for(let i=0;i<7;i++){
          const u=(i-3)*wide*.248
          b.box([u,13.854,radius],[.386,1.671,.11],dark,K.window)
          b.box([u,14.816,radius+.042],[.639,.213,.431],pale,K.stone)
          b.box([u,16.491,radius+.271],[.731,1.56,.774],stone,K.ashlar)
          b.box([u,17.26,radius+.274],[.817,.169,.86],stoneHi,K.stone)
        }
      })
    }
    b.push(0,0,0,TAU/4,1,()=>gable(b,10.611,14.441,base,5.996,slate,pale))
    for(let j=-2;j<=2;j++){
      b.push(j*2.77,base,4.64,0,1,()=>{
        b.box([0,.539,0],[1.407,1.39,1.741],pale,K.stone)
        b.box([0,.731,.874],[.697,.736,.122],dark,K.window)
        gable(b,1.611,1.991,1.211,1.124,verdigris,stone,slate,.156)
      })
    }
    for(const side of [-1,1]){
      const d=side*6.987
      b.cylinder(d,-7,-4.966,1.86,26.321,stone,K.ashlar,32,1.571)
      b.cylinder(d,18.255,-4.966,1.864,3.29,pale,K.stone,32)
      for(let i=0;i<6;i++)b.push(d,18.656,-4.966,i*TAU/6,1,()=>lancet(b,0,.039,1.861,.786,2.562,.105))
      needle(b,d,-4.966,21.965,1.976,8.27,slate)
    }
    b.cylinder(0,22.133,0,2.81,2.63,pale,K.stone,36)
    b.cylinder(0,24.472,0,3.114,.381,slate,K.metal,32)
    b.orb([0,24.77,0],[2.876,2.427,2.876],0x317572,K.metal,11)
    for(let i=0;i<10;i++)b.push(0,0,0,i*TAU/10,1,()=>{
      b.path([[0,24.736,2.903],[0,25.611,2.741],[0,26.327,2.231],[0,26.929,1.317],[0,27.246,.0]],.047,leaf,K.gold,5,11)
    })
    b.pole([0,27.111,0],[0,29.579,0],.127,.046,gold,K.gold)
    b.torus([0,28.446,0],.624,.063,leaf,K.gold,32)
    b.torus([0,28.446,0],.733,.058,leaf,K.gold,32,[.665,.714,0])
  })
  c.box(x,z,10.81,14.618,y+base,TAU/4+.061,'abbey',-8,'gable',6.116)
  c.circle(x,z,2.833,y+24.787,'turret',2.463,y+21.864)
  for(const d of [-1,1])c.circle(x+6.943*d-.304,z-4.961-d*.426,1.841,y+21.971,'turret',8.279)
}

function spireCourt(b:Brush,c:City){
  const x=21.41,z=-52.017,y=HIGH
  b.push(x,y,z,0,1,()=>{
    b.box([0,.019,0],[9.317,33.014,9.841],stone,K.ashlar)
    b.box([0,15.632,0],[9.98,2.104,10.466],pale,K.stone)
    b.box([0,16.95,0],[10.251,.36,10.764],slate,K.shingle)
    for(let i=0;i<4;i++)b.push(0,0,0,i*TAU/4,1,()=>{
      const z=i%2?4.658:4.924
      b.box([0,3.4,z],[9.621,.634,.798],pale,K.stone)
      rosette(b,0,10.817,z+.081,2.11)
      for(const s of [-1,1]){
        lancet(b,s*3.62,5.042,z+.134,1.368,9.466)
        b.box([s*2.735,8.361,z+.197],[.411,16.723,.861],pale,K.stone)
        finial(b,s*2.735,z+.392,15.717,5.68)
        for(let j=0;j<4;j++)b.box([s*2.735,2.26+j*3.619,z+.313],[.719,.214,1.072],stoneHi,K.stone)
        b.beam([s*1.886,7.516,z+.109],[0,4.323,z+.192],.287,.262,pale,K.stone)
      }
      for(let j=-4;j<=4;j++)b.box([j*.946,15.437,z+.46],[.518,1.272,.467],stone,K.stone)
    })
    for(const [cx,cz,h,top,r] of [[1.87,-2,29.461,16.133,2.291],[-2.561,2.087,24.744,12.682,1.967],[3.01,3.116,19.214,8.542,1.376]]){
      b.cylinder(cx,16.921,cz,r,h-16.784,stone,K.ashlar,36)
      b.cylinder(cx,h-1.083,cz,r+.169,.364,pale,K.stone,32)
      for(let i=0;i<8;i++)b.push(cx,0,cz,i*TAU/8,1,()=>{
        const rise=h-19.46
        if(rise>0)lancet(b,0,17.659,r,r*.469,rise,.12)
        b.box([.361*r,(h+16.8)*.5,.93*r],[.213,h-16.28,.297],pale,K.stone)
        if(i%2===1)finial(b,.359*r,.976*r,h-.281,top*.396)
      })
      needle(b,cx,cz,h,r,top,slate)
      c.circle(x+cx,z+cz,r+.091,y+h,'turret',top,y+15.816)
    }
    for(const s of [-1,1]){
      faceArch(b,-4.381,11.429,s*3.636,2.321,.74,1.053,pale,K.stone,23,.927)
      b.box([-5.312,14.137,s*3.636],[4.577,.439,1.238],slate,K.stone)
    }
  })
  c.box(x,z,9.816,10.334,y+17.174,0,'abbey')
}
export function observatory(scene:THREE.Scene,l:Light,city:City){
  const west=new Brush('The chart house')
  chartHouse(west,city,-27.46,-51.791)
  west.finish(scene,l.mat)
  const east=new Brush('East observatory and meridian spires')
  spireCourt(east,city)
  east.finish(scene,l.mat)
}
