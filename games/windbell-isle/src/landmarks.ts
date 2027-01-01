import * as THREE from 'three'
import {V,rng,TAU,sin,cos,min,max,abs,lerp,tone,tint,Pair,P} from './lib'
import {Rotor,crown as hub,axle,clothPoint} from './rotor'
import {flutter,sheet} from './windcloth'
import {Brush,K} from './brush'
import {City,land,ground,fullHeight,DECK,LEVEL,HIGH} from './island'
import {C,archedFace,bunting,faceArch,crest,pennant,spire,lantern,streetLamp,barrel,crate,flowerbox,copperBell} from './kit'
import {dial,clockHands} from './horology'
import {observatory} from './observatory'
import {gable} from './houses'
import type {Light} from './light'

const plane:P=[Math.PI/2,0,0]
const pi=Math.PI
export const GALLERY=6.32
export const MILL={x:-39,z:1,y:LEVEL+GALLERY,r:5.03}
export const DIAL={x:-1,y:HIGH+20.23,z:-46.55}
const MILLS=[
  [-39,1,.211,1,0x9e3b24],
  [38.65,-26.3,.384,1.112,0x196178],
  [-49.61,-34.9,.198,.786,0xb45933]
]
function mill(b:Brush,city:City,x:number,z:number,angle:number,scale:number,tile:number){
  const y=fullHeight(x,z),r=3.197,h=hub
  b.push(x,y,z,angle,scale,()=>{
    b.cylinder(0,-6,0,3.69,7.556,C.limestone,K.stone,16,3.41)
    b.cylinder(0,1.246,0,3.59,.363,C.slate,K.stone,16,3.444)
    b.cylinder(0,1.598,0,3.414,10.72,C.cream,K.plaster,32,2.347)
    b.cylinder(0,12.062,0,2.384,h-11.886,C.cream,K.plaster,32,2.116)
    for(const [yy,rad,size] of [[1.849,3.413,.166],[5.56,3.144,.284],[9.848,2.693,.203],[11.26,2.578,.322]]){
      b.cylinder(0,yy,0,rad,size,C.wood,K.wood,16)
    }
    b.cylinder(0,GALLERY-.339,0,4.992,.341,C.oak,K.wood,24,5.03)
    b.cylinder(0,GALLERY-.329,0,5.041,.229,C.beam,K.wood,24)
    for(let i=0;i<16;i++)b.push(0,0,0,i*TAU/16,1,()=>{
      b.beam([0,4.169,3.112],[0,GALLERY-.261,4.791],.217,.188,C.beam)
      b.box([0,GALLERY+.497,4.927],[.151,1.067,.154],C.beam,K.wood)
      b.orb([0,GALLERY+1.042,4.927],[.106,.118,.106],C.trim,K.gold,0)
      if(i!==3&&i!==4){
        for(const offset of [.361,.865]){
          b.beam([0,GALLERY+offset,4.927],[sin(TAU/16)*4.927,GALLERY+offset,cos(TAU/16)*4.927],.121,.116,C.wood)
        }
      }
      if(i%2===0){
        if(i===4||!i)archedFace(b,0,GALLERY,2.813,1.176,2.181,C.teal,K.wood,true)
        else{
          archedFace(b,0,7.193,2.727,1.038,1.767,C.glass,K.window)
          b.box([0,8.043,2.817],[.059,1.765,.064],C.corner,K.wood)
          b.box([0,8.3,2.82],[.996,.052,.062],C.corner,K.wood)
        }
        if(i===0||i===4){
          archedFace(b,0,.034,3.521,1.832,2.966,C.beam,K.wood,true)
          crest(b,0,2.201,3.596,.991)
          for(const k of [-1,1])lantern(b,k*1.228,1.591,3.383,.946)
        }else{
          b.box([0,3.417,3.146],[.868,1.274,.185],C.beam,K.wood)
          b.box([0,3.417,3.244],[.706,1.15,.091],C.glass,K.window)
        }
      }
      b.beam([0,10.482,2.434],[0,11.66,3.131],.134,.183,C.beam)
    })
    b.cylinder(0,11.598,0,2.671,.317,C.beam,K.wood,32)
    b.cylinder(0,11.886,0,3.217,.223,C.wood,K.wood,32)
    b.cylinder(0,12.014,0,3.244,.134,C.oak,K.wood,32)
    for(let i=0;i<18;i++)b.push(0,0,0,i*TAU/18,1,()=>{
      b.beam([0,11.069,2.416],[0,11.984,3.199],.095,.099,C.beam)
      b.pole([0,12.13,3.139],[0,13.174,3.139],.053,.058,C.beam,K.wood,8)
      for(const y of [12.437,13.051]){
        b.pole([0,y,3.139],[sin(TAU/18)*3.139,y,cos(TAU/18)*3.139],.047,.047,C.beam,K.wood,6)
      }
      if(i%3===0){
        archedFace(b,0,12.374,2.372,.95,2.446,C.glass,K.window)
        for(const d of [-1,1])b.box([d*.593,13.579,2.253],[.209,2.338,.279],tile,K.wood)
        b.box([0,13.417,2.454],[.946,.099,.071],C.corner,K.wood)
      }
      b.beam([0,14.714,2.258],[0,16.264,3.015],.109,.118,C.beam)
    })
    b.cylinder(0,15.867,0,2.531,.371,C.beam,K.wood,36)
    b.cylinder(0,16.147,0,3.163,.259,C.wood,K.wood,36)
    b.cylinder(0,16.375,0,3.064,1.862,C.wall,K.plaster,36,2.991)
    for(let i=0;i<16;i++)b.push(0,0,0,i*TAU/16,1,()=>{
      b.box([.572,17.296,2.982],[.157,1.808,.146],C.beam,K.wood)
      b.beam([-.567,16.544,2.99],[.533,18.103,2.987],.128,.149,C.wood)
    })
    spire(b,0,18.24,0,3.521,6.281,tile,16)
    b.cylinder(0,24.156,0,.052,1.608,C.gold,K.gold,8)
    flutter(b,0,25.413,0,2.471,.854,0xb6442e)
    b.pole([0,h,2.391],[0,h,5.731],.45,.304,C.dark,K.wood,12)
  })
  city.circle(x,z,3.191*scale,y+18.143*scale,'mill',6.09*scale)
  city.circle(x,z,5.018*scale,y+GALLERY*scale,'gallery',0,y+(GALLERY-.384)*scale)
}
function sails(b:Brush){
  for(let j=0;j<6;j++)b.local([0,0,0],[0,0,j*TAU/6],[1,1,1],()=>{
    const p=clothPoint
    const edge=(f:number)=>.744+f*1.473
    b.pole([0,.243,-.086],[0,10.922,.134],.162,.082,C.wood,K.wood,12)
    b.pole([-.449,1.744,-.067],[-.494,10.772,.028],.069,.035,C.beam,K.wood,7)
    b.pole([.806,1.734,.102],[2.298,10.72,.34],.062,.041,C.beam,K.wood,7)
    for(let i=0;i<=14;i++){
      const t=i/14,y=1.815+t*8.887
      b.pole([-.561,y,-.057],[edge(t)+.154,y,.151*edge(t)-.067],.042,.033,C.wood,K.wood,6)
      if(i%2===0)for(const side of [0,1]){
        const x=side?edge(t)+.112:-.511
        b.pole([x,y,.151*max(0,x)-.063],p(side,t),.023,.022,C.shade,K.rope,5)
      }
    }
    b.path([p(0,0),p(0,.28),p(0,.677),p(0,1)],.034,0x9a6443,K.rope,5,17,.018)
    b.path([p(1,0),p(1,.28),p(1,.677),p(1,1)],.036,0x9a6443,K.rope,5,17,.018)
    sheet(b,p,0xffecc5,K.mill,11,24,(u,v)=>.117*sin(u*pi)*sin(v*pi))
    b.pole([0,.73,.011],[2.146,10.64,.374],.019,.016,C.beam,K.rope,5)
    b.box([0,10.77,.071],[.283,.177,.231],C.gold,K.gold)
  })
  b.pole([0,0,-.34],[0,0,.278],.886,.836,C.beam,K.wood,16)
  b.pole([0,0,.28],[0,0,.41],.767,.651,C.trim,K.gold,16)
  b.orb([0,0,.411],[.52,.52,.389],C.peacock,K.metal,2)
  b.orb([0,0,.765],[.19,.19,.149],C.gold,K.gold)
}
function bellTower(b:Brush,city:City){
  const x=-1,z=-52,y=HIGH
  city.box(x,z,10.24,10.168,y+27.56,0,'clock')
  city.circle(x,z,4.417,y+33.61,'lantern',10.716,y+27.43)
  b.push(x,y,z,0,1,()=>{
    b.box([0,6.17,0],[10.146,21.87,10.146],C.limestone,K.stone)
    b.box([0,20.216,0],[9.372,8.665,9.372],C.plaster,K.plaster)
    for(const [h,width,thick,col] of [[.344,11.013,.954,C.corner],[9.421,10.676,.672,C.cream],[10.082,10.398,.477,C.slate],[15.564,10.713,.646,C.cream],
      [16.007,11.002,.39,C.peacock],[16.297,10.031,.24,C.gold],[24.211,10.879,.381,C.cream],[24.568,11.138,.352,C.beam],
      [24.906,11.32,.334,C.gold]]){
      b.box([0,h,0],[width,thick,width],col,col===C.gold?K.gold:K.stone)
    }
    for(let j=0;j<4;j++)b.push(0,0,0,j*TAU/4,1,()=>{
      const f=5.09
      if(!j){
        archedFace(b,0,.07,f,4.988,8.333,C.peacock,K.wood,true)
        faceArch(b,0,5.895,f+.244,2.664,.654,.588,C.corner)
        for(const k of [-1,1]){
          b.box([k*2.923,2.988,f+.198],[.652,6.053,.709],C.corner,K.stone)
          b.box([k*1.763,3.116,f+.068],[.154,5.919,.104],C.gold,K.gold)
          b.box([k*.674,3.001,f+.173],[.164,5.883,.083],C.bronze,K.gold)
          for(const h of [.464,2.489,4.581])b.box([k*1.73,h,f+.165],[1.39,.153,.146],C.gold,K.gold)
        }
        b.box([0,3.396,f+.119],[.114,6.722,.165],C.dark,K.metal)
        b.torus([0,6.376,f+.181],1.316,.081,C.trim,K.gold,32)
        crest(b,0,6.29,f+.264,1.924)
      }else for(let i=-1;i<=1;i++){
        const xx=i*2.484
        archedFace(b,xx,2.783,f,1.706,5.486,C.glass,K.window)
        b.box([xx,5.416,f+.107],[.149,5.459,.123],C.bronze,K.gold)
      }
      for(const k of [-1,1]){
        b.box([k*4.518,7.81,4.993],[1.178,15.628,.977],C.wall,K.stone)
        b.box([k*4.486,12.618,5.264],[.754,5.443,.997],C.corner,K.stone)
        b.box([k*4.432,20.148,4.629],[.642,7.69,.739],C.corner,K.stone)
        b.box([k*4.462,20.103,5.051],[.129,7.797,.144],C.trim,K.gold)
        if(j!==2)pennant(b,3.924*k,14.86,5.992,1.385,9.493,j===0?C.teal:C.red)
        for(const h of [1.081,9.218,14.813,16.823,23.534])b.box([k*4.457,h,5.112],[1.393,.294,1.22],C.bronze,K.gold)
      }
      for(const xx of [-1.939,0,1.939]){
        archedFace(b,xx,10.897,5.124,1.384,3.827,C.glass,K.window)
        b.box([xx,12.781,5.234],[.114,3.71,.124],C.bronze,K.gold)
        b.box([xx,13.612,5.234],[1.474,.137,.129],C.wall,K.stone)
      }
      b.push(0,20.23,5.45,0,1,dial.bind(null,b))
      b.quad([-5.867,25.034,5.867],[5.867,25.034,5.867],[3.761,27.413,3.761],[-3.761,27.413,3.761],C.peacock,K.shingle,1,[0,0,10.69,3.418])
      b.beam([-5.921,25.089,5.913],[-3.731,27.525,3.736],.253,.254,C.bronze,K.gold)
      b.cylinder(4.672,23.676,4.672,1.125,3.839,C.plaster,K.plaster,10)
      b.cylinder(4.672,25,4.672,1.211,.417,C.bronze,K.gold,10)
      b.box([4.672,26.463,5.746],[.64,1.272,.145],C.glass,K.window)
      spire(b,4.672,27.349,4.672,1.479,5.847,C.roof,10)
      for(const u of [-1,1])b.beam([u*2.922,30.712,2.922],[u*1.673,33.683,2.922],.413,.432,C.beam)
    })
    b.cylinder(0,27.245,0,4.986,.586,C.beam,K.wood,12)
    b.cylinder(0,27.746,0,5.068,.282,C.trim,K.gold,12)
    b.cylinder(0,28.02,0,4.919,.245,C.cream,K.stone,12)
    for(let i=0;i<8;i++)b.push(0,0,0,(i+.5)*TAU/8,1,()=>{
      b.cylinder(0,28.181,3.739,.421,5.805,C.wall,K.stone,8,.368)
      for(const yy of [28.22,32.909])b.cylinder(0,yy,3.739,.528,.548,C.trim,K.gold,8)
      b.cylinder(0,29.245,3.739,.47,.294,C.peacock,K.plaster,8)
    })
    b.cylinder(0,33.441,0,4.386,.508,C.beam,K.wood,12)
    spire(b,0,33.875,0,5.412,12.147,0x19748b,12)
    b.cylinder(0,44.681,0,.156,3.363,C.bronze,K.gold,8,.067)
    b.orb([0,46.699,0],[.621,.715,.621],C.gold,K.gold,2)
    b.torus([0,47.847,0],.783,.103,C.gold,K.gold,24)
    crest(b,0,47.799,.088,1.167)
    b.pole([-1.958,47.848,0],[2.557,47.848,0],.087,.082,C.gold,K.gold)
    b.face([-2.398,47.859,0],[-1.328,48.289,0],[-1.328,47.386,0],C.gold,K.gold)
    flutter(b,2.612,47.891,0,1.41,.964,0xba482e,-1)
    for(const s of [-1,1]){
      const cx=s*10.552
      b.box([cx,2.726,-1.399],[11.326,13.758,8.323],C.limestone,K.stone)
      b.box([cx,9.516,-1.399],[11.752,.521,8.842],C.beam,K.wood)
      b.push(cx,0,-1.399,pi/2,1,()=>gable(b,8.731,11.692,9.826,4.832,C.roof,C.plaster))
      city.box(x+cx,z-1.4,8.78,11.46,y+9.88,pi/2,'abbey',-8,'gable',4.788)
      for(let j=0;j<4;j++){
        const xx=s*(5.972+j*2.553)
        archedFace(b,xx,2.77,2.867,1.518,5.432,C.glass,K.window)
        b.box([xx,5.405,2.931],[.113,5.347,.11],C.trim,K.gold)
        b.box([xx,7.213,2.964],[1.493,.095,.084],C.cream,K.stone)
        b.box([xx+s*1.226,4.928,3.137],[.756,9.913,.92],C.corner,K.stone)
        b.beam([xx+s*1.226,.294,4.921],[xx+s*1.226,5.74,3.117],.775,.772,C.wall,K.stone)
      }
      const tw=s*15.469
      b.cylinder(tw,-4,2.106,2.414,20.219,C.limestone,K.stone,12,2.041)
      for(const h of [1.027,8.876,13.175,15.794])b.cylinder(tw,h,2.106,2.451,.444,C.corner,K.stone,12)
      spire(b,tw,16.21,2.106,2.761,8.789,C.peacock)
      pennant(b,tw,13.011,4.514,2.163,7.568,C.red)
      city.circle(x+tw,z+2.106,2.325,y+16.21,'turret',8.558)
    }
  })
}

function fountain(b:Brush,city:City){
  b.push(0,DECK,9,0,1,()=>{
    b.cylinder(0,.016,0,5.844,.037,0xdbbb86,K.stone,48)
    b.cylinder(0,.051,0,5.679,.033,C.corner,K.stone,48)
    b.cylinder(0,.079,0,5.411,.031,0x8cb7bc,K.stone,48)
    b.cylinder(0,.105,0,5.293,.028,C.wall,K.path,48)
    for(let j=0;j<12;j++)b.push(0,0,0,j*TAU/12,1,()=>{
      b.quad([0,.139,5.324],[-.342,.139,3.929],[0,.139,3.217],[.342,.139,3.929],C.peacock,K.plaster)
      b.quad([0,.141,4.877],[-.122,.141,3.986],[0,.141,3.63],[.122,.141,3.986],C.trim,K.plaster)
    })
    b.cylinder(0,.132,0,3.156,.174,C.limestone,K.stone,32,3.008)
    b.cylinder(0,.302,0,2.829,.469,0xb9a489,K.stone,32,2.891)
    b.torus([0,.747,0],2.809,.187,C.corner,K.stone,80,plane)
    b.cylinder(0,.763,0,2.794,.047,0x48cfda,K.water,80)
    for(const [yy,r,d,h,c] of [[.81,1.04,.687,.43,C.limestone],[1.22,.76,.74,.111,C.trim],
      [1.331,.594,.461,.886,C.limestone],[2.181,.49,1.34,.328,C.corner],[2.512,1.363,1.392,.103,C.gold],
      [2.624,1.352,1.341,.067,0x44c7da],[2.695,.534,.251,.582,C.peacock]]){
      b.cylinder(0,yy,0,r,h,c,c===C.gold?K.gold:r===1.352?K.water:K.stone,24,d)
    }
    b.torus([0,4.072,0],.911,.097,C.bronze,K.gold,32)
    b.torus([0,4.072,0],1.076,.045,C.gold,K.gold,32,[.472,.818,0])
    b.pole([0,3.092,0],[0,5.338,0],.046,.05,C.gold,K.gold)
    copperBell(b,0,4.061,0,.85)
    b.orb([0,5.354,0],[.19,.378,.192],0x7ffeed,K.crystal)
    for(let j=0;j<8;j++)b.push(0,0,0,j*TAU/8,1,()=>{
      b.pole([0,2.56,1.276],[0,2.56,1.433],.086,.078,0x926040,K.gold,22)
      b.torus([0,2.557,1.434],.071,.012,0xd5a055,K.gold,24)
      b.pole([0,2.56,1.435],[0,2.56,1.437],.057,.057,0x261c12,K.plain,22)
      b.orb([0,.589,2.855],[.133,.135,.118],C.gold,K.gold,1)
    })
  })
  city.circle(0,9,5.39,DECK+.132,'step')
  city.circle(0,9,3.126,DECK+.293,'step')
  city.circle(0,9,2.939,DECK+.846,'basin')
  // The broad lip, open bell rings and finial overhang the stem. Their
  // different heights matter both to a glider and to the chase camera.
  city.circle(0,9,.843,DECK+2.398,'fountain')
  city.circle(0,9,1.441,DECK+2.693,'spillway',0,DECK+2.339)
  city.circle(0,9,.543,DECK+3.276,'fountain',0,DECK+2.631)
  city.circle(0,9,1.119,DECK+5.111,'fountain',0,DECK+3.064)
  city.circle(0,9,.191,DECK+5.733,'fountain',0,DECK+5.08)
}
export function landmarks(scene:THREE.Scene,light:Light,city:City){
  const b=new Brush('Clock, galleries and chime')
  observatory(scene,light,city)
  bellTower(b,city)
  for(const [x,z,angle,scale,tile] of MILLS)mill(b,city,x,z,angle,scale,tile)
  fountain(b,city)
  b.finish(scene,light.mat)
  const rotors=MILLS.map(([x,z,a,s],i)=>{
    const brush=new Brush('Linen sails')
    sails(brush)
    const group=new THREE.Group(),mesh=brush.finish(group,light.mat,false)
    group.position.set(x,fullHeight(x,z)+hub*s,z);group.rotation.y=a
    mesh.position.z=axle*s;mesh.scale.setScalar(s);mesh.layers.enable(2)
    city.rotors.push(new Rotor(x,group.position.y,z,a,s,i))
    scene.add(group)
    return mesh
  })
  const bells=new Brush('Great bronze bell')
  copperBell(bells,0,-1.881,0,3.927)
  const bell=bells.finish(scene,light.mat,false)
  bell.position.set(-1,HIGH+33.128,-52);bell.layers.enable(2)
  const hands=[false,true].map(long=>{
    const hand=new Brush(long?'Minute hands':'Hour hands')
    clockHands(hand,long)
    const lead=hand.finish(scene,light.mat,false)
    lead.layers.enable(2)
    return [0,1,2,3].map(i=>{
      const mesh=i===0?lead:lead.clone()
      if(i!==0)scene.add(mesh)
      const a=i*TAU/4
      mesh.position.set(DIAL.x+sin(a)*5.45,DIAL.y,DIAL.z-5.45+cos(a)*5.45)
      mesh.rotation.y=a
      return mesh
    })
  })
  return (t:number,ringing=0)=>{
    bell.rotation.z=sin(t*4.12)*(.009+ringing*.689)
    rotors.forEach((mesh,i)=>{city.rotors[i].setTime(t);mesh.rotation.z=city.rotors[i].angle})
    // All four faces follow the same within-session time at the chosen hour.
    const u=light.uniforms
    const hour=u.night.value>.5?21:u.sunset.value>.5?18:10
    const minutes=hour*60+10+t/60
    for(const hand of hands[0])hand.rotation.z=-minutes*TAU/720
    for(const hand of hands[1])hand.rotation.z=-minutes*TAU/60
    u.ringing.value=ringing
  }
}
