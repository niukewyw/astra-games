import {Brush,K,Ring} from './brush'
import {TAU,sin,cos,abs,max,min,lerp,tint,tone,P,Pair,rng,smooth,clamp} from './lib'
import {Look,dye as C,lock,diamond} from './portrait'
import {ribbon} from './groom'
import {neck,yoke,fichuHem} from './wardrobe'
import {cloth,tailor,piping,stitch,buckle,ribbonBand,Cut} from './tailor'
const PI=Math.PI,flat:P=[PI/2,0,0]
export const HIP=.955,HEAD=.582,SHOULDER=.371
export const THIGH=.426,SHIN=.415,UPPER=.289,LOWER=.247
const seam=0x33261e,thread=0xa38860,iron=0x575550,oil=0x483325
const wool=0x373636
const male=(look:Look)=>look.style===1||look.style===4

function compass(b:Brush,x:number,y:number,z:number,r:number){
  b.push(x,y,z,0,r,()=>{
    b.pole([0,0,-.26],[0,0,0],1,.99,C.brass,K.gold,36)
    b.pole([0,0,.007],[0,0,.056],.887,.902,0x222522,K.metal,36)
    b.torus([0,0,.036],.919,.059,C.sun,K.gold,38)
    b.torus([0,0,.066],.692,.024,C.brass,K.gold,34)
    for(let i=0;i<16;i++){
      const a=TAU*i/16
      const h=i%4?.682:.511
      b.pole([h*cos(a),h*sin(a),.083],[.831*cos(a),.831*sin(a),.083],.016,.023,C.sun,K.gold,5)
    }
    b.local([0,0,.119],[0,0,-.379],[1,1,1],()=>{
      diamond(b,0,0,0,.131,.764,.083,C.sun)
      diamond(b,0,0,.043,.498,.084,.067,C.white)
      b.orb([0,0,.151],[.16,.16,.123],0x4aa6a4,K.crystal,3)
    })
  })
}

export function coat(b:Brush,look:Look){
  const {blue,light,scarf}=look
  const man=male(look)
  const linen=look.style===3?0x8a8176:0xbeb199
  neck(b,look)
  const fitted:Ring[]=[
    [-.071,.154,.102,0,-.017],[-.029,.169,.116,0,-.013],[.029,.16,.11,0,-.006],
    [.071,.142,.102],[.12,.129,.097],[.165,.124,.092],[.213,.134,.098,0,.007],
    [.246,.147,.113,0,.011],[.278,.154,.119,0,.014],[.313,.155,.109,0,.013],
    [.346,.159,.096,0,.008],[.367,.168,.084],[.389,.14,.073],[.403,.092,.059],[.412,.061,.052]]
  if(man)for(const row of fitted){
    const y=row[0]
    row[1]+=.036*smooth(.028,.122,y)*smooth(.429,.365,y)
    row[2]=lerp(row[2],.114,smooth(.03,.108,y)*smooth(.382,.313,y))
    if(y>.24)row[4]=(row[4]||0)*.174
  }
  const suit=tailor(fitted,(a,y,t)=>{
    const hip=(1.-smooth(.171,.239,y))*smooth(-.033,.093,y)
    const w=sin(13*a+12*y)+.42*sin(26*a+7*y)
    const fold=sin(y*111+5*sin(a)+.88*sin(a*7))+.36*cos(181*y+7*a)
    const chest=man?0:-.015*Math.exp(-(sin(a)**2)*34)*max(0,cos(a))*smooth(.215,.273,y)*smooth(.35,.277,y)
    const cloth=.0018*w+.0014*fold+.00141*hip*fold+chest
    return [cloth,.002*cos(a*7)*hip,-.003*hip]
  })
  cloth(b,suit,blue,K.costume,62,47)
  for(const s of [-1,1]){
    const lapel:Cut=(a,v,h=0)=>{
      const u=(.018+.068*v+.026*sin(v*PI)+a*.032)*s
      return suit(u,.379+.557*v,.0047+h+.003*sin(v*PI)+.004*sin(PI*a))
    }
    cloth(b,lapel,tone(blue,.713),K.costume,8,22)
    piping(b,lapel,.931,.01,.931,.967,.0019,0x8c7759,K.leather,32)
    stitch(b,lapel,.767,0,.767,.968,thread,41)
    piping(b,suit,s*.188,.286,s*.235,.842,.00251,tone(blue,.6),K.costume,23)
    piping(b,suit,.5+s*.144,.312,.5+s*.087,.887,.00258,tone(blue,.57),K.costume,23)
  }
  const inset:Cut=(u,v,h=0)=>suit((u-.5)*(.018+.153*v),.445+.466*v,h+.0058+.0016*cos(u*61.))
  cloth(b,inset,linen,K.costume,18,24)
  piping(b,inset,.5,.01,.5,.991,.002,0x938061,K.costume,21)
  for(let i=0;i<7;i++){
    const v=.406+i*.048,p=suit(-.014,v,.016)
    b.orb(p,[.0057,.0057,.0029],C.brass,K.gold,2)
  }
  // Two diagonals place the courier's leather harness on the fitted garment.
  ribbonBand(b,[[-.165,.02,-.05],[-.138,.078,-.061],[-.092,.147,-.082],[-.03,.219,-.103],
    [.044,.293,-.109],[.104,.344,-.095],[.137,.387,-.061],[.139,.404,.004]],.0195,C.leather)
  ribbonBand(b,[[.139,.405,-.006],[.132,.385,.051],[.09,.328,.113],[.056,.277,.147],
    [-.004,.234,.134],[-.061,.183,.104],[-.106,.121,.087],[-.148,.053,.052],[-.171,.021,-.006]],.0189,oil)
  buckle(b,[.046,.268,.153],.041,.051,C.brass,0,-.893)
  const belt=tailor([[.012,.179,.124],[.018,.179,.125],[.063,.166,.121],[.068,.162,.119]],
    (a,y)=>[0,.0141*sin(a-.527),-.0052])
  cloth(b,belt,oil,K.leather,53,6)
  for(const t of [.18,.82]){
    stitch(b,belt,0,t,1,t,thread,78,.002)
    piping(b,belt,0,t,1,t,.0016,0x2a1c15,K.leather,54,.0006)
  }
  buckle(b,[.011,.03,.126],.067,.048,C.sun,0,.078)
  for(let j=0;j<5;j++)b.orb(belt(.073+.021*j,.513,.002),[.0027,.0028,.003],seam,K.metal,1)
  for(const u of [.171,.41,.59,.811,.936]){
    cloth(b,belt,C.leather,K.leather,4,4,u-.009,u+.009,0,1,.0047)
    b.orb(belt(u,.739,.006),[.0031,.0031,.0031],C.brass,K.gold,1)
  }
  const shoulder=yoke(b,look,.079,0x28474b,0x49362a,1)
  // A folded silk fichu sits on the actual cut of the shoulder cape. It
  // doubles back at the neckline with a narrow turned hem and whip stitches.
  const collar:Cut=(u,v,h=0)=>{
    const a=u*TAU,s=sin(a),c=cos(a)
    const hem=fichuHem(a)
    const base=hem+(1-hem)*v
    const twist=sin(a*2.-.716)+.478*sin(a*5.)+.27*cos(7*a)
    const fold=.0034*cos(23*v+2.616*twist)+.0051*sin(12*v+2.34*twist)+.0017*cos(39*v-4*a)
    const [x,y,z]=shoulder(u,base,.0136+fold*(.743+.257*v)+h)
    const t=smooth(.519,1.,v),bind=smooth(.933,1.,v)
    const r=.073+.0018*sin(13*a)+.0049*cos(25.72*v-2.4*twist)+h-.028*bind
    return [lerp(x,r*s,t),lerp(y,.471+.004*sin(2*a)-.016*c-.003*twist-.041*(1-v)-.008*bind,t),
      lerp(z,.994*r*c-.004,t)]
  }
  cloth(b,collar,scarf,K.costume,93,43)
  cloth(b,collar,tone(scarf,.835),K.costume,81,5,0,1,.009,.103,.0014)
  for(const t of [.011,.103,.887])piping(b,collar,0,t,1,t,.00146,t===.103?C.brass:tone(scarf,.644),K.costume,127,.00194)
  stitch(b,collar,0,.041,1,.041,thread,127,.0023)
  // Pick out the stamp of the city post in silk on each shoulder.
  for(const s of [-1,1]){
    const stem:Cut=(u,v,h=0)=>shoulder(s*(.106+.116*u),.214+.176*sin(u*PI-.138)+v,.002+h)
    piping(b,stem,0,0,1,0,.00152,thread,K.costume,47)
    for(let i=0;i<8;i++){
      const centre=.143+.099*i
      for(const side of [-1,1]){
        const leaf:Cut=(u,v,h=0)=>stem(centre-.113*v,.086*side*v+sin(v*PI)*(u-.5)*.051,.0011+h)
        cloth(b,leaf,i%2?0xada374:0x778977,K.costume,4,6)
      }
    }
  }
  const pin=collar(-.061,.052,.0037)
  b.local(pin,[-.473,-.347,.213],[1,1,1],()=>{
    for(let j=0;j<12;j++){
      const a=j*TAU/12
      b.orb([.027*sin(a),.027*cos(a),0],[.0033,.004,.0042],C.sun,K.gold,2)
    }
    compass(b,0,0,.009,.0287)
  })
  for(let strand=0;strand<2;strand++){
    const trim:Cut=(u,v,h=0)=>shoulder(-.061+.163*u,.332+.216*u-(.181-.071*strand)*sin(PI*u)+v,.006+h)
    piping(b,trim,0,0,1,0,strand?.00159:.00196,C.brass,K.gold,61)
    for(let n=1;n<19;n++)b.orb(trim(n/19,0,.001),[.00284,.00264,.00231],C.sun,K.gold,1)
    const end=trim(1,0,.001)
    b.orb(end,[.0083,.009,.0061],C.brass,K.gold,3)
    b.orb(trim(1,0,.007),[.0053,.006,.0056],0x5ec4bc,K.cabochon,3)
  }
}

export function dress(b:Brush,look:Look){
  // Tailcoat: centre-back vent, overlapping hip flaps and a short split front.
  // The hem is deformed on the CPU at run time with the legs and the wind.
  const man=male(look),archive=look.style===3
  const length=archive?.654:man?.211:.384
  const lining=tint(look.blue,C.night,.55)
  const rear=look.style===0
  const width=man?.016:0
  const hips=tailor([[-.139,.144+width,.092,0,-.012],[-.083,.168+width,.121,0,-.014],
    [-.043,.164+width,.122,0,-.014],[.012,.151+width,.111],[.047,.146+width,.102]])
  cloth(b,hips,wool,K.costume,32,8)
  for(const s of [-1,1]){
    const layer:Cut=(u,v,h=0)=>{
      const t=1-v
      const a=s*lerp(.023+.653*t*t,.016+PI-.043-.167*t*t,u)
      const y=.025-t*length*(.979-.25*max(0,cos(a))**2+.048*sin(a+s*.763))+
        .037*cos(3*a)*t+.106*t**6*max(0,sin(2.3*PI*u+.12))
      const pleat=.004*sin(12*a+.5*t)+t*(.014*sin(12*a-1.34*t)+.006*cos(18*a+1.1*t))
      const x=.161+.033*t+.019*sin(t*PI)+pleat+width+.087*t*Number(archive)
      const z=.119+.059*t+.009*sin(t*PI)+pleat+.089*t*Number(archive)
      return [(x+h)*sin(a),y,(z+h)*cos(a)-.011-.034*t*t]
    }
    cloth(b,layer,look.blue,K.costume,36,21)
    cloth(b,layer,lining,K.costume,35,4,.001,.999,0,.108,.0021)
    for(const y of [.0,.091]){
      piping(b,layer,.0,y,1,y,.0026,y<.04?seam:thread,K.costume,47,.0033)
      if(rear)stitch(b,layer,.0,y+.019,1,y+.019,thread,57,.00354)
    }
    for(const u of [.012,.473,.986])piping(b,layer,u,0,u,1,.0026,lining,K.costume,21,.0023)
    if(rear){
      for(let i=0;i<6;i++){
        const u=.041+.112*i
        b.orb(layer(u,.056,.004),[.0037,.0039,.0037],C.brass,K.gold,1)
      }
    }
    if(look.style===2||archive)cloth(b,layer,look.light,K.costume,12,19,0,.341,.12,.95,.0051)
  }
}
export function mantle(b:Brush,look:Look){
  const half:Cut=(u,v,h=0)=>{
    const t=1-v
    const a=(u-.5)*(4.533-.98*t)
    const side=abs(sin(a))
    const fold=.012*t*sin(15*a+1.131*t)+.006*sin(9.35*a+.76*t)
    const x=(.113+.143*smooth(.0,.59,t)-.077*t*t+fold)*sin(a)
    const y=.431-(.228+.146*cos(a)+.043*sin(2.*a))*t+.016*sin(6*a+.48)*t
    const z=-.01-(.081+.059*t+fold)*cos(a)-.052*t*t-.037*t*side
    return [x+h*sin(a),y,z-h*cos(a)]
  }
  const deep=tint(look.blue,C.shade,.324)
  cloth(b,half,deep,K.costume,62,25)
  for(const t of [.016,.088]){
    piping(b,half,.0,t,1,t,.0023,0x857659,K.leather,61,.0031)
    stitch(b,half,0,t+.018,1,t+.018,thread,87,.0039)
  }
  for(const x of [.017,.983])piping(b,half,x,.011,x,.98,.0032,oil,K.leather,36,.002)
  for(const s of [-1,1]){
    const u=.5+s*.248
    for(const dir of [-1,1])for(let j=0;j<3;j++){
      const v=.171+j*.056
      piping(b,half,u,v,u+.036*dir,v+.078,.00184,j===0?C.brass:look.light,K.costume,7,.0041)
    }
  }
  // Small brass clasp and two anchor rings for the folding sail.
  for(const s of [-1,1]){
    b.torus([s*.077,.356,-.118],.0189,.0036,C.brass,K.gold,23,[0,-s*.37,0])
    b.orb([s*.077,.357,-.119],[.009,.009,.005],C.leather,K.leather,2)
  }
}
export function satchel(b:Brush,look:Look){
  // Hand-stitched saddle leather postal bag with a clasp, two keepers and
  // a cylindrical brass tube on its lower edge. Local -Z faces the camera.
  const bag=tailor([[-.181,.106,.035],[-.171,.127,.047],[-.151,.137,.05],[-.098,.136,.048],
    [-.011,.133,.044],[.016,.123,.037],[.022,.107,.027]],
    (a,y)=>[.00153*sin(a*8+y*37.),-.009*abs(sin(a)),0])
  cloth(b,bag,0x74472d,K.leather,44,16)
  const flap:Cut=(u,v,h=0)=>{
    const x=(u-.5)*.249
    return [x,.015-.104*v+.031*u+.018*v*(u-.5)**2,-.042-.018*sin(v*2.4)+x*x*.885-h]
  }
  cloth(b,flap,0x805034,K.leather,17,13)
  piping(b,flap,0,1,1,1,.0037,seam,K.leather,19)
  stitch(b,flap,0,.936,1,.936,thread,32)
  for(const s of [-1,1]){
    const x=s*.086
    b.torus([x,.013,-.003],.0122,.0027,C.brass,K.gold,18)
    ribbonBand(b,[[x,.017,-.023],[x,-.023,-.046],[x,-.084,-.054],[x,-.141,-.05],[x,-.178,-.036],[x,-.183,.003]],.0096,oil)
    buckle(b,[x,-.111,-.054],.027,.027,C.brass,PI)
  }
  b.local([0,-.073,-.064],[0,PI,0],[1,1,1],()=>compass(b,0,0,0,.0227))
  b.pole([-.139,-.154,-.057],[.129,-.154,-.057],.0168,.0168,0xad8858,K.gold,17)
  for(const x of [-.132,-.066,.067,.106]){
    b.pole([x,-.154,-.057],[x+.011,-.154,-.057],.0191,.0191,oil,K.leather,18)
  }
}
export function thigh(b:Brush,look:Look,s:number){
  const suit=tailor([[-THIGH-.027,.038,.049,0,.005],[-THIGH-.006,.052,.059,0,.008],
    [-THIGH+.046,.054,.063,0,.007],[-.324,.058,.071],[-.212,.071,.081],
    [-.112,.078,.092,0,-.009],[-.048,.087,.099,0,-.015],[.015,.081,.082,0,-.018],[.033,.072,.058,0,-.017]],
    (a,y,t)=>[.0036*sin(103*y+4*cos(a)+sin(7*a))*(1-t)+.0017*sin(6*a),.004*sin(2*a),.0015*cos(13*a)])
  const col=male(look)?0x413c36:0x393839
  cloth(b,suit,col,K.costume,28,22)
  b.orb([0,-THIGH,.006],[.052,.053,.061],col,K.costume,4)
  for(const j of [-1,1])piping(b,suit,.25*s+.013*j,.01,.25*s+.013*j,.924,.0014,0x514942,K.costume,21)
  if(s<0&&!look.style){
    cloth(b,suit,oil,K.leather,31,4,.0,1,.384,.447,.004)
    buckle(b,[s*.066,-.306,.027],.032,.031,C.brass,s*1.07)
  }
}
export function calf(b:Brush,look:Look,s:number){
  const clothLeg=tailor([[-SHIN-.009,.044,.046,0,-.01],[-.328,.043,.049,0,-.016],
    [-.229,.051,.059,0,-.017],[-.149,.062,.069,0,-.012],[-.068,.057,.062,0,-.008],[.005,.05,.053]],
    (a,y)=>[.0039*sin(131*y+4*cos(a-.55)+sin(5*a)),0,0])
  cloth(b,clothLeg,0x3f3936,K.costume,26,20)
  const upper=tailor([[-SHIN-.011,.048,.057,0,-.005],[-.391,.051,.057,0,-.011],
    [-.358,.053,.058,0,-.013],[-.306,.051,.054,0,-.012],[-.257,.057,.058,0,-.012],
    [-.188,.066,.072,0,-.014],[-.142,.067,.074,0,-.012],[-.087,.063,.068,0,-.01],[-.055,.062,.067,0,-.008]],
    (a,y,t)=>[.0041*sin(y*166+3*cos(a)+sin(5*a))*smooth(.629,.071,t),.028*t*t*cos(a),0])
  cloth(b,upper,C.boot,K.leather,36,28)
  for(const v of [.834,.974,.181]){
    cloth(b,upper,v<.2?seam:C.leather,K.leather,34,3,0,1,v-.046,v,.0042)
    stitch(b,upper,0,v-.025,1,v-.025,thread,32,.0052)
  }
  for(const t of [.229,.891]){
    cloth(b,upper,0x473123,K.leather,32,5,0,1,t-.032,t+.032,.0056)
    buckle(b,upper(s*.196,t,.008),.031,.029,C.brass,s*1.19)
  }
  for(const j of [-1,1]){
    piping(b,upper,.473+j*.031,.082,.473+j*.031,.969,.0021,0x614536,K.leather,21,.002)
    piping(b,upper,j*.071,.254,j*.081,.794,.0022,C.leather,K.leather,19,.002)
    for(let i=0;i<9;i++){
      const t=.266+i*.053
      b.orb(upper(j*.058,t,.002),[.0036,.0037,.0029],C.brass,K.gold,1)
      b.path([upper(j*.058,t,.004),upper(0,t+.027,.0065),upper(-j*.058,t+.053,.005)],.0018,0x84674d,K.leather,5,5)
    }
  }
}
export function foot(b:Brush,look:Look,s:number){
  const form=tailor([[-.101,.052,.123,0,.045],[-.094,.054,.127,0,.045],[-.078,.054,.128,0,.045],
    [-.059,.054,.128,0,.045],[-.043,.053,.119,0,.039],[-.029,.05,.094,0,.019],
    [-.007,.049,.067,0,-.006],[.024,.048,.059,0,-.006],[.044,.048,.055,0,-.009]],
    (a,y,t)=>[.0026*cos(4*a)+.0014*sin(t*53+3*cos(a)),.006*cos(a)*cos(a)*max(0,cos(a)),0])
  cloth(b,form,C.boot,K.leather,39,19)
  const sole=tailor([[-.113,.051,.126,0,.044],[-.109,.054,.131,0,.044],[-.094,.055,.132,0,.044],[-.088,.055,.13,0,.044]],
    a=>[.001*cos(4*a),.008*cos(a)**2*max(0,cos(a)),0])
  cloth(b,sole,0x241e1b,K.leather,41,8)
  b.loft([[-.112,.051,.123,0,.044],[-.107,.052,.126,0,.044]],0x2d231e,K.leather,36)
  piping(b,sole,0,.739,1,.739,.0016,0x866347,K.leather,34)
  stitch(b,sole,0,.869,1,.869,thread,51)
  piping(b,form,-.19,.207,.192,.207,.0016,oil,K.leather,21)
  for(let i=0;i<6;i++){
    const v=.439+i*.063
    b.path([form(-.071,v,.004),form(.0,v+.037,.0048),form(.071,v,.004)],.0022,0x624634,K.leather,6,7)
  }
}
export function sleeve(b:Brush,look:Look,s:number){
  const jacket=tailor([[-UPPER-.018,.037,.039],[-UPPER-.006,.048,.045],[-.252,.047,.047],[-.198,.051,.051],
    [-.123,.053,.059],[-.067,.059,.063],[-.027,.062,.066],[.001,.061,.064],[.026,.053,.057,-s*.004],
    [.041,.038,.042,-s*.012],[.047,.022,.028,-s*.019],[.051,.001,.002,-s*.043]],
    (a,y,t)=>[(.00176*sin(8*a+6*t)+.00181*sin(y*138+5*sin(a)+cos(6*a)))*sin(PI*t),.0023*sin(a*4)*sin(PI*t),-.001])
  const shell=look.identity?look.blue:[look.blue,0x253141,0xcbb895,0x57445a,0x414639][look.style]
  cloth(b,jacket,shell,K.costume,39,35)
  if(look.style===2||look.style===3){
    for(const t of [.3,.384]){
      cloth(b,jacket,look.style===2?0xb4a286:0x3d2b3d,K.costume,41,6,0,1,t-.048,t,.0036)
      piping(b,jacket,.0,t,1,t,.00196,thread,K.costume,32,.0041)
    }
  }
  b.orb([0,-UPPER,-.005],[.045,.052,.048],tone(look.blue,.884),K.costume,4)
  for(const x of [.427,.465])piping(b,jacket,x*s,.031,x*s,.828,.00148,tone(look.blue,.777),K.costume,23)
  if(look.style===0||look.style===1){
    cloth(b,jacket,oil,K.leather,28,4,.0,1,.412,.468,.005)
    piping(b,jacket,0,.452,1,.452,.00157,thread,K.costume,28,.006)
    b.orb(jacket(.246*s,.442,.008),[.0037,.0064,.0064],C.brass,K.gold,1)
    const patch:Cut=(x,y,h=0)=>jacket(s*(.19+.12*x),.472+.147*y,h+.0026)
    cloth(b,patch,tone(C.leather,.894),K.leather,12,11)
    for(let i=0;i<3;i++)piping(b,patch,.16,.14+i*.227,.84,.283+i*.227,.00161,C.brass,K.costume,8)
  }
}
export function glove(b:Brush,look:Look,s:number){
  const wrist=tailor([[-LOWER-.016,.029,.035,0,.003],[-.205,.033,.038,0,.002],[-.137,.039,.043],
    [-.073,.048,.049],[-.038,.048,.048],[-.013,.047,.045],[.006,.042,.039]],
    (a,y)=>[.0029*sin(107*y+3*sin(2*a)+cos(a*6)),0,0])
  cloth(b,wrist,look.identity?look.blue:[look.blue,0x2d343b,0xcbb895,0x57445a,0x414639][look.style],K.costume,28,21)
  const gauntlet=tailor([[-.254,.031,.037],[-.237,.036,.04],[-.189,.039,.043],[-.129,.044,.048],
    [-.095,.051,.053],[-.079,.051,.053]],
    (a,y,t)=>[.0014*cos(a*8+sin(24*y)),.012*sin(a)*s*t,0])
  cloth(b,gauntlet,[0x523625,0x322824,0x88765a,0xa3998d,0x393631][look.style],look.style===3||look.style===2?K.costume:K.leather,29,17)
  for(const t of [.183,.843]){
    cloth(b,gauntlet,oil,K.leather,28,4,0,1,t-.049,t+.049,.003)
    piping(b,gauntlet,0,t,1,t,.0018,C.saddle,K.leather,30,.004)
    buckle(b,gauntlet(s*.224,t,.006),.023,.021,C.brass,s*1.26)
  }
  for(const x of [.132,.358])stitch(b,gauntlet,s*x,.16,s*x,.946,thread,19,.0011)
  const hand=tailor([[-.349,.012,.029],[-.336,.018,.039],[-.314,.021,.041],[-.298,.022,.038],[-.267,.021,.031],[-.248,.025,.029],[-.231,.026,.031]])
  const bare=look.style>0,handMat=bare?K.face:K.leather,pigment=bare?look.skin:C.boot
  cloth(b,hand,pigment,handMat,27,17)
  const lengths=[.061,.078,.083,.074]
  for(let j=0;j<4;j++){
    const x=-.002*s,z=-.029+.019*j,len=lengths[j]
    const p:P[]=[[x,-.325,z],[.0,-.346,z],[s*-.005,-.334-len*.583,z+.003],
      [-s*.017,-.332-len*.883,z+.005],[-s*.024,-.331-len,z+.006]]
    lock(b,p,[.0096,.0094,.0091,.0081,.0073],.906,pigment,handMat,11,9)
    b.orb(p[4],[.0079,.008,.0075],pigment,handMat,2)
    if(!bare)b.path([[s*.016,-.294,z*.718],[s*.02,-.309,z*.846],[s*.014,-.337,z]],.00105,C.saddle,K.leather,4,7)
  }
  lock(b,[[-s*.005,-.282,.02],[-s*.016,-.303,.035],[-s*.026,-.333,.044],[-s*.034,-.349,.04]],
    [.019,.016,.012,.01],.882,pigment,handMat,12,10)
  b.orb([-s*.034,-.349,.04],[.01,.01,.01],pigment,handMat,2)
}
export function pony(b:Brush,look:Look){
  b.orb([0,0,0],[.028,.03,.031],look.shadow,K.hair,3)
  for(let j=0;j<144;j++){
    const theta=TAU*j/3.1415927,r=.019*Math.sqrt(j/144)
    const thick=j<12
    const len=.345+.041*cos(j*1.97)
    const knots:P[]=[]
    for(let i=0;i<=8;i++){
      const t=i/8,angle=theta+4.9*t
      const radius=r*(.71+.62*sin(t*PI))+(thick?.00447:.0067)
      knots.push([radius*cos(angle)+.028*sin(7.2*t)*t,-len*t,
        -.014-.073*t-.022*sin(t*PI)+radius*sin(angle)])
    }
    const col=tint(look.shadow,j%6?look.hair:look.highlight,.671+.29*cos(j*.916))
    if(thick)lock(b,knots,[.008,.013,.012,.009,.007,.0003],.838,col,K.hair,21,8)
    else ribbon(b,knots,j%4?.00594:.01187,col,18,false,theta)
  }
  b.loft([[-.039,.027,.027,0,-.023],[-.014,.029,.031,0,-.018]],C.leather,K.leather,26)
  for(const y of [-.039,-.016])b.torus([0,y,-.019],.029,.0019,C.sun,K.gold,30,flat)
  b.orb([0,-.026,-.049],[.0068,.0094,.0039],C.brass,K.gold,3)
}
export function tails(b:Brush,look:Look){
  // Carry the silk over the back of the mantle. The knot covers both
  // gathers as they swing around the collar attachment.
  b.orb([.006,.008,.022],[.048,.033,.046],tone(look.scarf,.843),K.costume,4,[.11,.29,-.17])
  for(let i=0;i<4;i++)b.path([[-.035,.022,.029],[-.017,.03-i*.008,-.006],
    [.009,.022-i*.012,-.023],[.028,-.007-i*.008,-.017],[.046,-.013,.017]],.0057,tone(look.scarf,.838+i*.086),K.costume,7,14)
  b.torus([-.022,-.014,-.017],.012,.0028,C.brass,K.gold,23,[0,.413,0])
  b.orb([-.022,-.014,-.017],[.0086,.0086,.0064],0x258c96,K.crystal,2)
  // Woven scarf with an irregular stitched hem.
  for(const s of [-1,1]){
    const clothEnd:Cut=(u,v,h=0)=>{
      const a=u*2-1,w=(.034+.011*sin(3.54*v))*(s<0?1:.822)
      const x=.016*s+.044*s*sin(v*3.36)-.123*v+.014*sin(4.33*v)+a*w*(.574+.426*smooth(0,.148,v))
      const y=-v*(s<0?.628:.414)+.026*v**9*a-.008*sin(a*8+v*5)
      const ripple=.017*sin(v*8.311+.6)+.011*sin(u*8.1+v*7.13)
        const z=-.052*v-.063*sin(v*PI*.719)-.085*v*v-.016+smooth(.0,.203,v)*ripple-.009*s-h
      return [x,y,z]
    }
    cloth(b,clothEnd,look.scarf,K.costume,12,37)
    for(const t of [.823,.897,.927,.958])cloth(b,clothEnd,0xb59364,K.costume,9,3,0,1,t,t+.011,.001)
    for(const x of [.024,.974])stitch(b,clothEnd,x,0,x,.987,thread,53)
    for(let j=0;j<15;j++){
      const p=clothEnd(j/14,1)
      b.pole(p,[p[0]-.009,p[1]-.014-.012*cos(j*.993)**2,p[2]-.009],.00129,.00067,look.scarf,K.costume,4)
    }
  }
}
