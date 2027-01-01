import {Brush,K} from './brush'
import {V,arr,vec,P,sin,cos,lerp,clamp,tint,tone,smooth,TAU,max,min,rng} from './lib'

const PIERCE=0xdba254,LIGHT=0xffda88,BRASS=0x915325,GILT=0xedb967
const glaze=0x065b71,pearl=0xfff3d6,jade=0x39d7c3
const tau=TAU,pi=Math.PI
type Arc=[P,P,P,P]
const evaluate=(curve:Arc,t:number):P=>{
  const [a,b,c,d]=curve,s=1.-t
  const f=(i:number)=>s*s*s*a[i]+3*t*s*s*b[i]+3*t*t*s*c[i]+t*t*t*d[i]
  return [f(0),f(1),f(2)]
}
function line(b:Brush,a:Arc,r=.011,c=GILT,tip=.002,k=K.gold){
  const pts:P[]=[]
  for(let i=0;i<=8;i++)pts.push(evaluate(a,i/8))
  b.path(pts,r,c,k,6,22,tip)
}
function jewel(b:Brush,p:P,w:number,h:number,c:number,angle=0){
  b.local(p,[.389,0,angle],[1,1,1],()=>{
    b.orb([0,0,.002],[w*1.26,h*1.12,w*.399],BRASS,K.gold,3)
    b.torus([0,0,-.011],w*1.079,w*.144,GILT,K.gold,22,[0,0,0],[1,h/w,1])
    b.orb([0,0,-w*.314],[w,h,w*.724],c,K.cabochon,4)
    for(const s of [-1,1])b.orb([0,s*h,-.024],[w*.168,w*.214,w*.209],LIGHT,K.gold,1)
  })
}
// Each quill is a bowed, asymmetrical vane. The rachis follows an independent
// cubic centreline, and the paired webs curl away from it at different rates.
function feather(b:Brush,curve:Arc,w:number,c:number,tip:number,seed:number,outline=false,sharp=.611){
  const rows=w>.108?18:11,cols=w>.081?8:6
  const bend=.5+.5*sin(seed*38.731),lean=.114*cos(seed*7.23)
  const up=V(0,.669+lean,-.832).normalize()
  const edge:P[]=[],spine:P[]=[]
  for(let i=0;i<=rows;i++){
    const t=i/rows,mid=evaluate(curve,t)
    const tangent=vec(evaluate(curve,min(1,t+.004))).sub(vec(evaluate(curve,max(0,t-.004)))).normalize()
    const side=tangent.clone().cross(up).normalize()
    const normal=side.clone().cross(tangent).normalize()
    const radial=Math.pow(max(.0,sin((t*.86+.14)*pi)),sharp)
    const sweep=radial*w
    const color=tint(c,tip,smooth(.32+.223*bend,1.,t))
    for(let j=0;j<=cols;j++){
      const u=j/cols,d=2*u-1
      const left=d<0?.79:1.14
      const off=d*sweep*left
      const arch=(.211-.236*d*d-.17*d)*sweep
      const vertex=vec(mid).addScaledVector(side,off).addScaledVector(normal,arch)
      vertex.addScaledVector(tangent,.14*d*d*sweep)
      const n=normal.clone().addScaledVector(side,.43*d+.184).normalize()
      const k=b.vertex(arr(vertex),arr(n),color,K.feather,
        clamp(.562+.459*smooth(.035,.817,t)+.15*d-.054*d*d,.34,1),u,t)
      if(j===cols&&outline&&i%2===0)edge.push(arr(vertex))
      if(j===cols/2&&i%2===0)spine.push(arr(vertex.addScaledVector(normal,.002)))
      if(i&&j)b.indices.push(k-cols-2,k-cols-1,k,k-cols-2,k,k-1)
    }
  }
  if(outline)b.path(edge,min(.01,w*.068),GILT,K.gold,5,rows,.0015)
  if(w>.097)b.path(spine,w*.049,outline?LIGHT:tint(c,pearl,.417),outline?K.gold:K.costume,5,rows,.00091)
}
function brooch(b:Brush,fire:boolean,night:boolean){
  const gem=fire?0xff6c25:night?0x4ebfe5:jade
  b.path([[.016,.023,.008],[.104,.061,-.047],[.186,.178,-.131],[.31,.251,-.168]],.065,0x574337,K.leather,11,13,.046)
  b.orb([.187,.184,-.138],[.162,.103,.104],glaze,K.metal,5,[0,0,.497])
  for(let j=0;j<3;j++){
    const x=.129+j*.064,y=.127+j*.041
    b.torus([x,y,-.217-j*.012],.088-.009*j,.0127,GILT,K.gold,24,[.597,0,.76],[.61,1.3,1])
  }
  jewel(b,[.222,.158,-.281],.048,.091,gem,-.63)
  line(b,[[.195,.118,-.229],[.27,-.122,-.41],[.47,.112,-.519],[.378,.181,-.409]],.016,PIERCE)
  line(b,[[.201,.229,-.201],[.157,.428,-.091],[.31,.671,.033],[.438,.761,.093]],.029,GILT)
  jewel(b,[.309,.444,-.134],.024,.075,gem,-.461)
}
function ornaments(b:Brush,fire:boolean){
  const gem=fire?0xcf3917:0x0da692
  const main:Arc=[[.186,.156,-.176],[.762,.918,.054],[1.329,.138,-.087],[2.396,.904,.011]]
  const tall:Arc=[[.183,.211,-.196],[.612,1.145,.009],[1.027,.435,.211],[1.842,.929,.296]]
  line(b,main,.036,PIERCE,.007)
  line(b,tall,.027,GILT,.004)
  line(b,[[.427,.412,-.183],[.231,.934,.126],[.978,1.023,.144],[1.214,.896,.244]],.019,LIGHT)
  line(b,[[.552,.369,-.233],[.609,.008,-.559],[1.484,.073,-.487],[1.28,.398,-.198]],.022,GILT)
  line(b,[[1.285,.387,-.209],[1.242,.512,-.174],[.951,.27,-.334],[1.131,.216,-.408]],.009,LIGHT)
  line(b,[[1.336,.534,-.106],[1.734,.748,.111],[2.117,.58,.137],[2.57,.886,.243]],.016,PIERCE)
  for(let i=0;i<12;i++){
    const t=.141+.063*i
    const [x,y,z]=evaluate(main,t)
    const h=.091+.093*sin(pi*t)
    const p:P=[x,y+.011,z-.06]
    const q:P=[x+.294,y+h,z+.069]
    line(b,[p,[x+.046,y+h*.673,z-.079],[x+.247,y+h*.614,z-.016],q],.0093,GILT,.0023)
    if(i%3===0)jewel(b,[x+.049,y+.004,z-.087],.021,.047,gem,-.894)
  }
  jewel(b,[.537,.364,-.296],.068,.128,gem,-.778)
  jewel(b,[1.121,.223,-.433],.033,.054,gem,-.31)
}
const primaries:P[]=[
  [1.681,-.456,-1.183],[1.892,-.421,-1.132],[2.156,-.368,-1.071],[2.414,-.269,-.981],
  [2.592,-.117,-.84],[2.739,.049,-.678],[2.869,.232,-.504],[3.012,.419,-.338],
  [3.088,.661,-.176],[3.145,.912,-.039],[3.085,1.176,.161],[2.918,1.356,.288]
]
function bird(b:Brush,fire=false){
  const random=rng(fire?679:477)
  const root=fire?0x742027:0x176272
  const ivory=fire?0xf5b147:0xfff6de
  const frost=fire?0xdb3624:0xb6e8ee
  const deep=fire?0x811125:0x218695
  // Primary remiges radiate from the short outer spar.
  for(let i=0;i<primaries.length;i++){
    const t=i/(primaries.length-1)
    const [x,y,z]=primaries[i]
    const base:P=[1.018+.613*t,.554+.113*t,.328-.02*t]
    const long=fire?.716+.471*t+.086*sin(6*t):1
    const tip:P=[x*long,y+(fire?.167*sin(t*6.1)-.019:0),z-(fire?.477*(1-t):0)]
    const quill:Arc=[base,[base[0]+.512,.534+.267*t,.142],
      [tip[0]-.336,tip[1]+.271-.64*t,tip[2]+.216],tip]
    feather(b,quill,.167-.076*t,tint(ivory,frost,.083+.258*random()),
      tint(deep,ivory,.136+.772*t*t),i,i%3===1||i===11,fire?.897:.576)
  }
  for(let i=0;i<12;i++){
    const t=i/11,x=.161+1.346*t,y=.151+.453*sin(pi*t*.761)
    const tail=sin(t*pi)
    const tip:P=[.303+1.229*t,-.121-.284*tail-.235*t,-.398-.746*t-.281*tail]
    if(fire){tip[1]-=.558*tail;tip[2]-=.196*tail}
    const base:P=[x,y,.211+.183*t]
    feather(b,[base,[x+.068,y+.053,.03],[tip[0]-.079,tip[1]+.171,tip[2]+.124],tip],.122+.032*tail,
      tint(0x397578,root,.748),i%4===1?ivory:frost,32+i,i%3===0,fire?.93:.413)
  }
  // The covert rows are shorter and overlap the junctions of the long quills.
  for(let row=0;row<3;row++)for(let i=0;i<16-row;i++){
    const t=i/(15-row)
    const x=.119+t*(1.448+.096*row),baseY=.154+.526*sin(pi*t*.624)+.077*row
    const f=.32+sin(pi*t)*.405
    const pitch=t*t
    const r=.911-.21*row
    const tip:P=[x+(.13+.963*t*t)*r,baseY-r*(f+.348-pitch*.958),.068-r*(.737+.351*sin(pi*t)-.683*t*t)-.118*row]
    tip[0]+=.158*(1-t)**5
    const base:P=[x,baseY,.212-.061*row]
    const c=row===0?root:row===1?deep:ivory
    const end=row===0?ivory:row===1?tint(frost,ivory,.357):tint(ivory,pearl,.271+.43*random())
    feather(b,[base,[x+.191,baseY-.063,.0-.073*row],[tip[0]-.134,tip[1]+.084,tip[2]+.072],tip],
      .127-.017*row,tone(c,.888+.117*random()),end,90+row*17+i,row===1&&i%3===1,.693)
  }
  // Upturned leading edge and small alula.
  for(let j=0;j<9;j++){
    const t=j/8
    const x=.27+t*1.47,y=.303+.373*t+.223*sin(pi*t)
    const tip:P=[x+.351+t*.56,y+.613-.351*sin(pi*t)+.081*cos(t*8.),.248+.113*t]
    feather(b,[[x,y,.185],[x+.214,y+.194,.227],[tip[0]-.19,tip[1]-.253,.218],tip],
      .092+.042*t,deep,ivory,188+j,true,.87)
  }
  b.local([.051,.081,-.134],[-.024,0,-.017],[1,1,1],()=>ornaments(b,fire))
  brooch(b,fire,false)
}
// Gilded cells surround a curved vitreous membrane. The silk border rolls 
// under at the wing tip and reflects the sky on the upturned side.
function cloisonne(b:Brush,outer:Arc,inner:Arc,c:number,d:number,glow:P|undefined=undefined){
  const along=25,span=14,edging:P[]=[]
  for(let i=0;i<=along;i++){
    const t=i/along
    const u=vec(evaluate(outer,t)),v=vec(evaluate(inner,t))
    const middle=(t:number)=>vec(evaluate(outer,t)).lerp(vec(evaluate(inner,t)),.5)
    const tangent=middle(min(1,t+.004)).sub(middle(max(0,t-.004))).normalize()
    const side=v.clone().sub(u)
    const n=tangent.clone().cross(side).normalize()
    if(n.z>0)n.negate()
    if(n.lengthSq()<.15)n.set(0,.63,-.784)
    for(let j=0;j<=span;j++){
      const f=j/span,curve=sin(pi*f)*sin(t*pi)
      const scallop=Math.min(.162,side.length()*.397)*sin(f*pi)**.861
      const p=u.clone().lerp(v,f).addScaledVector(n,.052*curve).addScaledVector(tangent,t**5*scallop)
      if(i===along)edging.push(arr(p))
      const normal=n.clone().addScaledVector(side,f-.5).normalize()
      const k=b.vertex(arr(p),arr(normal),tint(c,d,smooth(.01,.92,t)),K.enamel,.911+.086*curve,f,t)
      if(i&&j)b.indices.push(k-span-2,k-span-1,k,k-span-2,k,k-1)
    }
  }
  if(vec(edging[0]).distanceToSquared(vec(edging[span]))>.00022)b.path(edging,.011,GILT,K.gold,6,16,.009)
  line(b,inner,.018,PIERCE,.009)
  line(b,outer,.018,LIGHT,.0049)
  if(glow)jewel(b,glow,.026,.062,0x57d7fe,-.719)
}
function stained(b:Brush){
  const base:P=[.14,.108,-.136]
  const frame:P[]=[
    [.279,-.396,-.613],[.547,-.731,-1.017],[.892,-.957,-1.211],[1.327,-.694,-1.017],
    [1.734,-.561,-.841],[1.819,-.131,-.633],[2.344,-.126,-.639],[2.568,.131,-.373],
    [2.717,.516,-.204],[3.032,.851,.024],[3.109,1.213,.153],[2.828,1.463,.207],[2.54,1.451,.216]
  ]
  for(let i=0;i<frame.length-1;i++){
    const f=i/(frame.length-2),p=frame[i],q=frame[i+1]
    const boundary=(step:number):Arc=>{
      const tip=frame[i+step]
      const t=f+step/11
      const shift=i<5?-.162:.187
      const y0=.436+.669*t+shift
      return [base,[.31+.844*t,y0,.114+t*.291],
        [tip[0]*.803+.162,tip[1]+.636-.718*t,tip[2]+.094],tip]
    }
    const a=boundary(0),d=boundary(1)
    // Quartic-like scallop between the two veins. The thin gold inlay
    // frames a second, smaller inclusion inside the sapphire window.
    const gem:P=evaluate(a,.72)
    gem[1]+=.023;gem[2]-=.022
    cloisonne(b,a,d,i%3===1?0x42225f:0x061954,
      i%3===0?0x6459dc:i%3===2?0x09acb8:0x3582c9,i%2===0?gem:undefined)
    const low=evaluate(a,.448),up=evaluate(d,.862)
    const r=evaluate(a,.81),s=evaluate(d,.72)
    line(b,[low,r,s,up],.007,LIGHT,.004)
  }
  const tip:P=[2.603,1.562,.203]
  line(b,[base,[.447,1.126,.371],[2.11,.672,.212],tip],.046,BRASS,.004)
  line(b,[[.271,.219,-.22],[.877,1.537,.293],[1.871,.571,.18],tip],.016,LIGHT,.002)
  for(let j=0;j<6;j++){
    const t=j/5
    const a:P=[.184+.43*t,.221+.28*t,-.138]
    const d:P=[.081+t*.614,.748+.384*t,.049]
    const m:Arc=[a,[a[0]-.036,a[1]+.338,-.104],[d[0]-.113,d[1]-.07,.024],d]
    const n:Arc=[a,[a[0]+.203,a[1]+.29,-.124],[d[0]+.137,d[1]-.216,-.041],d]
    cloisonne(b,m,n,0x1454ae,0x6ce2ec)
  }
  for(let j=0;j<4;j++){
    const x=.536+.287*j,y=.349+sin(j*1.371)*.063
    line(b,[[x,y,-.376],[x+.493,y-.746,-.718],[x+.848,y+.034,-.315],[x+.481,y+.057,-.29]],.023,GILT,.003)
    line(b,[[x+.482,y+.051,-.298],[x+.358,y+.011,-.356],[x+.498,y-.163,-.469],[x+.51,y-.061,-.415]],.008,GILT,.002)
    jewel(b,[x+.482,y-.061,-.445],.033,.06,0x61e1ef,-.96)
  }
  brooch(b,false,true)
}
function tail(b:Brush,j:number,fire:boolean){
  const start:P=[.285+.151*j,.17+.031*j,-.269]
  const end:P=[.804+j*.471,-.978+.27*j,-1.667+.179*j]
  const path:Arc=[start,[.563+j*.306,.138,-.744],[.358+j*.291,-.742,-1.198],end]
  for(let i=0;i<=21;i++){
    const t=i/21,p=evaluate(path,t),f=.651-.316*t+.681*t**3
    const w=(fire?.034:.022)*f,tilt=sin(t*5.614+.33*j)
    for(let k=0;k<=4;k++){
      const u=k/2-1
      const n=b.vertex([p[0]+w*u,p[1]+u*tilt*w,p[2]-w*.34*(1.-u*u)],
        [-tilt,.562,-.944],k===0||k===4?LIGHT:fire?0xd72f25:0x2caeb9,K.silk,1.,k/4,t)
      if(k&&i)b.indices.push(n-6,n-5,n,n-6,n,n-1)
    }
  }
  feather(b,[[end[0]-.162,end[1]+.07,end[2]+.17],end,
    [end[0]+.132,end[1]-.126,end[2]-.181],[end[0]+.213,end[1]-.171,end[2]-.23]],
    .053,fire?0xe7742b:0x518fe1,pearl,j,true,.9)
}
export function wing(b:Brush,id:number,side:number){
  const at=b.extra.length
  b.local([0,0,0],[0,0,0],[side,1,1],()=>{
    if(id===1)stained(b)
    else bird(b,id===2)
    if(id===2){
      for(let k=0;k<6;k++){
        const t=k/5
        const tip:P=[2.17+1.037*t,1.497-.393*t+.254*cos(pi*t),.288+.221*t]
        line(b,[[.526,.416,-.17],[.521+t*.672,1.418,.335],[1.743,.582+t*.434,-.046],tip],.026,PIERCE,.004)
        feather(b,[[.846+.542*t,.602,.111],[1.19+.751*t,.669,.134],[tip[0]-.319,tip[1]-.412,.178],tip],
          .073,0x972011,0xffc260,271+k,true,.851)
      }
      for(let j=0;j<3;j++)tail(b,j,true)
    }else if(id===1)tail(b,0,false)
  })
  for(let j=at;j<b.extra.length;j+=3)b.extra[j]+=64
}
