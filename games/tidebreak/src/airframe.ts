import * as THREE from 'three'
import {Model,Paint,P,Point,Station,skin,accent,titanium,carbon,iron,recess,glass,white,amber} from './model'
import {numberBlack,numberWhite,numberAccent,badge} from './metal'
import {clamp,mix,T} from './math'

// VX-07B. Distances in metres, longitudinal axis along -Z. The skin is laid
// over a set of independently lofted spars. Every removable panel has a sill.
const {sin,cos,abs,max,min,pow,PI}=Math
const graphite:Paint=[0x343a42,.48,.38],tram:Paint=[0x696e6f,.348,.691],steel:Paint=[0x939089,.31,.82]
const dull:Paint=[0x565b5d,.562,.295],oxide:Paint=[0x524841,.382,.776],tin:Paint=[0xb2b1a5,.326,.676]
const black:Paint=[0x14171c,.41,.28],rubber:Paint=[0x101316,.65,.04],gap:Paint=[0x070b0f,.678,.124]
const ceramic:Paint=[0x9e9e96,.392,.367],foil:Paint=[0xd1c79e,.322,.67],glassDark:Paint=[0x292216,.082,.72,3]
const burnt:Paint=[0x504646,.281,.788],chrome:Paint=[0xc3c5c3,.24,.963],warning:Paint=[0xc18e37,.41,.46]
const line:Paint=[0xdadeca,.316,.218,10],nav:Paint=[0xc72d17,.216,.315,10]
const heat:Paint=[0xff9240,.21,.27,8],flame:Paint=[0xffffae,.18,.09,11]
const beacon:Paint=[0xff2812,.27,.1,9]
export const EX=1.605,EY=-.074,EZ=4.064,SPAN=5.961
const v=(p:P)=>new THREE.Vector3(...p)
const tuple=(v:THREE.Vector3)=>[v.x,v.y,v.z] as P
const signed=(a:number,k:number)=>Math.sign(a)*pow(abs(a),k)
type R=(x:number,y:number,h?:number)=>P

// C1 Hermite interpolation keeps the chine, intake and canopy continuous.
function section(rows:Station[],z:number){
  let n=0
  const last=rows.length-1
  while(n+1<last&&rows[n+1][0]<z)n++
  const a=rows[max(0,n-1)],b=rows[n],c=rows[n+1],d=rows[min(last,n+2)]
  const l=c[0]-b[0],t=clamp((z-b[0])/l)
  const f=t*t*(3-2*t)
  const interp=(i:number)=>mix(b[i],c[i],f)+t*(1-t)*l*((1-t)*(c[i]-a[i])/(c[0]-a[0])-t*(d[i]-b[i])/(d[0]-b[0]))
  return [interp(1),interp(2),interp(3),interp(4)]
}
function loft(rows:Station[],e=.85):R{
  return (a,z,h=0)=>{
    const [x,y,w,r]=section(rows,z)
    return [x+signed(sin(a),e)*(w+h),y+signed(cos(a),e)*(r+h),z]
  }
}
function patch(b:Model,f:R,x0:number,x1:number,z0:number,z1:number,mat:Paint,na=12,nz=10,lift=0){
  const delta=.00067
  for(let i=0;i<=nz;i++)for(let j=0;j<=na;j++){
    const u=j/na,t=i/nz,x=mix(x0,x1,u),z=mix(z0,z1,t)
    const point=f(x,z,lift)
    const width=v(f(x+delta,z,lift)).sub(v(f(x-delta,z,lift)))
    const length=v(f(x,z+delta,lift)).sub(v(f(x,z-delta,lift)))
    const normal=length.cross(width).normalize()
    const k=b.pos.length/3
    b.vertex(point,tuple(normal),mat,u,t)
    if(i&&j){b.tri(k-na-2,k-1,k);b.tri(k-na-2,k,k-na-1)}
  }
}
function skinTile(b:Model,f:R,a:number,d:number,lo:number,hi:number,mat:Paint,lift=.026,n=12,m=9){
  const lip=.021,delta=min(.017,(hi-lo)*.057)
  patch(b,f,a,d,lo,hi,mat,n,m,lift)
  for(const end of [lo,hi]){
    for(let j=0;j<n;j++){
      const p=mix(a,d,j/n),q=mix(a,d,(j+1)/n),z=end+(end===lo?-delta:delta)
      b.quad(f(p,end,lift),f(q,end,lift),f(q,z,-.002),f(p,z,-.002),mat)
    }
  }
  for(const u of [a,d]){
    for(let j=0;j<m;j++){
      const p=mix(lo,hi,j/m),q=mix(lo,hi,(j+1)/m),c=u+(u===a?-lip:lip)
      b.quad(f(u,p,lift),f(u,q,lift),f(c,q,-.002),f(c,p,-.002),mat)
    }
  }
}
function tube(b:Model,points:P[],r:number,m:Paint,n=8){
  const curve=new THREE.CatmullRomCurve3(points.map(v))
  const path=curve.getPoints(n)
  for(let i=0;i<n;i++)b.rod(tuple(path[i]),tuple(path[i+1]),r,m,r,7,true)
}
function strip(b:Model,f:R,a:number,beta:number,z0:number,z1:number,w:number,mat:Paint,h=.018,count=10){
  for(let i=0;i<count;i++){
    const u=mix(a,beta,i/count),v=mix(a,beta,(i+1)/count)
    const p=mix(z0,z1,i/count),q=mix(z0,z1,(i+1)/count)
    b.quad(f(u-w,p,h),f(u+w,p,h),f(v+w,q,h),f(v-w,q,h),mat)
  }
}
function pin(b:Model,p:P,r=.018,m:Paint=steel){
  b.rod(p,[p[0],p[1]+.012,p[2]],r,m,r*.98,7)
}
function fuselage(b:Model){
  const body=loft([
    [-8.127,0,-.292,.016,.017],[-7.726,0,-.257,.161,.096],[-6.566,0,-.173,.398,.215],
    [-5.732,0,-.109,.546,.31],[-4.231,0,-.039,.789,.441],[-2.759,0,-.021,.981,.546],
    [-1.372,0,-.03,1.131,.597],[.165,0,-.047,1.297,.646],[1.518,0,-.029,1.193,.531],
    [2.552,0,-.071,.903,.406],[3.443,0,-.093,.655,.233],[4.306,0,-.056,.436,.158],
    [4.575,0,-.045,.294,.09]
  ],.734)
  patch(b,body,-PI,PI,-8.126,4.575,graphite,50,64)
  for(const [lo,hi,m] of [[-8.12,-7.11,graphite],[-7.077,-5.613,tram],[-5.581,-3.118,skin],[-3.081,-.55,skin],[-.521,1.096,dull],[1.126,2.514,iron]] as const)
    skinTile(b,body,-1.441,1.441,lo,hi,m,.029,28,11)
  patch(b,body,1.632,4.653,-5.58,2.056,iron,26,28,.019)
  b.rod([0,-.291,-8.51],[0,-.292,-8.089],.008,titanium,.037,10)
  b.rod([0,-.291,-8.377],[0,-.291,-8.332],.02,warning,.021,8)
  const canopy=loft([
    [-5.552,0,.128,.187,.031],[-5.183,0,.182,.409,.214],[-4.462,0,.226,.572,.489],
    [-3.497,0,.263,.666,.736],[-2.626,0,.265,.7,.886],[-1.836,0,.276,.695,.878],
    [-1.122,0,.258,.664,.79],[-.411,0,.225,.598,.701],[.515,0,.21,.506,.509]
  ],.936)
  patch(b,canopy,-1.69,1.69,-5.552,.515,black,40,45,.02)
  patch(b,canopy,-1.461,1.461,-5.363,-.697,glassDark,38,43,.047)
  for(const [z,w] of [[-5.18,.029],[-3.349,.034],[-1.115,.056],[-.79,.11]]){
    patch(b,canopy,-1.572,1.572,z-w,z+w,black,38,2,.056)
    patch(b,canopy,-1.481,1.481,z-w,z-w+.014,tram,38,1,.061)
  }
  const spine=loft([
    [-1.136,0,.264,.686,.768],[-.371,0,.194,.701,.719],[.53,0,.176,.667,.652],
    [1.422,0,.133,.541,.469],[2.651,0,.046,.443,.27],[3.891,0,.007,.269,.15],[4.4,0,-.036,.178,.114]
  ],.74)
  patch(b,spine,-1.53,1.53,-1.136,4.412,black,32,33,.031)
  for(const [z1,z2,mat] of [[-1.104,-.289,graphite],[-.261,.911,tram],[.953,1.944,dull],[1.979,2.611,graphite],[2.646,3.642,iron],[3.683,4.439,carbon]] as const){
    skinTile(b,spine,-1.293,1.293,z1,z2,mat,.061,22,9)
  }
  b.box([0,.832,.044],[.241,.182,.608],black,[.108,0,0],.059)
  b.box([0,.937,.024],[.159,.034,.132],beacon,[.108,0,0],.012)
  b.panel([[.016,.765,.724],[.016,1.043,1.286],[.016,1.047,1.404],[.016,.632,1.392]],[-.047,0,0],iron,black)
  for(const s of [-1,1]){
    b.sign=s
    strip(b,canopy,1.387,1.379,-4.811,-.307,.067,steel,.049,18)
    strip(b,canopy,1.203,1.173,-4.744,-1.145,.019,warning,.05,18)
    strip(b,spine,.796,.637,-.332,2.642,.044,carbon,.066)
    strip(b,spine,.614,.518,.974,1.887,.113,accent,.067)
    for(let i=0;i<6;i++){
      const z=2.677+i*.135
      const p=spine(.58,z,.068)
      b.box(p,[.161,.036,.078],black,[.216,.076*s,-s*.28],.01)
      b.box([p[0],p[1]+.014,p[2]-.029],[.155,.031,.022],tram,[.216,.076*s,-s*.28])
    }
    // Angle sensors and recessed chines below the anti-glare rail.
    strip(b,body,1.349,.984,-7.642,-4.177,.083,gap,.031,13)
    const chine=loft([[-6.612,.348,-.14,.028,.033],[-5.15,.659,.001,.094,.068],
      [-3.68,.879,.127,.181,.158],[-2.132,1.091,.212,.278,.258],
      [-.732,1.232,.287,.266,.214],[.462,1.078,.241,.174,.18]],.69)
    patch(b,chine,-PI,PI,-6.603,.462,graphite,20,23)
    skinTile(b,chine,-.266,1.486,-5.479,-3.863,ceramic,.025,11,7)
    skinTile(b,chine,-.266,1.486,-3.826,-1.402,tram,.024,11,9)
    strip(b,chine,1.431,1.569,-5.177,-1.116,.094,accent,.03,19)
    strip(b,chine,.028,.017,-4.024,-2.081,.174,black,.028,11)
    for(let i=0;i<7;i++)pin(b,chine(.384,-3.59+i*.324,.029),.013,chrome)
    tube(b,[[.547,.002,-5.916],[.676,.117,-5.163],[.75,.236,-4.426],[.891,.297,-3.446]],.023,steel,12)
    b.rod([.617,-.077,-5.536],[.767,-.065,-5.952],.037,iron,.014,9)
    b.rod([.331,-.136,3.412],[.234,-.087,4.967],.085,black,.05,12)
    b.rod([.242,-.092,4.801],[.228,-.086,4.983],.052,steel,.043,12)
    b.rod([.063,.053,4.271],[.316,.047,4.182],.017,nav,.013)
  }
  b.sign=1
  b.box([0,-.033,4.534],[.556,.157,.134],carbon,[0,0,0],.03)
  b.box([0,-.008,4.604],[.303,.038,.017],nav)
}

// Quadratic transition around each spar intersection avoids hard facets
// in the normal field while preserving the designed sweep away from it.
const join=(x:number,r:number)=>x<-r?0:x>r?x:(x+r)**2/(4*r)
const lead=(x:number)=>-5.434+(x-.58)*2.185-.85*join(x-1.52,.29)
const aft=(x:number)=>3.031+(x-.58)*.0363-.1503*join(x-2.37,.345)+.377*join(x-4.216,.332)
const deck=(x:number,z:number)=>.274-.0313*x-.024*z+.05*max(0,x-4.72)**2-.433*pow(clamp((-z-.89)/4.2),1.14)
const aero:R=(x,t,h=0)=>{
  const z=mix(lead(x),aft(x),t)
  const y=deck(x,z)
  const wing=(1-smoothOut(x))*.181+.025
  const shoulder=.159*Math.exp(-((x-1.98-.078*z)**2)*1.451)*sin(t*PI)**2
  const toe=Math.sqrt(Math.max(0,t+.001))*Math.exp(-t*3.74)
  return [x,y+wing*(sin(t*PI)+.729*toe)+shoulder+h,z]
}
const smoothOut=(x:number)=>clamp((x-.61)/5.37)
const wx=(x:number,z:number,h=0)=>aero(x,(z-lead(x))/(aft(x)-lead(x)),h)
function crease(b:Model,p:P,q:P,w=.011,mat:Paint=black){
  b.rod(p,q,w,mat,w,5,true)
}
function planform(b:Model){
  // Slight camber over a tapered spar, split into leading-edge slats,
  // maintenance covers, control surfaces and the fixed centre wing box.
  const lower:R=(x,t,h=0)=>{
    const p=aero(x,t,h)
    p[1]-=(.401-.316*smoothOut(x))*(.33+.67*sin(t*PI))
    return p
  }
  patch(b,aero,.572,5.897,0,1,black,53,18)
  patch(b,lower,.572,5.897,0,1,graphite,53,18)
  const xs=[.573,1.511,2.498,3.443,4.215,5.279,5.895]
  for(let j=0;j<xs.length-1;j++){
    const a=xs[j],d=xs[j+1]
    for(let j=0;j<10;j++){
      const l=mix(a,d,j/10),r=mix(a,d,(j+1)/10)
      b.quad(aero(l,0),lower(l,0),lower(r,0),aero(r,0),tram)
      b.quad(aero(l,1),lower(l,1),lower(r,1),aero(r,1),rubber)
      b.rod(aero(l,.004,.019),aero(r,.004,.019),.029,titanium,.029,12)
    }
    for(const [t,k,m] of [[.002,.041,steel],[.047,.123,j===2||j===4?graphite:tram],[.128,.431,j<1?tram:j===3?ceramic:skin],
      [.438,.707,j===2?ceramic:j===4?dull:skin],[.717,.869,graphite],[.877,.992,black]] as const){
      patch(b,aero,a+.006,d-.006,t,k,m,14,10,.023)
    }
    if(j>1){
      for(let t=0;t<8;t++)pin(b,aero(mix(a,d,.043+.124*t),.394,.021),.013,iron)
      for(let t=0;t<6;t++)pin(b,aero(mix(a,d,.057+.177*t),.152,.021),.012,iron)
      for(let i=0;i<5;i++)crease(b,aero(d-.02,.126+.128*i,.025),aero(d-.02,.254+.128*i,.025),.006,tram)
    }
  }
  strip(b,aero,4.62,4.89,.142,.703,.109,accent,.029,13)
  strip(b,aero,4.451,4.681,.141,.699,.023,accent,.029,12)
  strip(b,aero,5.52,5.527,.126,.87,.199,graphite,.041,10)
  // Aft inspection hatch and reinforcing strakes.
  for(let i=0;i<3;i++){
    const x=2.842+i*.49
    const z=1.578+i*.142
    b.panel([wx(x,z-.531,.038),wx(x,z+.441,.054),wx(x+.338,z+.49,.058),wx(x+.367,z-.038,.061)],
      [0,-.074,0],i===1?ceramic:dull,graphite,.087)
    for(let j=0;j<4;j++)pin(b,wx(x+.043+j%2*.248,z+.225+Math.floor(j/2)*.148,.061),.014,black)
  }
  for(let i=0;i<5;i++){
    const p=aero(3.601,.223+i*.043,.031)
    b.box(p,[.208,.016,.04],gap,[.041,-.314*b.sign,-.046*b.sign])
  }
  b.quad(wx(3.61,1.284,.084),wx(4.356,1.393,.061),wx(4.22,1.072,.072),wx(3.52,.944,.074),numberBlack,b.sign===1?badge(1):[1,.5,0,.75])
  b.quad(wx(4.975,2.694,.064),wx(5.366,2.761,.058),wx(5.362,2.579,.059),wx(4.958,2.513,.066),numberWhite,b.sign===1?badge(2):[1,.25,0,.5])
  // Deployed flaps fit into a slot under the final skin course.
  for(let i=0;i<3;i++){
    const x=2.696+1.286*i,z=2.627+.101*i
    b.rod(wx(x,z-.47,.041),wx(x,z+.289,.072),.051,iron,.026,10)
    b.rod(wx(x,z-.124,.066),wx(x,z+.212,.082),.032,chrome,.031,10)
    b.box(wx(x,z-.358,.061),[.127,.068,.253],tram,[.029,.017,0],.023)
  }
  for(let j=0;j<4;j++){
    const x=1.83+j*.051
    b.box(aero(x,.311+j*.034,.064),[.287,.024,.091],gap,[.02,-.251*b.sign,0])
  }
  // Low-aspect turned tips with coloured glass set behind a sacrificial rail.
  const tip=loft([[2.168,5.701,.077,.014,.014],[2.43,5.794,.127,.102,.084],
    [2.892,5.866,.172,.15,.108],[3.31,5.879,.201,.139,.099],[3.761,5.923,.197,.044,.044]],.69)
  patch(b,tip,-PI,PI,2.163,3.761,carbon,20,15)
  skinTile(b,tip,-1.52,1.434,2.444,2.869,tram,.012,10,5)
  skinTile(b,tip,-1.52,1.434,3.061,3.371,accent,.013,10,5)
  patch(b,tip,.182,2.121,2.911,3.05,b.sign>0?[0x7cedb5,.21,.2,10]:nav,12,5,.017)
  b.rod([5.93,.197,3.721],[5.94,.169,4.127],.018,steel,.009,9)
  b.rod([5.74,.184,3.251],[5.846,.189,3.416],.026,line,.033,8)
  b.panel([[5.492,.113,2.156],[5.842,.211,3.291],[6.156,.534,3.589],[6.097,.518,3.294]],
    [-.028,-.048,.013],iron,tram)
}
export function elevon(){
  const b=new Model()
  for(let j=0;j<2;j++){
    const a=j===0?0:1.284,d=j===0?1.26:2.547
    const z0=j===0?.758:.619,z1=j===0?.614:.817
    const p=(x:number,z:number,y=0):P=>[x,.054-.0381*x-.044*z+y,z]
    b.panel([p(a,0),p(a,z0),p(d,z1),p(d,.095)],[0,-.119,0],graphite,black)
    b.panel([p(a+.017,.081,.026),p(a+.028,z0-.11,.026),p(d-.018,z1-.112,.026),p(d-.021,.169,.026)],[0,-.079,0],j?dull:tram,iron,.036)
    for(let i=0;i<3;i++){
      const x=mix(a,d,(i+.5)/3)
      b.rod(p(x,.068,.028),p(x,.352,.021),.018,chrome,.016,8)
    }
    b.rod(p(a+.04,z0-.014,-.067),p(d-.04,z1-.016,-.067),.011,steel,.009,7)
    b.box(p(a+.19,.288,.036),[.127,.018,.132],black,[.04,0,-.038])
    if(j)b.rod(p(d-.478,z1-.057,-.033),p(d-.17,z1-.031,-.035),.021,nav,.019,8)
  }
  return b.geometry()
}
function fin(b:Model){
  const p=(y:number,z:number,h=0):P=>[2.236+y*.556+.032*z+h,y,z]
  const depth:P=[-.096,.023,0]
  const core=[p(.194,-.077),p(.22,2.675),p(1.872,3.755),p(2.339,3.769),p(2.338,3.071)]
  b.panel(core,depth,graphite,black,.018)
  const flank=(yy:number,z:number,s:number,h=.008)=>p(yy,z,s>0?h:-.112-h)
  for(const s of [-1,1]){
    const a=(y:number,z:number,h=.014)=>flank(y,z,s,h)
    b.panel([a(.287,.137),a(.302,1.987),a(1.912,3.174),a(2.061,2.76)],
      [-.057*s,0,0],dull,iron,.032)
    b.panel([a(.371,2.081),a(.372,2.721),a(1.862,3.664),a(1.934,3.211)],
      [-.056*s,0,0],iron,black,.043)
    b.panel([a(2.087,2.768,.023),a(1.989,3.583,.023),a(2.277,3.727,.023),a(2.295,3.066,.023)],
      [-.045*s,0,0],graphite,iron,.056)
    b.quad(a(1.912,2.562,.031),a(1.857,3.154,.031),a(2.036,3.254,.031),a(2.082,2.781,.031),accent)
    b.quad(a(.374,.381,.033),a(.392,.654,.033),a(1.778,2.688,.034),a(1.811,2.446,.033),graphite)
    b.quad(a(1.117,1.625,.034),a(1.09,2.523,.034),a(1.496,2.813,.034),a(1.53,2.086,.034),numberWhite,
      b.sign*s>0?[1,.75,0,1]:badge(0))
    b.quad(a(.519,.913,.037),a(.498,1.88,.037),a(.724,2.034,.037),a(.723,1.229,.037),numberWhite,
      b.sign*s>0?[1,.5,0,.75]:badge(1))
    for(let i=0;i<13;i++)b.rod(a(.367+i*.117,2.002+i*.089,.023),a(.367+i*.117,2.002+i*.089,.044),.011,chrome,.009,6)
    for(let j=0;j<3;j++){
      const y=.349+j*.49,z=1.987+j*.379
      b.rod(a(y,z,.019),a(y+.214,z+.157,.025),.027,steel,.022,7)
    }
  }
  b.rod(p(.3,.107,-.042),p(2.261,3.037,-.042),.043,steel,.019,9)
  b.rod(p(2.342,3.113,-.04),p(2.339,3.692,-.04),.03,carbon,.026,9)
  b.rod(p(2.342,3.395,-.04),p(2.339,3.497,-.04),.031,line,.032,9)
  b.rod(p(.918,3.149,-.04),p(1.47,3.507,-.04),.017,nav,.017,7)
  b.rod(p(1.879,3.719,-.063),p(1.924,4.151,-.058),.021,steel,.007,7)
  for(let j=0;j<4;j++){
    const x=2.42+j*.053,z=.897+j*.341
    b.box([x,.241,z],[.262,.171,.249],j%2===0?iron:tram,[.04,-b.sign*.21,-b.sign*.16],.037)
  }
}

function nacelle(b:Model){
  const m=loft([
    [-3.412,1.321,-.063,.176,.124],[-2.795,1.464,-.066,.523,.374],
    [-1.881,1.561,-.069,.728,.559],[-.432,1.62,-.046,.859,.694],
    [.867,1.631,-.033,.922,.743],[1.766,EX,-.049,.893,.741],
    [2.36,EX,EY,.838,.734],[2.969,EX,EY,.745,.691],[3.36,EX,EY,.691,.648]
  ],.828)
  patch(b,m,-PI,PI,-3.412,3.36,rubber,38,31)
  // Split upper cowl can be unlatched near the dark pressure slots.
  for(const [lo,hi,mat] of [[-3.36,-1.932,iron],[-1.891,-.557,tram],[-.506,.628,skin],[.674,1.563,ceramic],
    [1.608,2.079,graphite],[2.119,2.386,oxide]] as const){
    skinTile(b,m,-1.288,1.369,lo,hi,mat,.052,25,9)
    skinTile(b,m,1.51,4.872,lo,hi,dull,.023,21,6)
  }
  for(const s of [-1,1]){
    const u=s*.844
    strip(b,m,u,u*.776,-1.832,1.567,.021,black,.064,23)
    strip(b,m,u*.889,u*.7,-1.69,.086,.041,accent,.067,15)
    for(let i=0;i<12;i++){
      const t=i*.193-1.063
      const p=m(u*.971,t,.056),q=m(u*.971,t,.077)
      b.rod(p,q,.015,steel,.012,6)
    }
    b.rod(m(u*.933,1.217,.042),m(u*.914,1.37,.047),.059,iron,.037)
    b.rod(m(u*.912,1.381,.047),m(u*.741,1.891,.039),.021,titanium,.024)
    tube(b,[m(s*1.242,-1.206,.042),m(s*1.242,.933,.027),m(s*1.168,1.586,.044),m(s*.836,2.768,.086)],.044,titanium,14)
  }
  // Intake splitter lips, shadowed vanes and fixed inlet guide plates.
  const intake=loft([[-2.441,1.74,.207,.23,.103],[-2.326,1.765,.215,.302,.148],
    [-1.862,1.799,.251,.379,.226],[-1.204,1.817,.271,.399,.263],[-.954,1.819,.253,.327,.237]],.703)
  patch(b,intake,-1.401,1.768,-2.44,-.954,dull,17,12,.034)
  skinTile(b,intake,-1.351,1.728,-2.436,-2.361,steel,.051,17,3)
  b.loft([[-2.433,1.742,.208,.248,.119],[-2.411,1.742,.208,.255,.12]],gap)
  for(let j=0;j<5;j++){
    const x=1.598+j*.073
    b.rod([x,.159,-2.45],[x,.299,-2.45],.009,tram,.009,5)
  }
  for(let i=0;i<7;i++){
    const z=-.374+i*.129
    const p=m(.272,z,.066)
    b.box(p,[.316,.037,.086],rubber,[.057,.133*b.sign,-.137*b.sign],.009)
    b.box([p[0],p[1]+.019,p[2]+.016],[.303,.02,.031],steel,[-.351,.133*b.sign,-.137*b.sign])
  }
  // Narrow spine with removable inspection cover, stencils and fasteners.
  skinTile(b,m,-.422,.427,.794,1.506,tram,.069,15,7)
  for(let j=0;j<4;j++){
    const z=.882+.156*j
    pin(b,m(-.365,z,.069),.02)
    pin(b,m(.367,z,.069),.02)
  }
  b.quad(m(-.271,1.377,.09),m(.271,1.377,.09),m(.271,1.117,.099),m(-.271,1.117,.099),
    numberBlack,b.sign<0?[1,0,0,.25]:badge(3))
  strip(b,m,-.288,-.286,.728,1.57,.036,accent,.076,7)
  for(const a of [-.503,.511]){
    b.rod(m(a,1.677,.054),m(a,2.138,.068),.066,black,.044)
    b.rod(m(a,1.628,.068),m(a,2.452,.073),.029,steel,.032)
  }
  // Hot section. Dark actuators between the cooled outer fairing and nozzle.
  const polar=(a:number,r:number,z:number):P=>[EX+cos(a)*r,EY+sin(a)*r,z]
  for(const [z,w,r,mat] of [[2.31,.039,.898,iron],[2.411,.059,.848,tram],[2.51,.069,.793,burnt],[2.719,.035,.783,steel],[2.821,.083,.801,oxide],[3.124,.128,.826,iron],[3.291,.034,.824,steel]] as const)
    b.rod([EX,EY,z],[EX,EY,z+w],r,mat,r*.996,40,true)
  for(let j=0;j<26;j++){
    const a=j*T/26
    b.rod(polar(a,.791,2.429),polar(a+.033,.757,3.161),.028,j%3===1?steel:burnt,.027,7)
    if(j%2===0){
      b.rod(polar(a,.826,2.428),polar(a,.814,2.746),.039,graphite,.042,8)
      b.rod(polar(a,.815,2.761),polar(a,.81,3.172),.021,chrome,.02,8)
    }
    if(j%4===0)tube(b,[polar(a,.856,2.392),polar(a+.14,.858,2.606),polar(a+.161,.838,2.916),polar(a+.12,.796,3.186)],.024,oxide,8)
  }
  // Iris vanes have a cool outer skin, overlapping dark seals and glowing throat.
  b.rod([EX,EY,3.016],[EX,EY,3.231],.668,gap,.668,48)
  b.rod([EX,EY,3.236],[EX,EY,3.242],.559,flame,.559,58)
  b.rod([EX,EY,3.243],[EX,EY,3.438],.181,burnt,.081,30)
  b.rod([EX,EY,3.441],[EX,EY,3.444],.079,heat,.079,28)
  for(const [z,r,w,mat] of [[3.24,.561,.039,heat],[3.241,.47,.017,burnt],[3.249,.389,.025,heat],
    [3.255,.223,.021,steel],[3.379,.672,.041,oxide],[3.51,.619,.011,heat],[3.813,.559,.009,oxide]] as const)
    b.hoop([EX,EY,z],r,w,mat,40)
  for(let j=0;j<22;j++){
    const a=(j+.5)*T/22,d=T/44
    const q=(r:number,z:number,k:number)=>polar(a+k*d,r,z)
    const face=(r:number,z:number,rr:number,zz:number,w:number,mat:Paint)=>{
      b.quad(q(r,z,-w),q(r,z,w),q(rr,zz,w),q(rr,zz,-w),mat)
    }
    face(.812,3.306,.618,4.012,1.017,gap)
    face(.831,3.323,.775,3.624,.938,j%2?burnt:steel)
    face(.775,3.624,.62,EZ,.931,j%3===0?oxide:j%3===1?tram:iron)
    face(.843,3.318,.845,3.469,.322,titanium)
    b.rod(q(.85,3.397,0),q(.686,3.818,0),.021,steel,.015,6)
    face(.619,EZ,.544,EZ-.014,.941,steel)
    face(.544,EZ-.014,.642,3.533,.96,burnt)
    face(.642,3.533,.535,3.255,.948,oxide)
    b.rod(q(.568,3.829,-.93),q(.51,3.357,-.939),.012,j%2===0?burnt:heat,.018,5)
    b.rod(q(.211,3.25,0),q(.487,3.258,.831),.012,burnt,.018,5)
  }
  // Service channel between the dorsal spine and the nacelle.
  for(let j=0;j<7;j++){
    const z=.958+j*.241
    b.box([.824,.434-.049*j,z],[.319,.078,.146],j%2===0?black:iron,[.167,.024,-.136*b.sign],.019)
  }
  for(const [x,w,y,mat] of [[.601,.048,.544,iron],[.71,.019,.489,warning],[.796,.021,.49,oxide],[.968,.039,.484,titanium]] as const){
    tube(b,[[x+.134,y,1.197],[x+.05,y-.014,1.736],[x,y-.13,2.173],[x-.089,y-.219,2.919],[x-.041,y-.379,3.436]],w,mat,13)
  }
}
export function swift(){
  const b=new Model()
  fuselage(b)
  for(const s of [-1,1]){
    b.sign=s
    planform(b)
    nacelle(b)
    fin(b)
  }
  b.sign=1
  return b
}
