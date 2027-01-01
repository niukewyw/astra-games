import * as THREE from 'three'
import {Brush,K} from './brush'
import {V,TAU,P,rng,sin,cos,abs,damp,lerp,min,max,clamp,smooth,normAngle} from './lib'
import {head,Look,LOOKS} from './portrait'
import type {Lids} from './anatomy'
import * as clothes from './clothes'
import {THIGH,SHIN,UPPER,LOWER,HEAD,SHOULDER,HIP} from './clothes'
import {wing} from './wing'
import {Signal} from './signal'
import {tunic,headwear} from './workwear'
import {residentCoat,lower,coiffureAccents} from './wardrobe'
import type {Light} from './light'
import type {City} from './island'

export type Motion='ground'|'air'|'climb'|'glide'|'sit'|'wave'|'swim'
export type Pose={state:Motion;speed:number;vertical:number;bank:number;step?:number;land?:number;gesture?:number;city?:City;wet?:number;wind?:number;look?:number;speech?:number;deflection?:[number,number]}
const PI=Math.PI
const sharedShoes=new WeakMap<THREE.Material,Map<string,THREE.BufferGeometry>>()
type Limb={sign:number;thigh:THREE.Group;shin:THREE.Group;foot:THREE.Group;arm:THREE.Group;hand:THREE.Group;wing:THREE.Group}
function node(parent:THREE.Object3D,x=0,y=0,z=0){
  const g=new THREE.Group()
  parent.add(g)
  g.position.set(x,y,z)
  return g
}
export class Actor{
  root=new THREE.Group()
  hips=node(this.root,0,HIP,0)
  spine=node(this.hips)
  head=node(this.spine,0,HEAD,0)
  pack=node(this.hips,-.122,.028,-.158)
  scarf=node(this.spine,-.064,.404,-.164)
  pony=node(this.head,0,.029,-.102)
  mantle=node(this.spine)
  sail=node(this.hips,0,.369,-.187)
  lamp?:Signal
  feet:Limb[]=[]
  hem:THREE.BufferAttribute
  template:Float32Array
  phase=0
  cycle=0
  stride=0
  running=0
  air=0
  glide=0
  climb=0
  bank=0
  sit=0
  swim=0
  feetOffset=[0,0]
  feetSlope=[0,0]
  waving=0
  wavingHand=0
  height=1.681
  lids!:Lids
  private wings:THREE.BufferGeometry[][]=[]
  private ornaments:THREE.Mesh[]=[]
  private wingID=-1
  private scarfSway=0
  private scarfSpeed=0
  private scarfLift=.134
  private scarfRate=0
  portrait:THREE.BufferAttribute
  closed=0
  speaking=0
  constructor(parent:THREE.Object3D,light:Light,index=0,outfit?:Look,scale?:number){
    const look=outfit||LOOKS[index%LOOKS.length]
    const extra=!!look.identity
    if(!sharedShoes.has(light.mat))sharedShoes.set(light.mat,new Map())
    const common=sharedShoes.get(light.mat)!
    this.root.name=extra?'Neighbour '+look.identity:index?'Islander '+index:'洛羽'
    parent.add(this.root)
    if(index>0){
      const h=scale??[1,1.092,1.016,.981,1.115][index%5]
      this.root.scale.set(h,h,h)
      this.height*=h
    }
    const part=(parent:THREE.Object3D,label:string,fn:(b:Brush,look:Look,s:number)=>void,s=1)=>{
      const reusable=index>0&&['Leg','Boot','Sole'].includes(label)
      const key=label+'/'+s+'/'+index
      let geo=reusable?common.get(key):undefined
      if(!geo){
        const b=new Brush(label)
        fn(b,look,s)
        geo=b.geometry()
        if(reusable)common.set(key,geo)
      }
      const mesh=new THREE.Mesh(geo,light.mat)
      mesh.name=label;mesh.castShadow=false
      parent.add(mesh)
      mesh.layers.set(1);mesh.layers.enable(2)
      return mesh
    }
    const face=part(this.head,'Portrait',(b,look)=>{this.lids=head(b,look);if(extra)headwear(b,look);else coiffureAccents(b,look)})
    this.portrait=face.geometry.getAttribute('position') as THREE.BufferAttribute
    this.portrait.setUsage(THREE.DynamicDrawUsage)
    part(this.spine,index?'Outerwear':'Courier coat',extra?tunic:index?residentCoat:clothes.coat)
    const fabric=part(this.hips,'Pleated skirt',index?lower:clothes.dress)
    this.hem=fabric.geometry.getAttribute('position') as THREE.BufferAttribute
    this.template=new Float32Array(this.hem.array)
    this.hem.setUsage(THREE.DynamicDrawUsage)
    if(!index){
      part(this.mantle,'Mantle',clothes.mantle)
      part(this.scarf,'Messenger ribbons',clothes.tails)
    }
    if(!index)part(this.pony,'Ponytail',clothes.pony)
    if(!index){
      part(this.pack,'Letter case',clothes.satchel)
      this.lamp=new Signal(this.pack,light.mat)
    }
    for(const s of [-1,1]){
      const thigh=node(this.hips,s*.089,0)
      const shin=node(thigh,0,-THIGH)
      const foot=node(shin,0,-SHIN)
      const arm=node(this.spine,s*(index===1||index===4?.177:.156),SHOULDER-.015)
      const hand=node(arm,0,-UPPER)
      const w=node(this.sail)
      part(thigh,'Leg',clothes.thigh,s)
      part(shin,'Boot',clothes.calf,s)
      part(foot,'Sole',clothes.foot,s)
      part(arm,'Sleeve',clothes.sleeve,s)
      part(hand,'Glove',clothes.glove,s)
      if(!index){
        const mesh=part(w,'Feather assembly',(b)=>wing(b,0,s),s)
        this.ornaments.push(mesh)
      }
      this.feet.push({sign:s,thigh,shin,foot,arm,hand,wing:w})
    }
    if(!index){
      this.wings[0]=this.ornaments.map(m=>m.geometry)
      this.wingID=0
    }
    this.sail.visible=false
    if(index!==0)this.phase=(look.identity||index)*1.438
    this.pose(0,0,{state:'ground',speed:0,vertical:0,bank:0})
  }
  wing(id:number){
    if(this.wingID===id)return
    if(!this.wings[id])this.wings[id]=[-1,1].map(s=>{
      const b=new Brush('Articulated vanes')
      wing(b,id,s)
      return b.geometry()
    })
    this.wingID=id
    this.ornaments.forEach((m,j)=>m.geometry=this.wings[id][j])
  }
  pose(dt:number,t:number,p:Pose){
    const blink=(t+this.phase)%(4.387+.08*this.phase)
    const close=smooth(4.037,4.12,blink)*(1-smooth(4.152,4.278,blink))
    this.portrait.clearUpdateRanges()
    if(close!==this.closed){
      const {open,shut,start}=this.lids
      const data=this.portrait.array
      for(let i=0;i<open.length;i++)data[i+start]=lerp(open[i],shut[i],close)
      this.portrait.addUpdateRange(start,open.length)
      this.portrait.needsUpdate=true
      this.closed=close
    }
    const opening=p.speech||0
    if(opening!==this.speaking){
      this.speaking=damp(this.speaking,opening,32,dt)
      if(this.speaking<.0005)this.speaking=0
      const {jaw,jawEnd}=this.lids,buffer=this.portrait.array
      for(let i=0;i<jaw.length;i+=7){
        const k=jaw[i]
        for(let j=0;j<3;j++)buffer[k+j]=jaw[i+j+1]+jaw[i+j+4]*this.speaking
      }
      this.portrait.addUpdateRange(0,jawEnd)
      this.portrait.needsUpdate=true
    }
    const idle=t*2.195+this.phase
    const {speed,vertical:vy,state}=p
    const air=state==='air',climb=state==='climb',glide=state==='glide',stand=state==='ground'
    this.stride=damp(this.stride,stand?smooth(.045,2.61,speed):0,15,dt)
    this.running=damp(this.running,stand?smooth(2.387,7.744,speed):0,12,dt)
    this.air=damp(this.air,air?1:0,17,dt)
    this.climb=damp(this.climb,climb?1:0,19,dt)
    this.glide=damp(this.glide,glide?1:0,14,dt)
    this.bank=damp(this.bank,p.bank,glide?14.11:7.8,dt)
    this.swim=damp(this.swim,state==='swim'?1:0,9,dt)
    this.sit=damp(this.sit,state==='sit'?1:0,9.4,dt)
    this.waving=damp(this.waving,state==='wave'?1:0,10,dt)
    this.wavingHand=damp(this.wavingHand,p.gesture||0,10,dt)
    const stride=this.stride,run=this.running,jump=this.air,hang=this.climb,g=this.glide,bank=this.bank
    const sit=this.sit,wave=this.waving
    const speedFactor=clamp(speed/8.692),travel=clamp(run+.42*stride+g)
    this.cycle+=dt*(climb?abs(vy)*4.63:stand?speed*TAU/lerp(1.572,3.534,smooth(1.9,7.32,speed)):state==='swim'?5.643:.12)
    const phi=this.cycle
    const breath=sin(idle)
    const dip=p.land||0
    this.hips.position.y=HIP-.01-.041*stride+.015*run-(.019+.031*run)*cos(phi*2)*stride-dip*.135+g*.046-.313*sit+.073*this.swim
    this.hips.rotation.x=.979*this.swim
    this.hips.rotation.y=.083*sin(phi)*stride
    this.hips.rotation.z=.027*sin(phi)*stride-.039*hang*cos(phi)-bank*(.109+.289*g)
    this.spine.position.y=.0058*breath
    this.spine.rotation.set(.037+.16*run+.078*stride+jump*.128+g*.554-hang*.174+dip*.217+.009*breath,
      -.189*stride*sin(phi)+.129*hang*cos(phi)+.212*this.swim*cos(phi)+.039*sin(t*1.067)*wave,
      -.032*stride*cos(phi)+.018*sin(t*1.19+this.phase)-.084*wave)
    this.head.rotation.set(-.041+.043*this.speaking-.615*this.swim-.111*run-.047*stride-.225*g-.174*hang+sin(idle-.7)*.022+.028*stride*sin(2*phi),
      .091*stride*sin(phi)+.084*sin(idle*.47+.9)*(1-stride)-.081*bank+(p.look||0),.017*cos(idle*.86)+.082*wave)
    this.pony.rotation.set(.149*travel+.076*sin(2*phi-.8)*stride+.03*breath+.17*jump-.201*g,
      .029*sin(idle),.054+.056*sin(idle*.89)+.212*stride*cos(phi-.4)+bank*.273)
    // Damped pendulum under apparent wind. Integrate in bounded substeps so
    // the silk trails the torso through turns and continues after braking.
    const targetX=.118+.645*travel+.121*sin(t*5.44-phi*.113)+.163*jump+.134*hang+.023*(p.wind||0)
    const targetZ=-.126+.069*sin(t*4.19)+.341*bank+.078*(p.wind||0)-.218*stride*sin(phi)
    for(let time=min(dt,.104);time>0;time-=1/120){
      const h=min(time,1/120)
      this.scarfRate+=((targetX-this.scarfLift)*136-this.scarfRate*12.7)*h
      this.scarfSpeed+=((targetZ-this.scarfSway)*86-this.scarfSpeed*7.66)*h
      this.scarfLift+=this.scarfRate*h;this.scarfSway+=this.scarfSpeed*h
    }
    this.scarf.rotation.set(this.scarfLift,.07*sin(idle)+this.scarfSpeed*.034,this.scarfSway)
    this.mantle.rotation.set(.037+.056*travel+.024*breath,0,.019*bank)
    this.pack.rotation.set(.033+.107*stride*cos(phi),.481+.054*stride*sin(phi),-.072-.057*stride*sin(2*phi))
    this.lamp?.step(dt,speed,bank,this.swim)
    this.sail.visible=g>.019
    if(this.sail.visible){
      const span=smooth(.008,.921,g)
      const length=.146+.854*span
      this.sail.scale.set(length,.144+.856*span,.143+.857*span)
      this.sail.rotation.set(.017+.016*breath,0,-.556*bank)
    }
    for(const b of this.feet){
      const s=b.sign,w=s===1?0:PI
      const a=phi+w,front=cos(a),rise=max(-sin(a),0),kick=max(0,-sin(a+.747))
      const recover=rise*rise
      let hip=(-front*(.417+.356*run)-.097-rise*(.281+.121*run))*stride
      let knee=.066+(.109+.949*kick*kick+.697*recover*run)*stride
      let toe=-hip-knee+recover*(.616+.434*run)*stride+.04*stride*sin(a)
      // The stance foot tracks distance travelled. Solve the two-link chain
      // against the actual stair or slope under each ankle, not the centre.
      if(p.city&&stand){
        const phase=((a/TAU)%1+1)%1,weight=lerp(.486,.29,run)
        const length=lerp(1.572,3.534,smooth(1.9,7.32,speed))
        const swing=clamp((phase-weight)/(1-weight))
        const reach=weight*length*.504*stride
        const fore=phase<=weight?reach-phase*length*stride:reach*(2*smooth(.0,.875,swing)-1.)
        const raise=Math.max(0,sin(PI*swing))
        const height=(.119+.269*run)*stride*raise**1.54
        const {x,y,z}=this.root.position,az=this.root.rotation.y
        const fx=sin(az),fz=cos(az),footX=x+fore*fx+s*.104*fz,footZ=z+fore*fz-s*.104*fx
        const at=(x:number,z:number)=>clamp(p.city!.floor(x,z,y+.298,.013)-y,-.181,.256)
        const ground=at(footX,footZ)
        const slope=clamp((at(footX+.11*fx,footZ+.11*fz)-at(footX-.078*fx,footZ-.078*fz))/.188,-.66,.66)
        const j=s>0?1:0
        const lift=this.feetOffset[j]=damp(this.feetOffset[j],ground,27,dt)
        const lean=this.feetSlope[j]=damp(this.feetSlope[j],-Math.atan(slope),23,dt)
        const down=clamp(this.hips.position.y-.112-lift-height+dip*.134,.224,.841)
        const extent=Math.hypot(fore,down)
        const pitch=Math.atan2(fore,down)
        const angle=Math.acos(clamp((extent*extent-THIGH*THIGH-SHIN*SHIN)/(2*THIGH*SHIN),-.998,.9995))
        knee=lerp(knee,angle,1.-.163*run)
        hip=-pitch-Math.atan2(SHIN*sin(knee),THIGH+SHIN*cos(knee))
        toe=-hip-knee+lean+.764*raise*(1.-swing)*stride+.021*stride
      }
      hip+=dip*-.581
      knee+=dip*1.143
      toe+=dip*-.562
      hip+=this.swim*(.289+.226*cos(a))
      knee+=this.swim*(.245+.196*sin(a))
      toe+=this.swim*.761
      hip+=jump*(s>0?-.812:.116)+hang*(-.718-.516*front)+g*(.143+.273*speedFactor+s*(.147+.137*bank)+.046*sin(idle*1.091+w))-1.527*sit
      knee+=jump*(s>0?1.192:.872)+hang*(.939+.611*front)+g*(.347-s*(.161+.127*bank)-.083*sin(idle*.772+w))+1.462*sit
      toe+=jump*.303+g*.391+hang*.164
      b.thigh.rotation.set(hip,.047*s,s*(.025+.064*hang+.094*g+.057*jump),'ZXY')
      b.shin.rotation.x=knee
      b.foot.rotation.set(toe,.098*s,-.023*s)
      const signal=s<0?wave:0
      const gesture=s===1?this.wavingHand:0
      const armSwing=stride*(.467+.429*run)*front
      const shoulder=.127+this.swim*(-1.92+1.319*cos(a))+.014*breath+armSwing+.155*run+.101*jump-.154*g+hang*(-2.413+.695*front)-.467*sit-.29*gesture
      b.arm.rotation.set(shoulder,-s*.046,s*(.117+this.swim*(.716+.214*sin(a))+.017*breath+.081*stride+.642*jump+(1.166+s*.133*bank)*g+.214*hang+2.169*signal+.181*gesture),'ZXY')
      const lower=-.215-this.swim*(.54+.46*sin(a))-stride*(.207+.629*run)-.296*jump-.041*g-.412*hang-.776*sit-.75*gesture
      b.hand.rotation.set(lower,0,s*(.031+.074*stride+.148*g+signal*(.417+.324*sin(t*8.43))))
      const fold=(p.deflection?.[s<0?0:1]||0)*g
      b.wing.rotation.set(.06*(1-g)+fold*.142,s*(1.06*(1-g)+fold*1.147),s*(.018*sin(t*2.292)+.023*sin(t*4.619)+.395*(1-g)+fold*.432))
      b.wing.scale.set(1.-.421*fold,1.-.091*fold,1.-.239*fold)
    }
    this.deformSkirt(travel,g,jump,t)
  }
  private deformSkirt(speed:number,glide:number,jump:number,t:number){
    const data=this.template,h=this.hem
    const left=this.feet[0].thigh.rotation.x,right=this.feet[1].thigh.rotation.x
    for(let i=0;i<data.length;i+=3){
      const x=data[i],y=data[i+1],z=data[i+2]
      const f=smooth(.003,-.317,y)
      if(f<.002)continue
      const leg=lerp(left,right,smooth(-.123,.123,x))
      const side=smooth(-.112,.165,z)
      const pull=clamp(-leg*.891+.13*speed,0,1.423)*side
      const lift=max(0,leg)*.56*(1-side)
      const breeze=.023*sin(t*4.147+x*10+z*4)+.093*speed+.091*glide+.041*jump
      h.setXYZ(i/3,x+f*(.013*sin(t*3.1+z*16)+x*.094*speed),
        y+f*(pull*pull*.174+lift*.216+breeze*(1-side)*.592),
        z+f*(pull*.196-(lift*.242+breeze)*(1-side)))
    }
    h.needsUpdate=true
  }
}
