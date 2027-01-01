import {Brush,K,Ring} from './brush'
import {P,TAU,clamp,sin,cos,abs,min,max,rng,tone,tint,lerp,smooth} from './lib'
import {Cut,cloth,piping,tailor,ribbonBand,buckle,stitch} from './tailor'
import {Look} from './portrait'
import {neck,yoke} from './wardrobe'

const pi=Math.PI,brass=0xb48445,pearl=0xd6c5a5,iron=0x596565
const costumes=[
  // cut, hair, hair light, skin match, fabric, woven trim, collar and headwear
  [1,0x453c34,0x928375,0xb9826b,0x21465b,0xc49864,0xa76a40,0x594139],
  [2,0x38251a,0x795343,0xc99478,0x8c4335,0xd0af71,0x3c594c,0x4a6151],
  [3,0x7d3720,0xd57839,0xdca181,0x2a5c63,0xe4d3ad,0x9a4f46,0xe2c397],
  [4,0x66605a,0xbcb8a5,0xa87352,0x475450,0x9e7b44,0x674230,0x3c5059],
  [1,0x725032,0xc6986b,0xd09b7f,0x804435,0xc58351,0xb2966c,0x4b3933],
  [3,0x211716,0x614939,0x945839,0x525440,0xad924e,0x755064,0x925533],
  [3,0x79736f,0xd9ccc2,0xd5a58b,0x4c3e58,0xb8a387,0x843831,0x664b56],
  [1,0x201917,0x61483f,0xbe8a6b,0x405d62,0xb2a182,0x363747,0x5b4028],
  [1,0x733f22,0xc5804f,0xd99f8b,0x9d7e58,0xdcd1b3,0x464035,0xcbad82]
]
export const localLooks:Look[]=costumes.map(([style,hair,highlight,skin,blue,light,scarf,hat],i)=>({
  style,identity:i+5,hair,highlight,skin,blue,light,scarf,hat,shadow:tone(hair,.401)
}))

export function tunic(b:Brush,l:Look){
  const i=l.identity!-5
  const man=l.style===1||l.style===4,shop=i<3||i===8
  neck(b,l)
  const cut:Ring[]=[[-.08,.163,.118,0,-.016],[-.024,.18,.134,0,-.011],[.063,.165,.126],[.119,.146,.114],
    [.155,.151,.119],[.219,.163,.131,0,.006],[.27,.166,.132,0,.011],[.313,.175,.119,0,.008],[.36,.187,.102],
    [.382,.163,.091],[.414,.119,.067],[.438,.061,.053]]
  if(man)for(const row of cut){
    row[1]+=.017;row[2]+=.013;row[4]=(row[4]||0)*.3
  }
  const jacket=tailor(cut,(a,y,t)=>[
    .0043*sin(12*a+3*t)+.0021*sin(27*a+t*4.86)+.0026*cos(118*y+sin(a*8)),
    .004*sin(a*4+t)+.003*cos(a*2)+.008*sin(2*a)*(1.-t),.0026*sin(3*a)])
  cloth(b,jacket,l.blue,K.costume,54,39)
  const chemise:Cut=(u,v,h=0)=>{
    const t=.008+v*.882
    return jacket((u-.5)*2*(.015+.061*t+.041*t*t),.206+t*.646,.006+h+.002*sin(u*55))
  }
  cloth(b,chemise,tint(l.light,pearl,.61),K.costume,23,16)
  for(const s of [-1,1]){
    const panel:Cut=(u,v,h=0)=>{
      const edge=.008+.061*v+.041*v*v
      return jacket(s*(edge+u*(.094+.112*v)),.206+.646*v,.012+.003*cos(17*u+v*4.51)+h)
    }
    const overcoat=tone(l.blue,man?.803:.624)
    cloth(b,panel,overcoat,K.costume,19,28)
    piping(b,panel,.022,.018,.022,.998,.0032,l.light,K.costume,28)
    stitch(b,panel,.089,.043,.089,.946,l.light,29)
    for(let j=0;j<(shop?3:5);j++){
      const p=panel(.17,.118+j*.136,.003)
      b.orb(p,[.0066,.0062,.0038],i%2?brass:iron,K.gold,1)
    }
    if(shop)ribbonBand(b,[[s*.112,.267,.153],[s*.129,.322,.123],[s*.126,.373,.069],[s*.129,.389,-.006],[s*.138,.349,-.079],[s*.106,.263,-.134]],.014,0x6b4532)
  }
  if(shop){
    const tabard:Cut=(u,v,h=0)=>jacket((u-.5)*(.416-v*.239),.021+.587*v,.025+h+.005*sin(16*u+3*v))
    cloth(b,tabard,l.light,K.costume,32,24)
    for(const k of [.011,.978])piping(b,tabard,k,0,k,1,.003,tone(l.light,.72),K.costume,16)
    piping(b,tabard,0,.989,1,.989,.0027,l.blue,K.costume,28)
    for(const k of [.036,.964])b.torus(tabard(k,.967,.004),.009,.0017,brass,K.gold,17)
  }
  const cape=(i===3||i===5||i===6)?yoke(b,l,i===3?.146:.091,tone(l.blue,.956),l.scarf,i===6?2:1):null
  if(i===7||i===4)ribbonBand(b,[[-.137,.364,-.051],[-.124,.378,.056],[-.103,.316,.129],[-.047,.275,.167],[.081,.132,.137],[.15,.021,.084],[.148,-.035,-.119]],.026,0x60412d)
  const belt:Cut=(u,v,h=0)=>jacket(u,.145+v*.083,.036+h)
  cloth(b,belt,0x4d3527,K.leather,41,5)
  buckle(b,belt(0,.5,.004),.064,.038,brass)
  // Use the outer garment as a support surface. The drape follows folds
  // in the chest all the way down to its binding. The top ring, turned
  // inward, rests on the actual neck instead of ending in an open tube.
  const band:Cut=(u,v,h=0)=>{
    const a=u*TAU,front=max(0,cos(a+.106))
    const t=(cape?.862:.844)-(.186*front**5+.019*sin(3*a))*(1-v)+v*(cape?.195:.176)
    const d=cape?.007:.0234
    const lift=d+.0036*sin(16*v+sin(a*4)*1.46)+.00166*cos(21*a+v*4.1)+h
    const [x,y,z]=cape?cape(u,clamp(t),lift):jacket(u,clamp(t),lift)
    const f=smooth(.454,1,v)
    const turn=smooth(.916,1,v),r=(man?.077:.069)+.0045*sin(19*v-.62*sin(a))+h-.022*turn
    return [lerp(x,r*sin(a),f),
      lerp(y,.466+.004*sin(3*a)-.012*front-.009*turn-.061*(1-v),f),
      lerp(z,(r-.001)*cos(a)-.004,f)]
  }
  cloth(b,band,l.scarf,K.costume,72,26)
  cloth(b,band,tint(l.scarf,iron,.335),K.costume,69,3,0,1,.012,.119,.0016)
  for(const v of [.019,.122,.833]){
    piping(b,band,0,v,1,v,v===.833?.00123:.00188,l.light,K.costume,95,.0031)
  }
  const link=band(-.015,.11,.0057)
  function pin(at:P,s:number){
    b.local(at,[-.52,-.144,.22],[s,s,s],()=>{
      b.orb([0,0,0],[.022,.022,.008],brass,K.gold,2)
      b.torus([0,0,.0054],.016,.0025,pearl,K.gold,21)
      b.orb([0,0,.007],[.014,.014,.0088],tint(l.hat,0x519ba4,.44),K.cabochon,3)
      for(let k=0;k<4;k++){
        const a=TAU*k/4
        b.orb([.016*sin(a),.016*cos(a),.009],[.0027,.0027,.0029],brass,K.gold,1)
      }
    })
  }
  pin(link,shop?.87:1)
  if(cape&&(i===3||i===6)){
    // The sag and the chain ends are both measured on the moving cape.
    const chain:Cut=(u,v,h=0)=>cape((u-.5)*.158,.531+v-.27*sin(u*pi),.005+h)
    piping(b,chain,0,0,1,0,.0025,brass,K.gold,44)
    for(const a of [0,1])pin(chain(a,0,.003),.564)
    const [x,y,z]=chain(.5,0,.0027)
    b.torus([x,y-.015,z+.002],.016,.0026,brass,K.gold,23)
    b.orb([x,y-.018,z+.005],[.011,.012,.005],l.light,K.enamel,2)
  }
}

export function headwear(b:Brush,l:Look){
  const i=l.identity!-5
  if(i===2||i===6||i===4){
    for(const s of [-1,1]){
      b.torus([s*.076,-.021,.004],.0083,.0011,brass,K.gold,17)
      b.orb([s*.076,-.029,.004],[.0029,.0043,.003],pearl,K.cabochon,2)
    }
    if(i===4)return
    const ribbon=tailor([[.016,.086,.102,0,-.013],[.024,.089,.104,0,-.011],[.045,.092,.105,0,-.014]],
      (a,y,v)=>[.002*sin(a*5+3*v),.047*cos(a)+.013*cos(2*a),.011*sin(a)])
    cloth(b,ribbon,l.hat,K.costume,48,8)
    piping(b,ribbon,0,.39,1,.39,.0017,l.light,K.costume,43)
    const q=ribbon(.237,.536,.003)
    b.orb(q,[.007,.009,.009],brass,K.gold,2)
    return
  }
  if(i===1||i===5||i===8){
    // Folded linen headscarf, tied behind the ear.
    const wrap=tailor([[.011,.092,.111,0,-.011],[.036,.099,.122,0,-.011],[.087,.098,.127,0,-.009],[.126,.083,.106,0,-.011],[.147,.055,.069,0,-.015],[.156,.001,.001,0,-.017]],
      (a,y,t)=>[.0026*cos(9*a+2.7*t)+.0018*cos(28*a+3.62*t),.053*max(0,cos(a-.043))*(1-t)**1.374+.006*sin(2*a),-.011*t])
    cloth(b,wrap,l.hat,K.costume,64,25)
    cloth(b,wrap,l.scarf,K.costume,60,8,0,1,.026,.176,.0029)
    for(const t of [.051,.154])piping(b,wrap,0,t,1,t,.0012,l.light,K.costume,62,.004)
    const at=wrap(.36,.24,.006)
    b.orb(at,[.034,.019,.016],l.hat,K.costume,3)
    b.path([at,[.097,.006,-.091],[.109,-.064,-.097]],.012,l.scarf,K.costume,8,12,.003)
    return
  }
  if(i===0||i===3||i===7){
    const wool=i===0
    const cap=tailor([[.043,.089,.103,0,-.011],[.064,.096,.114,0,-.009],[.087,.123,.132,0,-.014],
      [.116,.135,.14,0,-.019],[.146,.113,.119,.009,-.017],[.164,.073,.072,.018,-.031],[.163,.001,.001,.023,-.034]],
      (a,y,t)=>[.0037*sin(19*a+t),.012*cos(a)+.018*sin(a+.37)*t,.005*sin(a*5)])
    cloth(b,cap,l.hat,K.costume,62,22)
    cloth(b,cap,l.scarf,K.leather,51,5,0,1,.006,.217,.0041)
    piping(b,cap,0,.214,1,.214,.0019,l.light,K.costume,66,.0061)
    if(!wool){
      const brim:Cut=(u,v,h=0)=>{
        const a=u*TAU,r=.089+v*(i===3?.082:.056)+h
        return [r*sin(a),.067-.027*v+.014*cos(2*a)-.008*sin(a*3+.047)*v,(r+.016)*cos(a)-.011]
      }
      cloth(b,brim,l.hat,K.costume,71,12)
      piping(b,brim,0,.989,1,.989,.0024,l.light,K.leather,71,.0011)
    }
    b.orb(cap(-.116,.12,.005),[.014,.014,.008],brass,K.gold,3,[.06,-.72,.01])
  }
}
