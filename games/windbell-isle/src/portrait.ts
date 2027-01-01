import * as THREE from 'three'
import {V,vec,arr,P,Pair,TAU,sin,cos,clamp,lerp,abs,smooth,min,max,rng,tint,tone,canvasTexture} from './lib'
import {Brush,K,Ring} from './brush'
import {facial} from './anatomy'
import {ribbon} from './groom'

export const dye={
  skin:0xd2a181,skinShadow:0xa96954,ginger:0x6f3b24,umber:0x39211a,honey:0xa56543,
  teal:0x265051,sea:0x285855,jade:0x779c93,night:0x202c35,shade:0x171f23,
  boot:0x37241c,leather:0x623c29,saddle:0x966141,white:0xc1b89f,linen:0xb6a88b,
  sun:0xd3a65a,brass:0x99724a,scarf:0x883225,ruby:0x6f2421,blush:0xce846a
}
export type Look={
  hair:number;shadow:number;highlight:number;blue:number;light:number;scarf:number;
  skin:number;hat:number;style:number;identity?:number
}
export const LOOKS:Look[]=[
  {hair:0x5c3424,shadow:0x221616,highlight:0x9a5433,blue:0x2d5055,light:0x829d93,scarf:0x923828,skin:0xd69e7e,hat:0x5f4730,style:0},
  {hair:0x382821,shadow:0x1b1515,highlight:0x876456,blue:0x3f4954,light:0x99a6a9,scarf:0x8b582f,skin:0xc19375,hat:0x453832,style:1},
  {hair:0x966e4a,shadow:0x4b3627,highlight:0xd3a16d,blue:0x79443b,light:0xc58c62,scarf:0x38514c,skin:0xd7ac8c,hat:0x895a33,style:2},
  {hair:0x534b49,shadow:0x292429,highlight:0xb7aa9c,blue:0x464258,light:0xbfa8a4,scarf:0x405666,skin:0xc69776,hat:0x5f4a43,style:3},
  {hair:0x211714,shadow:0x130e0d,highlight:0x463226,blue:0x445144,light:0xaba17d,scarf:0x865833,skin:0x8a5639,hat:0x41423e,style:4}
]
export function lock(b:Brush,knots:P[],radii:number[],ratio:number,c:number,k=K.hair,res=12,segments=8){
  // A flattened, curved tapered section for individual locks and flight feathers.
  const curve=new THREE.CatmullRomCurve3(knots.map(vec))
  const points=curve.getPoints(res)
  let previous=V(1,0,0)
  for(let i=0;i<=res;i++){
    const p=points[i],t=i/res
    const v=points[min(i+1,res)].clone().sub(points[max(0,i-1)]).normalize()
    const u=previous.clone().addScaledVector(v,-previous.dot(v))
    if(u.lengthSq()<.001)u.set(0,1,0).cross(v)
    u.normalize();previous=u
    const w=v.clone().cross(u).normalize()
    const l=t*(radii.length-1),m=Math.floor(l)
    const r=lerp(radii[m],radii[min(m+1,radii.length-1)],l-m)
    for(let j=0;j<=segments;j++){
      const a=j*TAU/segments
      const n=u.clone().multiplyScalar(cos(a)*ratio).addScaledVector(w,sin(a)).normalize()
      const q=p.clone().addScaledVector(u,cos(a)*r).addScaledVector(w,sin(a)*r*ratio)
      const f=b.vertex(arr(q),arr(n),c,k,.932+.09*t,j/segments,t)
      if(i&&j)b.indices.push(f-segments-2,f-segments-1,f,f-segments-2,f,f-1)
    }
  }
}
export function diamond(b:Brush,x:number,y:number,z:number,w:number,h:number,thick:number,c:number,k=K.gold){
  const a:P=[x,y+h,z],l:P=[x-w,y,z],d:P=[x,y-h,z],r:P=[x+w,y,z]
  const m:P=[x,y,z+thick]
  b.face(a,l,m,c,k);b.face(l,d,m,c,k);b.face(d,r,m,c,k);b.face(r,a,m,c,k)
}
// The crown follows a tilted ellipsoid. Hairline, temples, sideburns and nape
// are fitted separately so that a close camera can see the ears and jaw.
function coiffure(b:Brush,look:Look){
  const {hair,shadow,highlight,style}=look
  const rand=rng(772+(look.identity??style)*393),pi=Math.PI
  const male=style===1||style===4
  const rx=male?.0856:.0808,ry=male?.108:.114,rz=male?.0965:.1037
  const rim=(a:number)=>{
    const t=abs(Math.atan2(sin(a),cos(a)))
    if(!style)return .936+.072*sin(2*a+.181)+.051*cos(4*a)+.318*smooth(.613,1.232,t)+
      .323*smooth(1.114,1.484,t)+.747*smooth(1.562,2.343,t)+.013*cos(17*a)
    return .917+.026*cos(a*4.47)+.188*smooth(.12,1.16,t)+.431*smooth(.741,1.34,t)+
      .155*Math.exp(-((t-1.22)**2)*76)+.773*smooth(1.58,2.433,t)+.027*sin(a*10.)
  }
  const q=(a:number,t:number,r=0):P=>{
    const curl=(style===4?.0014:.0005)*sin(t*49.+3.2*sin(a*18))*sin(a*26.+4.*sin(t*9.))
    const d=r+curl
    return [(rx+d)*sin(a)*sin(t),.0156+(ry+d)*cos(t),-.008+(rz+d)*cos(a)*sin(t)]
  }
  const ring=style===0?88:54,rows=style===0?27:16
  for(let i=0;i<=rows;i++)for(let j=0;j<=ring;j++){
    const a=j/ring*TAU,t=i/rows,angle=.002+(rim(a)-.002)*t
    const p=q(a,angle,-.001-.004*smooth(.935,1.,t))
    const n=arr(V(p[0]/rx,(p[1]-.0156)/ry,(p[2]+.008)/rz).normalize())
    const k=b.vertex(p,n,tint(shadow,hair,.627),K.hair,.94-.314*smooth(.86,1.,t),j/ring,t)
    if(i&&j)b.indices.push(k-ring-2,k-ring-1,k,k-ring-2,k,k-1)
  }
  // Guided sweeping strands with strand-to-strand variation and flyaways.
  const pigment=(h:number)=>h>.856?tint(hair,highlight,(h-.856)*3.081):tint(shadow,hair,.43+.647*rand())
  const strand=(points:P[],wide:number,bright:number,r=.49,res=12)=>{
    ribbon(b,points,wide,pigment(bright),res,true,(rand()-.5)*.474)
  }
  const groups=look.identity?74:style===0?271:128
  for(let i=0;i<groups;i++){
    const f=i/groups,a=TAU*(f+(rand()-.5)*.38/groups)
    const thick=i%3!==0
    const thickEnd=thick?(male?.0098:.00986):.00111+.00237*rand()
    const w=rand()*TAU,offset=rand()*.004+.001
    const wave=style===4?.0033:male?.002:.00085
    const p:P[]=[]
    const begin=rim(a)+.006+rand()*.084
    const end=male?-.276+.54*rand():-.233+.387*rand()
    for(let j=0;j<=7;j++){
      const t=j/7,angle=a-.19*t-.24*sin(a)*sin(t*pi)+sin(t*5+w)*.032
      const d=sin(t*pi)*.0028+wave*sin(t*16+w)+offset-.0069*(1-smooth(0,.14,t))
      p.push(q(angle,lerp(begin+.028,end,t),d))
    }
    strand(p,thickEnd,rand(),.54,style===0?23:13)
    if(abs(Math.atan2(sin(a),cos(a)))<1.5){
      for(let q0=0;q0<(style===0?4:2);q0++){
        const az=a+rand()*.016
        const t=rim(az)+.113*rand()
        const root=q(az,t,-.004),u=q(az,t-.094,.001),m=q(az-.037,t-.216,.002+rand()*.002)
        const end=q(az-.106,t-.631,.0035)
        lock(b,[root,u,m,end],[.00011,.00039,.00034,.0001],.8,pigment(rand()),K.hair,7,3)
      }
    }
  }
  if(!style){
    // Bundles sweep from an off-centre part, past the temples to the tie.
    // Guide points are in the same scalp parameterization as the hairline.
    for(const side of [-1,1]){
      const ahead=side===1
      for(let j=0;j<137;j++){
        const layer=j/137,fine=j%3!==0,r=rand()
        const edge=.035*(r-.5)+.019*cos(j)
        const base=q(-.268-.061*layer,.593+.266*(1-layer),-.0006)
        const locks:P[]=[base]
        const spread=layer*.497
        const wave=.049*sin(j*.51)
        const knots=[
          [-.267+side*.084,.99-spread],
          [ahead?.043:-.619,(ahead?1.181:1.129)-spread],
          [side*(ahead?.428:.918),(ahead?1.239:1.131)-spread],
          [side*(ahead?.841:1.187),(ahead?1.178:1.252)-spread*.786],
          [side*1.311,1.274-spread*.613],
          [side*1.694,1.395-spread*.602],
          [side*2.196,1.597-spread*.669],
          [side*2.715,1.583-spread*.594],
          [side*3.088,1.459+.026*wave-.052*layer]
        ]
        for(let k=0;k<knots.length;k++){
          const [a,t]=knots[k],u=k/(knots.length-1)
          const d=.0029+.0057*rand()+.0064*sin(pi*(u+.042))+.0026*cos(5.1*u+wave)
          const angle=t+edge+.038*wave+.032*sin(3.17*u+j*.116)+.017*sin(7.82*u+j*.407)
          const p=q(a+.021*sin(j+u),angle,d)
          if(k===knots.length-1){p[0]=side*r*.016;p[1]=.031+edge*.431;p[2]=-.101}
          locks.push(p)
        }
        strand(locks,fine?.00086+rand()*.00261:.00483+rand()*.0068,rand(),.57,36)
      }
      // Loose hairs break the silhouette on the brow and soften the cheek.
      for(let j=0;j<47;j++){
        const m=rand(),w=rand(),r=rand()
        const x=side*(.0681+.0078*r)
        const y=-.0181-(ahead?.061:.042)*m
        const hair:P[]=[
          q(side*.971,.984+.146*m,.0041),
          q(side*1.116,1.161+.116*m,.0079),
          [x,.043+.011*r,.044+.009*w],
          [x+side*(.0038-.0032*m),.023+.0073*r,.037+.011*w],
          [x+.0051*side,.0021+.006*(w-.5),.033+.012*w],
          [x+(.0048+.007*r)*side,y*.456,.026+.016*w],
          [x+side*(-.005+.021*rand()),y,.026+.017*r]]
        strand(hair,j%14===0?.0034:.00031+.00146*rand(),rand(),.4,29)
      }
      for(let j=0;j<23;j++){
        const a=rand(),d=.003*a
        const fine:P[]=[
          q(-.179+side*.041,.871-.016*a,.007),
          q(-.186+side*.211,1.072+.084*a,.011+d),
          q(side*.566,1.198+.123*a,.0099+d),
          q(side*.916,1.151+.167*a,.012),
          q(side*1.29,1.357+.087*a,.0073),
          q(side*1.39,1.589+.116*a,.001)]
        strand(fine,.00051+rand()*.00098,rand(),.4,22)
      }
    }
    return
  }
  if(style===4){
    for(let i=0;i<(look.identity?279:536);i++){
      const a=rand()*TAU,t=Math.sqrt(rand())*rim(a)
      const p=q(a,t,.001+rand()*.003),r=.0019+rand()*.0028
      b.orb(p,[r,r*.991,r],pigment(rand()),K.hair,1)
    }
  }else{
    for(const s of [-1,1]){
      const large=41
      for(let j=0;j<large;j++){
        const t=rand(),v=rand(),w=rand()
        const strandR=(j%3===0?.01179:.00156+rand()*.00367)*1.086
        const wind=s*(.002+.003*v)
        const start=(style===2?.021:style===1?.032:-.011)+.014*t
        const p:P[]=[ 
          [start,.076+.012*t,.066+.006*v],
          [start+s*.012,.094+.011*t,.073-.01*t+.006*w],
          [s*(.043+.012*t),.087+.021*t+(s<0?.008:0),.071-.021*t+.008*v],
          [s*(.068+.002*w),.052+.043*t,.044-.018*t+.009*v],
          [s*(.08+.001*v),.038+.048*t,.013-.021*t+.004*v],
          [s*(.081-.012*t),.026+.041*t,-.03+wind],
          [s*.048,.017+.042*t,-.088+.011*v],
          [wind,.017+.039*t,-.107]]
        if(!male&&style!==3&&j<large*.67){
          const sweep=(1-t)*.028+.012*v
          p[1][1]-=.019*(1-t);p[1][2]+=.0039
          p.splice(2,0,[s*.019+start*.51,.079+.018*t-sweep,.081+.004*w])
          p[3][1]-=sweep*1.225;p[3][2]+=.0035+.0091*(1-t)
          p[4][1]-=sweep*.37
        }
        if(male)for(let i=0;i<p.length;i++){
          p[i][0]*=1.033;p[i][1]=p[i][1]*.918+.003
          p[i][2]+=.005*sin(i*2.637+w*3.)
        }
        if(style===2)for(const q of p){
          const cover=smooth(.046,.082,q[1])
          q[1]-=.009*cover
          if(q[2]>.032)q[2]-=.0084*cover
          q[0]*=1-.116*cover
        }
        strand(p,strandR,rand(),.56,male?19:27)
      }
      const wisps=14
      for(let i=0;i<wisps;i++){
        const w=rand(),f=rand(),x=s*(.069+w*.008)
        const bottom=male?.0005:style===3?-.036:s<0?-.067:-.104
        strand([[s*.061,.07,.047],[x,.045,.038+f*.007],[x+s*.0015,.022,.027+f*.007],
          [x+s*(w-.51)*.012,.011+(bottom-.01)*.621,.022+.013*w],
          [x+s*(w-.83)*.017,bottom+.041*f,.026+.017*w]],i===0?.00476:.00069+f*.00085,rand(),.538,14)
      }
    }
  }
  if(style===2||style===3){
    b.orb([0,.017,-.09],[.056,.051,.044],hair,K.hair,6)
    for(let i=0;i<27;i++){
      const a=i*TAU/27
      const knots:P[]=[]
      for(let j=0;j<=6;j++){
        const t=j/6,angle=a+1.4*t
        const r=.052*sin(t*2.32+.661)
        knots.push([r*cos(angle),.017+r*sin(angle),-.09-.048*t])
      }
      strand(knots,.0041+rand()*.0031,rand(),.72,11)
    }
  }
}
export function head(b:Brush,look:Look){
  const eyelids=facial(b,look.style,look.skin,look.identity)
  coiffure(b,look)
  return eyelids
}
