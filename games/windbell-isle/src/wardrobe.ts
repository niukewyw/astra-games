// The four residents work in different trades. Their upper garments share
// the armature but each drape, outer shell and set of fastenings is cut anew.
import {Brush,K,Ring} from './brush'
import {P,TAU,clamp,sin,cos,abs,min,max,rng,tone,tint,lerp,smooth} from './lib'
import {Cut,cloth,piping,tailor,ribbonBand,buckle,stitch} from './tailor'
import {Look,lock,diamond} from './portrait'
import {copperBell} from './kit'
const pi=Math.PI, brass=0xb5884e, pewter=0x969186,thread=0xbca783
const fine=0xdbc493,cord=0x472e23, navy=0x253141, ash=0x4c4640, mail=0x4e6261
const circle:P=[pi*.5,0,0]

export function neck(b:Brush,look:Look){
  const man=look.style===1||look.style===4
  const base=tailor([[.34,.139,.076],[.377,.106,.067],[.401,.082,.059],[.427,.062,.053,0,-.002],
    [.453,.052,.046,0,-.005],[.471,.045,.043,0,-.006],[.502,.044,.045,0,-.002],[.524,.046,.048,0,.003],
    [.544,.049,.046,0,.001],[.58,.052,.051,0,-.009]],(a,y,t)=>{
      const muscle=.0036*Math.exp(-((abs(sin(a))-.462-.41*t)**2)*56.)-.0021*cos(a*4)+.0007*cos(a*7)
      return [muscle*sin(pi*t)+(man?.0065:.0),.0081*max(0,cos(a))**4*smooth(.454,.492,y),.0095*t]
    })
  cloth(b,base,tone(look.skin,.954),K.face,44,29)
}
// A curved collar and shoulder cape meets the sleeve heads, avoiding a
// disconnected cylinder over each arm joint in the close dialogue camera.
export function fichuHem(a:number){
  const slope=.151*sin(2*a+.519)+.11*sin(3*a)
  return .545-.285*max(0,cos(a+.289))**4+.183*sin(a)**2+slope*.36
}
export function yoke(b:Brush,look:Look,length:number,c:number,edge:number,pattern=0){
  const id=look.style,male=id===1||id===4
  const w=male?.275:id===0?.247:.245
  // Drape over the clavicle and the humeral head. The three radii contract
  // at different rates, to turn a neckline into gently pitched shoulders.
  const cut:Cut=(u,v,lift=0)=>{
    const a=u*TAU,s=sin(a),q=cos(a),t=1-v
    const front=max(q,0),back=max(0,-q)
    const hem=id===0?.019*sin(a-.4)+.016*cos(3*a+.58)+.024*max(0,cos(a-1.41))**6:0
    const drop=length*(.969+.102*sin(2*a+.626)+.261*q*q+.32*back)+hem
    const gathers=id===0?.0031*sin(a*27.+sin(4*a)+2.61*t)+.0026*sin(a*14.-5.391*t)+.0034*cos(a*6+11*t):0
    const folds=t*(gathers+.0086*sin(10*a-1.4*t)+.0043*sin(18*a+t*1.92)+.0022*sin(t*17.+6*a))
    const first=.924*t+(1-t)*(.517+.46*q*q)
    const horizontal=1-(1-t)**(1.971+.519*q*q)
    const r=(male?.072:.067)+(w-(male?.072:.067))*horizontal+folds
    const chestFront=male?.174:.159,backDepth=male?.168:.151
    const d=.062+((q>0?chestFront:backDepth)-.062)*horizontal+.009*t+folds*.967
    const x=(r+lift)*s
    const slope=(.034*s*s+.054*q*q)*t+.017*s*s*(t**3)
    const y=.449+.004*s*s-slope-drop*(.234*t+.766*t**(2.184-.746*q*q))
      -.0173*front**10*t-.006*front+.004*cos(6*a)*t+lift*first
    const z=(d+lift)*q-.005+.008*t+.009*front*t
    return [x,y,z]
  }
  // The upper part is tucked into the folded silk. Stop past its hem
  // and turn the seam under. Otherwise the high ridges can show through.
  const outer:Cut=id!==0?cut:(u,v,h=0)=>{
    const end=Math.min(.935,fichuHem(TAU*u)+.134)
    return cut(u,v*end,h-.008*smooth(.91,1,v))
  }
  cloth(b,outer,c,K.costume,113,36)
  const lining:Cut=(u,v)=>{
    const [x,y,z]=cut(u,0)
    return [x*(1-.108*v),y-.002*sin(v*pi)+v*.018,z*(1.-.113*v)]
  }
  cloth(b,lining,tone(edge,.576),K.costume,93,4)
  cloth(b,cut,edge,K.costume,87,6,0,1,.01,.106,.0019)
  for(const t of [.013,.103]){
    piping(b,cut,0,t,1,t,.00168,tone(edge,.74),K.leather,96,.0024)
    stitch(b,cut,0,t+.014,1,t+.014,thread,146,.0031)
  }
  if(pattern){
    for(let i=0;i<54;i++){
      const x=(i+.56)/54
      for(const s of [-1,1]){
        piping(b,cut,x,.032,x+s*.00843,.079,.00143,pattern===1?brass:thread,K.costume,4,.0036)
      }
    }
  }
  // Armscye seam under the cape, with a gently eased curve over the shoulder.
  for(const side of [-1,1])piping(b,cut,.25*side,.03,.25*side,id===0?.683:.926,.0021,tone(c,.743),K.costume,25,.0013)
  return cut
}
function keyring(b:Brush,p:P,n:number){
  const [x,y,z]=p
  for(let i=0;i<n;i++){
    const a=(i-(n-1)*.5)*.383
    const r=i%2?.762:1.
    b.local([x,y,z+.002*i],[.127,0,a],[r,r,r],()=>{
      b.torus([0,-.011,0],.011,.0021,brass,K.gold,18)
      b.pole([0,-.023,0],[0,-.077,0],.0034,.0024,brass,K.gold,9)
      b.torus([0,-.029,0],.0032,.0016,pewter,K.metal,11,circle)
      for(let h=0;h<3;h++)b.box([.006,-.073+h*.005,.001],[.009+h*.002,.003,.004],brass,K.gold)
    })
  }
}
export function residentCoat(b:Brush,look:Look){
  const id=look.style,male=id===1||id===4
  neck(b,look)
  const blouse=id===2?0xcbb895:id===3?0x6a5963:id===4?0x454c3d:navy
  const pieces:Ring[]=[[-.07,.153,.103,0,-.012],[-.021,.172,.123,0,-.011],[.042,.16,.116],
    [.081,.14,.101],[.114,.134,.096],[.151,.133,.096],[.179,.142,.101],[.231,.151,.113,0,.013],
    [.278,.159,.121,0,.015],[.312,.16,.11,0,.013],[.354,.168,.099],[.382,.16,.081],
    [.4,.143,.068],[.419,.083,.049],[.434,.056,.05]]
  if(male)for(const row of pieces){
    row[1]+=.021+.012*smooth(.112,.243,row[0])
    row[2]+=.012+.004*smooth(.11,.316,row[0])
    if(row[0]>.228)row[4]=-.002
  }
  const coat=tailor(pieces,(a,y,t)=>{
    const sides=sin(a),bulk=id===2||id===4
    const broad=t*t+.064
    const pucker=sin(14*a+3.616*t)+.38*sin(26*a-5.913*t)
    const seam=sin(y*78+4*sin(3*a)+.378*cos(13*a))+.639*cos(143*y+6*a)
    const lift=bulk?.00271:.00142
    const shoulder=id<=2?Math.exp(-(((y-.371)/.054)**2))*sides**8:0
    return [pucker*lift+lift*seam*(1.-.65*broad)+(bulk?.007:0)+.029*shoulder,
      -.0034*cos(a*5)*broad-.0068*shoulder,.0023*sin(3*a)]
  })
  cloth(b,coat,blouse,K.costume,58,44,0,1,id===2?.229:.102,1)
  for(const s of [-1,1]){
    piping(b,coat,s*.167,.227,s*.216,.789,.00258,tone(blouse,.681),K.costume,33,.0014)
    piping(b,coat,.5+s*.114,.039,.5+s*.108,.863,.00217,tone(blouse,.78),K.costume,36,.0018)
  }
  const linen=id===2?0xe4dac1:id===4?0xaaa08a:0xcfc09e
  const inset:Cut=(u,v,h=0)=>coat((u-.5)*(.017+.187*v),.497+.462*v,h+.0045+.0025*sin(56*u))
  cloth(b,inset,linen,K.costume,25,19)
  piping(b,inset,.517,.078,.517,.962,.0029,thread,K.costume,22,.001)
  const collar=tailor([[.341,.112,.095],[.38,.106,.086],[.415,.074,.065],[.441,.064,.063],[.457,.062,.058]],
    (a,y,t)=>[.0024*cos(7*a+t)+(male?.007:0),.0039*sin(2*a)+.008*t-.016*max(0,cos(a)),.007*(1-t)*cos(a)])
  cloth(b,collar,id===4?0x573b23:linen,K.costume,48,16)
  piping(b,collar,0,.971,1,.971,.002,thread,K.costume,46,.0019)
  const beltColor=id===4?0x68472f:id===3?0x50312d:0x502c1d
  const waist:Cut=(u,v,h=0)=>coat(u,.196+.087*v,(id===2?.024:.009)+h)
  cloth(b,waist,beltColor,K.leather,56,8)
  for(const v of [.057,.929]){
    piping(b,waist,0,v,1,v,.0021,cord,K.leather,55,.0019)
    stitch(b,waist,0,v,1,v,thread,71,.0036)
  }
  buckle(b,waist(0,.469,.004),.072,.04,brass)
  if(id===1){
    // Peacoat, lapels and two rows of moulded brass buttons.
    for(const s of [-1,1]){
      const lapel:Cut=(u,v,h=0)=>{
        const w=.039+.092*v+.036*sin(3.14*v)
        const edge=.002+.018*v+.099*v*v
        return coat(s*(edge+w*u),.41+.503*v+.018*cos(3.14*u),.007+.013*sin(2.87*u)+h)
      }
      cloth(b,lapel,0x394556,K.costume,22,38)
      piping(b,lapel,.038,.02,.038,.969,.0032,0x171d24,K.leather,41,.0024)
      stitch(b,lapel,.881,.046,.881,.941,thread,43,.0023)
      for(let i=0;i<5;i++){
        const p=coat(s*(.064+.0089*i),.317+.064*i,.021)
        b.orb(p,[.0091,.0091,.0041],brass,K.gold,3)
        b.torus([p[0],p[1],p[2]+.002],.0082,.0013,0xe2bd75,K.gold,20)
      }
    }
    const scarf=tailor([[.353,.106,.089],[.404,.097,.093],[.432,.088,.078],[.444,.083,.071]],(a,y,t)=>[.005*cos(17*t+3*a),.008*cos(2*a)-.027*max(0,cos(a))**6,.019-.005*t])
    cloth(b,scarf,0x803e2a,K.costume,43,25)
    b.orb([.004,.354,.104],[.026,.025,.024],0x783222,K.costume,4,[.371,.209,.194])
    ribbonBand(b,[[.007,.352,.117],[-.015,.309,.141],[-.009,.275,.152],[-.026,.221,.142]],.0198,0x733626,K.costume)
  }else if(id===4){
    // Padded mantle held by two fasteners and the bellkeeper's key.
    yoke(b,look,.14,0x425043,0x664325,1)
    for(const s of [-1,1]){
      b.orb([s*.085,.327,.162],[.0145,.0145,.0097],brass,K.gold,3)
      b.torus([s*.085,.327,.169],.011,.00176,fine,K.gold,21,[0,.36*s,0])
      for(let j=0;j<3;j++)b.orb(coat(s*.017,.322+.052*j,.013),[.0045,.005,.004],brass,K.gold,2)
    }
    const cable:P[]=[[-.085,.327,.173],[-.051,.276,.201],[.002,.25,.212],[.05,.278,.203],[.085,.327,.17]]
    b.path(cable,.0027,brass,K.gold,7,29)
    b.torus([0,.226,.214],.025,.0027,brass,K.gold,32)
    copperBell(b,0,.223,.215,.032)
    keyring(b,[.114,.012,.129],3)
  }else if(id===2){
    const apron:Cut=(u,v,h=0)=>coat((u-.5)*(.412-v*.171),.203+v*.523,.014+h+.003*cos(u*32+v))
    cloth(b,apron,0x91604a,K.costume,43,32)
    for(const s of [-1,1]){
      ribbonBand(b,[[s*.119,.324,.116],[s*.141,.374,.073],[s*.126,.412,.011],[s*.139,.362,-.066],[s*.082,.198,-.121],[s*.04,.053,-.125]],.016,0x624031,K.leather)
      b.torus([s*.118,.322,.122],.016,.002,brass,K.gold,20,[0,.317*s,0])
      stitch(b,apron,s>0?.973:.026,.026,s>0?.973:.026,.989,thread,41,.0023)
    }
    const pocket:Cut=(u,v,h=0)=>apron(.203+.548*u,.218+.254*v,.0037+.006*sin(pi*u)*v+h)
    cloth(b,pocket,0x7a4737,K.leather,21,13)
    piping(b,pocket,0,.946,1,.946,.0028,0xb6835b,K.leather,19)
    stitch(b,pocket,.013,.109,.987,.109,thread,16)
  }else{
    // Pleated ruff, bib and reading chain.
    yoke(b,look,.068,0x383041,0x7a6150,2)
    const lace=tailor([[.411,.13,.108],[.43,.11,.097],[.446,.096,.089],[.472,.079,.074]],
      (a,y,t)=>[.002+sin(38*a-t*4.)*.0044,.003*cos(38*a)-.017*max(0,cos(a)),.009*cos(a)])
    cloth(b,lace,0xc4b6a6,K.costume,187,14)
    piping(b,lace,0,.96,1,.96,.00159,0xb29b7f,K.costume,117)
    b.path([[-.089,.323,.142],[-.036,.266,.151],[0,.244,.153],[.048,.271,.154],[.089,.323,.142]],.00187,brass,K.gold,7,24)
    b.torus([0,.231,.155],.016,.0025,brass,K.gold,28)
    diamond(b,0,.229,.159,.0087,.017,.005,0x499fa7,K.crystal)
    for(let j=0;j<4;j++)b.orb(coat(0,.29+j*.05,.016),[.005,.006,.004],pewter,K.metal,1)
  }
}


export function lower(b:Brush,look:Look){
  const id=look.style,male=id===4||id===1
  const color=look.identity?tone(look.blue,.764):id===4?0x384534:id===3?0x443945:id===2?0x5c5444:navy
  const radius=male?.192:.181
  const length=id===1?.31:id===4?.705:id===2?.657:.771
  const robe:Cut=(u,v,h=0)=>{
    const t=1-v,a=u*TAU,front=max(.0,cos(a))
    const fold=sin(a*(male?14:19)+t)+.449*cos(a*23+t*1.68)
    const pleat=(.006+.012*t)*fold
    const spread=id===1?.047:id===4?.106:.139
    const y=.05-t*length+.013*t*t*sin(6.*a)+.021*t**6*cos(3.*a)+(id===1?.063*front*front*t:0)
    const w=radius+t*spread+pleat+.01*sin(t*pi)+h
    const z=(male?.149:.135)+t*spread+pleat+.015*sin(t*pi)+h
    return [w*sin(a),y,z*cos(a)-.012-.021*t]
  }
  cloth(b,robe,color,K.costume,look.identity?62:92,look.identity?25:34)
  const fold:Cut=(u,v,h=0)=>{
    const p=robe(u,1,h)
    return [p[0]*(1-.162*v),p[1]+.062*v,p[2]*(1.-.114*v)]
  }
  cloth(b,fold,id===2?0x744636:color,K.costume,67,6)
  if(id===2||look.identity&&[5,7,13].includes(look.identity)){
    cloth(b,robe,look.identity?look.light:0x90624b,K.costume,53,27,-.173,.173,.071,.998,.0064)
    for(const s of [-1,1])stitch(b,robe,.166*s,.076,.166*s,.987,thread,77,.0084)
  }
  if(id===4){
    cloth(b,robe,0x544229,K.costume,14,34,-.041,.041,.011,.999,.0032)
    for(const s of [-1,1])piping(b,robe,s*.032,.051,s*.032,.997,.00167,thread,K.costume,36,.006)
  }
  for(const t of [.021,.063])piping(b,robe,0,t,1,t,.0029,t===.021?tone(color,.68):thread,K.costume,94,.0018)
}

export function coiffureAccents(b:Brush,look:Look){
  const id=look.style
  if(id===1){
    const cap=tailor([[.033,.084,.089,0,-.008],[.046,.089,.094,0,-.008],[.064,.092,.096,0,-.006],
      [.076,.108,.117,0,.003],[.088,.112,.124,0,.005],[.108,.11,.115,0,.01],[.126,.092,.091,.002,.013],
      [.135,.074,.069,.004,.014],[.136,.021,.019,.004,.013],[.135,.003,.003,.004,.011]],
      (a,y,v)=>[.0027*sin(a*14+v)*sin(pi*v),.0092*cos(a)-.012*sin(a+.27)*v-.004*sin(a*2+.343),.0017*sin(a*7)])
    cloth(b,cap,0x343637,K.costume,81,27)
    cloth(b,cap,0x281d1c,K.leather,62,11,0,1,.01,.301,.0038)
    for(const k of [.024,.314,.631])piping(b,cap,0,k,1,k,.0028,k===.631?0x242223:0x48312b,K.leather,76,.0043)
    const peak:Cut=(u,v,h=0)=>{
      const t=(u-.5)*2.646,l=.057*cos(t*1.156)+.005
      return [(.089+.01*v)*sin(t),.039+.006*cos(t)-.011*v+.005*cos(t*2)-.003*sin(t)+h,cos(t)*(.083+l*v)]
    }
    cloth(b,peak,0x32241e,K.leather,38,13)
    piping(b,peak,.0,.983,1,.983,.0039,0x241d19,K.leather,48,.0007)
    stitch(b,peak,.011,.915,.986,.915,0x7e6342,47)
    b.path([cap(-.177,.19,.005),[-.065,.056,.068],[.001,.054,.095],[.063,.059,.071],cap(.177,.195,.005)],.0026,brass,K.gold,7,41)
    for(const s of [-1,1])b.orb(cap(s*.172,.19,.006),[.006,.006,.006],brass,K.gold,2)
    b.torus([.0,.09,.135],.0141,.0023,oldGold,K.gold,27)
    for(const s of [-1,1]){
      b.path([[0,.082,.138],[s*.009,.09,.138],[s*.011,.097,.138]],.00148,oldGold,K.gold,6,7,.0006)
    }
    b.pole([0,.083,.138],[0,.099,.138],.0011,.0014,oldGold,K.gold)
  }else if(id===2){
    const band=tailor([[.016,.083,.092,0,-.012],[.028,.088,.099,0,-.011],[.052,.092,.104,0,-.011],
      [.073,.091,.106,0,-.011],[.093,.081,.093,0,-.013],[.117,.066,.079,0,-.009],
      [.131,.041,.048,0,.0],[.139,.001,.001]],(a,y,t)=>{
        const v=max(0,cos(a))
        return [.0021*sin(t*25+3*sin(a*2.17))+.00184*cos(a*17),.049*v*v*(1-t)**1.37+.0032*sin(a*4),-.009*t]
      })
    cloth(b,band,0x734238,K.costume,71,39)
    cloth(b,band,0x935644,K.costume,71,8,0,1,.008,.206,.0018)
    for(const t of [.049,.171]){
      piping(b,band,0,t,1,t,.002,0xd4a773,K.costume,87,.0019)
      stitch(b,band,0,t+.031,1,t+.031,thread,82,.0029)
    }
    const bow=band(-.254,.422,.007)
    for(const s of [-1,1])b.orb([bow[0]-.006,bow[1],bow[2]+s*.017],[.013,.012,.017],0xa45745,K.costume,5,[s*.14,.01,.1])
    b.orb(bow,[.019,.011,.01],0xbe8063,K.costume,5)
    b.orb([bow[0]-.017,bow[1],bow[2]],[.007,.006,.006],brass,K.gold,2)
  }else if(id===3){
    // Reading spectacles with a curved bridge, nose pads and wire temples.
    for(const s of [-1,1]){
      const x=.0316*s,y=.0165,z=.0807
      b.torus([x,y,z],.0223,.00108,0xb9945f,K.gold,38,[.054,.199*s,0],[1.09,.849,1])
      b.path([[s*.054,.019,.079],[s*.061,.019,.071],[s*.071,.017,.033],[s*.075,.012,.009],[s*.077,.0,-.006]],.00121,oldGold,K.gold,7,17)
      b.orb([s*.055,.019,.079],[.002,.003,.002],0xdda44f,K.gold,2)
      b.orb([s*.009,.009,.081],[.0031,.0049,.0022],0xe4cfad,K.gold,1)
    }
    b.path([[-.011,.021,.086],[-.004,.024,.09],[.004,.024,.09],[.011,.021,.086]],.00131,oldGold,K.gold,8,13)
    b.pole([-.063,.041,-.088],[.066,.048,-.103],.0036,.0019,oldGold,K.gold,13)
    b.orb([-.066,.042,-.087],[.007,.008,.007],0x507475,K.gold,2)
  }else if(id===4){
    // A narrow hammered headband and the keeper's lapis seal.
    const band:Cut=(u,v,h=0)=>{
      const a=u*TAU,d=.0863+h+.0011*sin(9*a)
      return [sin(a)*d,.042+.014*v+.017*cos(a)-.009*sin(a*2),-.009+(.0932+h)*cos(a)]
    }
    cloth(b,band,0x664529,K.leather,71,7)
    for(const y of [.051,.944])piping(b,band,0,y,1,y,.00156,0xb88941,K.gold,72,.001)
    for(let j=0;j<23;j++){
      const a=j/23
      b.orb(band(a,.479,.002),[.0022,.0022,.0022],oldGold,K.gold,1)
    }
    diamond(b,0,.065,.085,.0109,.0157,.0036,brass)
    diamond(b,0,.065,.089,.0063,.0099,.0028,0x416566)
  }else{
    const fastener:P=[.065,.027,.036]
    b.local(fastener,[.274,1.193,.62],[1,1,1],()=>{
      b.path([[-.025,0,.001],[.0,.008,.007],[.031,.009,.004]],.0018,brass,K.gold,8,13)
      for(let i=0;i<4;i++){
        const x=-.015+i*.009
        b.orb([x,.003+.003*i,.006],[.004,.0032,.0038],i===1?0x61aaab:0xcd9e5a,K.gold,2)
      }
    })
  }
}
const oldGold=0xaa8755
