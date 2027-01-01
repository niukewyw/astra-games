import {standard,garland} from './windcloth'
import {Brush,K} from './brush'
import {sin,cos,TAU,abs,clamp,lerp,Pair,P,tint,tone,rng} from './lib'

export const C={
  cream:0xf7e7c5,wall:0xede0bb,plaster:0xffedca,shade:0xc3af8b,limestone:0xe4d6ba,corner:0xffefc9,slate:0x786866,
  beam:0x65413a,dark:0x3c2d37,wood:0x945336,oak:0xab6943,cedar:0xb37e53,grey:0x435365,trim:0xfcba54,gold:0xf8c04f,
  bronze:0xb07839,glass:0x386381,teal:0x1e978e,peacock:0x196578,navy:0x23496a,
  red:0xdd4839,rose:0xf48077,roof:0xce4e32,tile:0xe26a3d,light:0xffdb79,flag:0x43b2a4,leaf:0x75b538
}
const XZ:P=[Math.PI/2,0,0]
export function faceArch(b:Brush,x:number,y:number,z:number,r:number,t:number,d:number,c:number,k=K.stone,n=18,stretch=1,lower=false){
  const q=(a:number,h:number,depth:number):P=>[x+cos(a)*h,y+sin(a)*h*stretch,z+depth]
  const f=d*.5
  for(let i=0;i<n;i++){
    const a=i*Math.PI/n,s=(i+1)*Math.PI/n,R=r+t
    const col=k===K.stone?tone(c,i%3===1?.949:1):c
    b.quad(q(a,r,f),q(a,R,f),q(s,R,f),q(s,r,f),col,k,1,[0,0,t,Math.PI*R/n])
    b.quad(q(a,r,-f),q(s,r,-f),q(s,R,-f),q(a,R,-f),col,k)
    b.quad(q(a,r,-f),q(a,r,f),q(s,r,f),q(s,r,-f),col,k,.862)
    b.quad(q(a,R,-f),q(s,R,-f),q(s,R,f),q(a,R,f),col,k)
    if(lower){
      for(const side of [-f*.88,f*.88]){
        const point=(angle:number):P=>[x+cos(angle)*R,y+stretch*R+.04,z+side]
        b.quad(q(a,R,side),q(s,R,side),point(s),point(a),C.limestone,K.stone)
      }
    }
  }
}
export function archedFace(b:Brush,x:number,y:number,z:number,w:number,h:number,c:number,k:K,door=false){
  const r=w*.5,base=y+h-r
  b.box([x,y+(h-r)*.5,z],[w,h-r,.057],c,k)
  for(let j=0;j<14;j++){
    const p=(i:number):P=>[x+r*cos(i*Math.PI/14),base+r*sin(i*Math.PI/14),z+.03]
    b.face([x,base-.01,z+.03],p(j),p(j+1),c,k)
  }
  const frame=door?C.dark:C.beam,wide=door?.14:.076
  faceArch(b,x,base,z+.04,r,wide,.15,frame,K.wood,12)
  for(const s of [-1,1])b.box([x+s*(r+wide*.5),y+(h-r)*.5,z+.055],[wide,h-r,.16],frame,K.wood)
}
export function copperBell(b:Brush,x:number,y:number,z:number,r:number){
  b.push(x,y,z,0,r,()=>{
    const n=r>1?64:r>.36?44:22
    // Turned bronze with a hollow mouth and an inset sound bow.
    b.loft([[-.445,.493,.493],[-.482,.551,.551],[-.466,.563,.563],[-.41,.543,.543],[-.356,.492,.492],
      [-.258,.448,.448],[-.094,.403,.403],[.067,.377,.377],[.289,.347,.347],[.397,.311,.311],
      [.464,.254,.254],[.502,.173,.173],[.529,.099,.099],[.534,.054,.054]],0xe5af62,K.gold,n,false)
    b.loft([[-.448,.492,.492],[-.36,.441,.441],[-.153,.369,.369],[.271,.293,.293],[.46,.121,.121]],0x85592f,K.metal,n,false)
    for(const [yy,rad,w,col] of [[-.438,.543,.014,0xf3ca7a],[-.336,.487,.012,0x735135],[-.288,.459,.015,0xf3ca7a],
      [.244,.351,.013,0x84532f],[.282,.35,.009,0xf0c27b],[.363,.325,.01,0xf0c27b],[.513,.119,.029,0x885631]]){
      b.torus([0,yy,0],rad,w,col,K.gold,n,XZ)
    }
    if(r>.314)for(let j=0;j<12;j++){
      b.push(0,0,0,TAU*j/12,1,()=>{
        const c=0xd6a14e
        b.pole([0,-.214,.438],[0,.104,.372],.009,.007,c,K.gold,6)
        b.orb([0,.128,.37],[.014,.038,.014],C.gold,K.gold,1)
        b.path([[-.055,-.094,.399],[-.095,-.127,.399],[-.075,-.176,.41],[0,-.142,.421],[.066,-.045,.386],[.095,-.082,.386]],.007,c,K.gold,5,12)
      })
    }
    b.torus([0,.595,0],.103,.036,0xb68143,K.gold,22)
    b.pole([0,.47,0],[0,-.634,0],.032,.025,0x594635,K.metal,12)
    b.orb([0,-.634,0],[.096,.116,.096],0xcc9857,K.metal,2)
    b.pole([0,-.651,0],[0,-.777,0],.027,.038,C.bronze,K.gold)
  })
}
export function lantern(b:Brush,x:number,y:number,z:number,size=1){
  b.push(x,y,z,0,size,()=>{
    const steel=0x243234,patina=0x40605a,rim=0x96683e
    const flat:P=[Math.PI*.5,0,0]
    b.loft([[-.136,.134,.134],[-.115,.171,.171],[-.081,.214,.214],[-.048,.226,.226],[-.022,.201,.201],
      [.011,.209,.209],[.046,.199,.199],[.069,.156,.156]],steel,K.metal,22)
    b.torus([0,-.029,0],.214,.01,rim,K.gold,22,flat)
    b.loft([[.039,.142,.142],[.06,.162,.162],[.101,.176,.176],[.177,.187,.187],[.276,.181,.181],
      [.357,.16,.16],[.461,.131,.131],[.508,.131,.131],[.535,.143,.143]],0xf4c07e,K.lantern,26)
    b.loft([[.507,.154,.154],[.524,.237,.237],[.551,.247,.247],[.569,.203,.203],[.592,.159,.159],
      [.636,.119,.119],[.695,.082,.082],[.706,.081,.081]],patina,K.metal,24)
    b.torus([0,.547,0],.237,.013,rim,K.gold,22,flat)
    b.cylinder(0,.671,0,.116,.069,steel,K.metal,20,.107)
    b.cylinder(0,.73,0,.128,.022,rim,K.gold,20,.121)
    b.pole([0,.747,0],[0,.783,0],.123,.033,patina,K.metal,20)
    b.torus([0,.811,0],.051,.013,steel,K.metal,16)
    for(let j=0;j<5;j++){
      const a=TAU*j/5
      const p=(r:number,h:number,t=0):P=>[r*sin(a+t),h,r*cos(a+t)]
      b.path([p(.184,.018),p(.212,.168),p(.205,.364),p(.178,.479),p(.216,.543)],.012,steel,K.metal,6,8,.009)
      b.path([p(.208,.142),p(.202,.252,.31),p(.194,.293,.62),p(.201,.252,.94),p(.208,.142,TAU/5)],.0046,rim,K.gold,4,9)
      b.orb(p(.103,.703),[.019,.021,.019],0x151818,K.metal,0)
    }
    for(const [h,r] of [[.09,.202],[.143,.213],[.412,.194]])b.torus([0,h,0],r,.006,steel,K.metal,24,flat)
  })
}
export function streetLamp(b:Brush,x:number,y:number,z:number,a=0,size=1){
  b.push(x,y,z,a,size,()=>{
    const steel=0x323e40,band=0xa67a4a
    const profile=[[-.292,.321],[.045,.318],[.091,.263],[.181,.24],[.235,.229],[.264,.173],
      [.291,.196],[.326,.187],[.39,.166],[.569,.127],[.607,.124],[.665,.102],[2.24,.069],
      [2.33,.102],[2.431,.092],[2.497,.065],[2.693,.057],[2.752,.078],[3.167,.061],[3.286,.033]]
    b.loft(profile.map(([h,r])=>[h,r,r]),steel,K.metal,24)
    for(const [yy,r] of [[.268,.193],[.631,.131],[2.31,.103],[2.409,.104],[3.153,.086]]){
      b.torus([0,yy,0],r,r*.117,band,K.gold,21,[Math.PI/2,0,0])
    }
    b.orb([0,3.299,0],[.077,.104,.077],band,K.gold,2)
    b.path([[0,2.59,0],[.158,2.903,0],[.397,3.093,0],[.68,3.151,0],[.896,3.081,0],[.886,2.918,0]],.038,steel,K.metal,9,23,.022)
    b.path([[.07,2.688,0],[.196,2.649,0],[.379,2.814,0],[.352,2.946,0],[.251,2.957,0],[.219,2.882,0],[.262,2.837,0]],.019,band,K.metal,8,17,.011)
    b.path([[.131,2.826,0],[.571,3.233,0],[.609,3.296,0],[.557,3.352,0],[.51,3.304,0]],.019,steel,K.metal,8,14,.011)
    b.torus([.879,2.939,0],.067,.011,band,K.gold,14,[0,1.571,0])
    lantern(b,.882,2.148,0,.965)
  })
}
export function crest(b:Brush,x:number,y:number,z:number,size:number,c=C.gold){
  b.push(x,y,z,0,size,()=>{
    const top:P=[0,.61,0],left:P=[-.187,.175,0],right:P=[.187,.175,0],bottom:P=[0,-.022,0]
    b.quad(top,left,bottom,right,c,K.gold)
    for(const s of [-1,1]){
      b.face([.039*s,-.09,0],[s*.48,.211,0],[s*.345,-.118,0],c,K.gold)
      b.face([.059*s,-.198,0],[.334*s,-.17,0],[.08*s,-.372,0],c,K.gold)
    }
    b.quad([0,-.25,0],[-.09,-.43,0],[0,-.569,0],[.09,-.43,0],c,K.gold)
  })
}
export function pennant(b:Brush,x:number,y:number,z:number,w:number,h:number,c=C.peacock){
  b.pole([x-w*.64,y+.037,z],[x+w*.64,y+.037,z],.048,.048,C.bronze,K.gold)
  for(const s of [-1,1])b.orb([x+s*w*.64,y+.037,z],[.078,.084,.078],C.bronze,K.gold,2)
  standard(b,x,y,z,w,h,c)
}
export function bunting(b:Brush,a:P,end:P,sag:number,num:number,colors=[C.flag,C.cream,C.red,0xffb42c]){
  garland(b,a,end,sag,num,colors)
}
export function spire(b:Brush,x:number,y:number,z:number,r:number,h:number,tile=C.peacock,n=12){
  b.cylinder(x,y-.18,z,r,.21,C.beam,K.wood,n)
  b.cylinder(x,y-.018,z,r*1.021,.163,C.trim,K.gold,n,r)
  b.cylinder(x,y+.139,z,r,.21*h,tile,K.shingle,n,r*.692)
  b.torus([x,y+.126,z],r*.993,.064,C.bronze,K.metal,48,[Math.PI*.5,0,0])
  b.cylinder(x,y+.21*h+.139,z,r*.708,h*.72,tile,K.shingle,n,r*.036)
  b.cylinder(x,y+.21*h+.086,z,r*.726,.135,C.dark,K.wood,n,r*.691)
  for(let i=0;i<n;i++){
    const a=TAU*i/n
    b.pole([x+cos(a)*r*.69,y+h*.21+.153,z+sin(a)*r*.69],[x,y+h*.949,z],.035,.023,C.bronze,K.gold,4,false)
  }
  b.orb([x,y+h*.949,z],[.134,.214,.134],C.gold,K.gold)
  b.cylinder(x,y+h*.949,z,.037,.766,C.grey,K.metal,6)
}
export function barrel(b:Brush,x:number,y:number,z:number,s=1){
  b.push(x,y,z,0,s,()=>{
    const profile=[0,.037,.124,.266,.48,.713,.872,.946,.97]
    const radius=(h:number)=>.341+.075*Math.sin(h*3.226)
    // Convex staves with narrow seams, inset head and clinched iron hoops.
    const n=22
    for(let j=0;j<n;j++){
      const hue=tone(C.oak,.792+.171*sin(2.31*j+.73)+.092*cos(4.67*j))
      for(let k=0;k<profile.length;k++)for(let side=0;side<3;side++){
        const a=TAU*(j+.008+side*.492)/n,h=profile[k]
        const r=radius(h)-(side===1?0:.002)
        const i=b.vertex([r*sin(a),h,r*cos(a)],[sin(a),-.242*cos(h*3.226),cos(a)],hue,K.wood,side===1?.993:.821,(j+.5*side)*.101,h)
        if(k&&side)b.indices.push(i-4,i-3,i,i-4,i,i-1)
      }
    }
    b.cylinder(0,.002,0,.338,.955,0x422d21,K.wood,32)
    for(const h of [.054,.227,.746,.921]){
      const r=radius(h)+.011
      b.pole([0,h-.022,0],[0,h+.022,0],radius(h-.022)+.009,radius(h+.022)+.009,0x2f373e,K.metal,32,false)
      b.detail(1,()=>{
        for(let j=0;j<8;j++)b.orb([r*sin(j*.785),h,r*cos(j*.785)],[.012,.011,.012],0x76614f,K.metal,0)
      })
    }
    b.torus([0,.958,0],.329,.016,0x79422a,K.wood,30,XZ)
    b.cylinder(0,.942,0,.322,.019,C.cedar,K.wood,32)
    b.detail(1,()=>{
      for(let j=-3;j<=3;j++){
        const dx=j*.088,dz=Math.sqrt(.315**2-dx**2)
        b.pole([dx,.961,-dz],[dx,.961,dz],.003,.003,C.beam,K.wood,5,false)
      }
      b.cylinder(.137,.956,.131,.042,.021,0x64412b,K.bark,14)
      b.torus([.137,.972,.131],.041,.004,C.bronze,K.gold,14,XZ)
    })
  })
}
export function crate(b:Brush,x:number,y:number,z:number,s=1){
  b.push(x,y,z,0,s,()=>{
    b.box([0,.42,0],[.927,.79,.896],0x51311d,K.wood)
    for(const k of [-1,1]){
      for(let j=0;j<5;j++){
        const a=(j-2)*.181
        const hue=tone(C.oak,.854+.097*sin(j*4.671+.672*k))
        b.box([a,.411,k*.461],[.173,.767,.026],hue,K.wood)
        b.box([k*.47,.411,a],[.023,.767,.173],tone(hue,.891),K.wood)
        if(k===1)b.box([a,.828,0],[.176,.023,.91],tone(hue,1.128),K.wood)
      }
      for(const h of [.067,.789]){
        b.box([0,h,k*.495],[1.071,.124,.059],C.cedar,K.wood)
        b.box([k*.491,h,0],[.079,.124,.923],C.cedar,K.wood)
      }
      for(const side of [-1,1]){
        b.box([side*.47,.423,k*.497],[.112,.581,.061],C.cedar,K.wood)
        b.detail(1,()=>{
          for(const h of [.066,.792]){
            b.box([side*.468,h,k*.53],[.122,.093,.014],C.grey,K.metal)
            b.orb([side*.47,h,k*.541],[.017,.017,.009],C.bronze,K.metal,1)
          }
        })
      }
      b.beam([-.442,.094,.502*k],[.44,.761,.502*k],.11,.059,C.cedar)
    }
    b.detail(1,()=>{
      b.box([.496,.421,.043],[.012,.239,.258],0xcab488,K.plain)
      b.push(.505,.413,.041,Math.PI/2,1,()=>crest(b,0,0,0,.156,0x845337))
    })
  })
}
export {flowerTrough as flowerbox} from './botany'
