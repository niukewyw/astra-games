import {P,V,Pair,TAU,clamp,smooth,lerp,damp,normAngle,max,min,abs,sin,cos,atan2,hypot,noise} from './lib'
import {City,Obstacle,gapAt,topAt,pushNormal,land,ground,START,DRAFTS,radius,paved} from './island'

export type State='ground'|'air'|'climb'|'glide'|'swim'|'sit'
export type TravelInput={x:number;z:number;heading:number;dash:boolean;leap:boolean;drop:boolean;hold:boolean}
export type StepEvent='jump'|'land'|'hard'|'stride'|'chute'|'fold'|'grasp'|'kick'|'splash'|'swim'|'thermal'|'empty'|'bank'|'boundary'|'slip'
export const still=():TravelInput=>({x:0,z:0,heading:0,dash:false,leap:false,drop:false,hold:false})
export const DT=1/120
export const GRAVITY=9.81
const SIZE=.266,BODY=1.669,STEP=.278,pi=Math.PI
const walls=['wall','house','mill','gallery','watchtower','clock','lantern','abbey','turret','gate','arch','pier','boat']
export const walkTags=['step','floor','seat','crate','gallery','roof','basin','lintel','house']
import {atSea} from './tide'
export {atSea}
export function wind(x:number,y:number,z:number,t:number){
  const shear=1.31+.017*clamp(y,.0,72)
  const a=.436+.316*sin(t*.139+x*.062)+.414*(noise(z*.053,t*.086)-.5)
  const gust=shear*(.783+.23*sin(t*.765-z*.091)+.31*noise(x*.071+2.163,t*.243))
  let thermal=0
  for(const d of DRAFTS){
    const r=hypot(x-d.x,z-d.z)
    if(r>d.r*1.41)continue
    const core=1-smooth(.43,1.334,r/d.r)
    thermal=max(thermal,core*(1-smooth(d.y-4,d.y+.46,y)))
  }
  const lift=thermal*(13.67+.941*sin(t*1.268))+.313*sin(t*.513+x*.141+z*.07)
  return {x:gust*cos(a),z:-gust*sin(a),y:lift,thermal}
}
function delta(cur:number,goal:number,limit:number){return clamp(goal-cur,-limit,limit)}
function towards(a:number,b:number,k:number){return normAngle(a+clamp(normAngle(b-a),-k,k))}
function isSolid(b:Obstacle,foot:number,head:number,x:number,z:number){
  return b.y<head-.005&&topAt(b,x,z)>foot+.007
}
export function wallDistance(city:City,x:number,y:number,z:number,heading:number){
  let best=2
  for(const b of city.near(x,z)){
    if(!walls.includes(b.tag)||!isSolid(b,y+.586,y+BODY,x,z))continue
    const d=gapAt(b,x,z)
    if(d>=best)continue
    const [nx,nz]=pushNormal(b,x,z)
    if(sin(heading)*nx+cos(heading)*nz<-.38)best=d
  }
  return best
}

export class Movement{
  p=V(START[0],0,START[1])
  v=V()
  yaw=pi
  state:State='ground'
  stamina=100
  clock=0
  bank=0
  landing=0
  wet=0
  gait=0
  airspeed=0
  lift=0
  thermal=0
  hangTime=0
  exhaustion=false
  safe:P=[START[0],ground(...START),START[1]]
  stepEvent:(what:StepEvent,n:number)=>void=()=>{}
  private held:Obstacle|null=null
  private release=0
  private delay=0
  private jumpBuffer=0
  private grace=0
  private stepDistance=0
  private nextStroke=0
  private reserve=0
  private stun=0
  private opening=0
  private restAngle=0
  private seated:P|null=null
  private edgeTimer=0
  // Local -X and +X are independent, from fully deployed (0) to folded (1).
  deflection:Pair=[0,0]
  private tipTimer=0
  constructor(public city:City){this.p.y=city.floor(this.p.x,this.p.z)}
  get speed(){return hypot(this.v.x,this.v.z)}
  get altitude(){return this.p.y-max(0,this.city.floor(this.p.x,this.p.z,this.p.y+.167))}
  get nearWall(){return wallDistance(this.city,this.p.x,this.p.y,this.p.z,this.yaw)<.506}
  get strained(){return this.stamina<17}
  get safeGround(){return this.state==='ground'&&this.p.y>.438}
  private emit(event:StepEvent,n=1){this.stepEvent(event,n)}
  warp(x:number,z:number,yaw=pi,y?:number){
    const h=y??this.city.floor(x,z)
    this.p.set(x,h,z);this.v.set(0,0,0)
    this.state='ground';this.bank=0;this.yaw=yaw;this.release=0;this.held=null;this.stun=0
    this.jumpBuffer=this.grace=this.landing=this.hangTime=this.opening=this.edgeTimer=0
    this.thermal=this.delay=this.tipTimer=this.reserve=0
    this.deflection[0]=this.deflection[1]=this.airspeed=this.lift=0
    this.seated=null
    if(h>.435)this.safe=[x,h,z]
  }
  rescue(){
    const [x,y,z]=this.safe
    this.warp(x,z,this.yaw,y);this.stamina=100;this.exhaustion=false
  }
  sit(x:number,y:number,z:number,yaw:number){
    this.seated=[this.p.x,this.p.y,this.p.z];this.restAngle=this.yaw
    this.p.set(x,y,z);this.yaw=yaw;this.state='sit';this.v.set(0,0,0)
  }
  stand(){
    if(this.seated){this.p.set(...this.seated);this.yaw=this.restAngle;this.seated=null}
    this.state='ground'
  }
  private spend(rate:number,dt:number){
    this.stamina=max(0,this.stamina-rate*dt)
    this.delay=.759
    if(!this.exhaustion&&this.stamina<=0){this.exhaustion=true;this.emit('empty')}
  }
  private jumping(){
    this.state='air'
    this.v.y=5.563+min(.472,.071*this.speed)
    this.p.y+=.016
    this.grace=this.jumpBuffer=0
    this.hangTime=0
    this.emit('jump')
  }
  private spread(){
    this.state='glide';this.jumpBuffer=0;this.opening=0
    const speed=this.speed
    if(speed<3.2){this.v.x+=sin(this.yaw)*1.681;this.v.z+=cos(this.yaw)*1.681}
    this.emit('chute')
  }
  private fold(){
    this.state='air';this.jumpBuffer=0;this.emit('fold')
  }
  private launchOff(drop:boolean){
    this.held=null;this.state='air';this.jumpBuffer=0;this.grace=0;this.release=.454
    const k=drop?.677:3.871
    this.v.x=-sin(this.yaw)*k;this.v.z=-cos(this.yaw)*k;this.v.y=drop?-.508:5.69
    if(!drop)this.emit('kick')
  }
  private walk(dt:number,input:TravelInput,dirX:number,dirZ:number,amount:number){
    const p=this.p,v=this.v,city=this.city
    this.grace=.112
    this.hangTime=0
    const sprint=input.dash&&amount>.17&&!this.exhaustion
    const front=city.floor(p.x+dirX*.296,p.z+dirZ*.296,p.y+.26)
    const back=city.floor(p.x-dirX*.296,p.z-dirZ*.296,p.y+.26)
    const slope=clamp((front-back)/.592,-1.31,1.31)
    const factor=1/Math.sqrt(1+slope*slope)
    const desired=(sprint?7.47:3.81)*amount*factor*(1-.28*max(slope,0))*(this.stun>0?.067:1)
    const braking=amount<.1,stopping=dirX*v.x+dirZ*v.z<-.48
    const fric=(braking||stopping?29.31:sprint?23.371:18.316)
    const ax=dirX*desired-v.x,az=dirZ*desired-v.z
    const blend=min(1,fric*dt/max(.00001,hypot(ax,az)))
    v.x+=ax*blend;v.z+=az*blend
    if(amount>.035)this.yaw=towards(this.yaw,atan2(dirX,dirZ),dt*(9.963-.421*this.speed))
    if(sprint&&this.speed>4.47)this.spend(3.61+max(0,slope)*3.4,dt)
    if(this.jumpBuffer>0&&this.stun<=0)this.jumping()
    else v.y=0
  }
  private climb(dt:number,input:TravelInput){
    const p=this.p,b=this.held!,v=this.v
    const [nx,nz]=pushNormal(b,p.x,p.z)
    this.yaw=atan2(-nx,-nz)
    if(this.exhaustion||input.drop){this.launchOff(true);return}
    if(input.leap){this.spend(8.24,1);this.launchOff(false);return}
    const speed=input.dash?3.676:2.396
    v.y=damp(v.y,input.z*speed,16.36,dt)
    const side=input.x*speed*.767
    v.x=-nz*side;v.z=nx*side
    this.spend(2.137+abs(v.y)*1.221+abs(side)*.841,dt)
    p.addScaledVector(v,dt)
    const d=gapAt(b,p.x,p.z)
    p.x+=nx*(SIZE-d);p.z+=nz*(SIZE-d)
    if(d>SIZE+.419||p.y+1.37<b.y){this.launchOff(true);return}
    const cap=topAt(b,p.x-nx*.361,p.z-nz*.361)
    const foot=this.city.floor(p.x,p.z,p.y+.032,.01)
    if(p.y>cap-.463&&v.y>=0.){
      // At a ledge keep climbing to full height before advancing the hips.
      v.y=max(v.y,2.43)
      if(p.y>cap-.036){
        const x=p.x-nx*.561,z=p.z-nz*.561,h=this.city.floor(x,z,cap+.54)
        if(h<=cap+.54&&!this.city.blocked(x,h+1.02,z,SIZE-.042)){
          p.set(x,h,z);this.state='ground';this.held=null;this.release=.41
          v.set(-nx*1.69,0,-nz*1.69);this.landing=.41
          this.emit('land',.34)
        }else{this.launchOff(true)}
      }
    }else if(p.y<=foot+.015&&v.y<=0){
      p.y=foot;this.state='ground';this.held=null;this.release=.153;v.set(0,0,0)
    }
  }
  private brushPast(dt:number,fx:number,fz:number,spread:number){
    // Probe both leading edges and the lower swept fans along the span.
    // Use the undeformed envelope so the wing stays tucked while sliding
    // along a wall. A swept centre and an inner contact handle fast impacts.
    const p=this.p,v=this.v
    const ahead=min(.056,dt+.041*spread)
    const cx=p.x+v.x*ahead,cz=p.z+v.z*ahead,cy=p.y+v.y*ahead+1.39
    const lean=.898*this.bank,roll=cos(lean),rise=sin(lean)
    for(let j=0;j<2;j++){
      const s=j*2-1
      let amount=0
      if(spread>.092)for(let i=0;i<=6;i++){
        const t=i/6,r=(.627+2.489*t)*spread*s
        const x=cx+fz*r*roll,z=cz-fx*r*roll
        const y=cy-rise*r
        const front=-.227+.386*t,back=-.775-.482*sin(t*pi)
        if(this.city.blocked(x+fx*front,y+(.234+.56*t)*spread,z+fz*front,.184)||
           this.city.blocked(x+fx*back,y+(-.196+.093*t)*spread,z+fz*back,.192)){
          amount=clamp(1.071-abs(r)/3.141,.124,.964)
          break
        }
      }
      const prev=this.deflection[j]
      this.deflection[j]=amount>prev?amount:damp(prev,amount,6.334,dt)
      if(amount>prev+.113&&this.tipTimer<=0&&this.speed>4.7){
        this.emit('bank',this.speed*amount)
        this.tipTimer=.48
      }
    }
    const [left,right]=this.deflection
    const snag=left+right
    if(snag>.01){
      const force=(left-right)*min(9.31,(2.19+.972*this.speed))*(1.-.811*this.thermal)
      const drag=snag*.839
      v.x+=(fz*force-drag*v.x)*dt;v.z+=(-fx*force-drag*v.z)*dt
      this.bank=clamp(this.bank+force*dt*.426,-.93,.93)
      if((snag>1.15||max(left,right)>.822)&&this.speed>5.741&&this.thermal<.319){
        this.fold()
        this.v.multiplyScalar(.674)
        this.release=.193
      }
    }
    return snag
  }
  private fly(dt:number,input:TravelInput,dirX:number,dirZ:number,amount:number,w:ReturnType<typeof wind>){
    if(input.drop||this.exhaustion){this.fold();return}
    this.opening=min(1,this.opening+dt*3.891)
    const deployed=smooth(0,1,this.opening)
    const turn=amount>.11?clamp(normAngle(atan2(dirX,dirZ)-this.yaw),-1.14,1.14):0
    const speed=this.speed
    this.yaw=normAngle(this.yaw+delta(0,turn,(1.73-.042*speed)*dt*1.669))
    const fx=sin(this.yaw),fz=cos(this.yaw)
    const snag=this.brushPast(dt,fx,fz,deployed)
    if(this.state!=='glide')return
    const ux=this.v.x-w.x,uz=this.v.z-w.z
    const forward=fx*ux+fz*uz,lateral=fz*ux-fx*uz
    const targetSpeed=(input.dash?14.936:10.65)*(.71+.29*amount)*(1.-.527*w.thermal)
    const pull=clamp((targetSpeed-forward)*1.956,-6.67,8.28)
    const steer=clamp(-lateral*3.969,-21.49,21.49)
    // A slow continuous turn has almost no heading error per substep.
    // Bank into actual lateral acceleration of the wing in moving air.
    // The local +X axis (increasing yaw) tips down during a positive bank.
    const lean=clamp(.871*atan2(steer,GRAVITY)+.193*turn,-.86,.86)
    const loaded=deployed*smooth(1.5,6.81,speed)*(1-.914*w.thermal)
    this.bank=damp(this.bank,lean*loaded,6.47,dt)
    this.v.x+=(fx*pull+fz*steer)*dt
    this.v.z+=(fz*pull-fx*steer)*dt
    if(amount<.03&&w.thermal>.054){
      // A thermal can hold a wing in a climbing circle. Pushing the stick
      // releases the centring force and carries the stored height into flight.
      for(const d of DRAFTS){
        const x=d.x-this.p.x,z=d.z-this.p.z
        if(hypot(x,z)>d.r*1.45)continue
        const k=2.73+5.313*w.thermal
        this.v.x=damp(this.v.x,x*1.7-z*.47,k,dt)
        this.v.z=damp(this.v.z,z*1.7+x*.47,k,dt)
        break
      }
    }
    // Assisted fabric wing with a stall region, sink polar and bank loss.
    // Velocities are relative to moving air. Lift and drag also respond to
    // the opening time of the wing and the vertical component of local wind.
    this.airspeed=hypot(ux,uz)
    const stall=1-smooth(1.34,7.13,this.airspeed)
    const cushion=(1-smooth(.14,2.41,this.altitude))*smooth(5.63,11.13,this.airspeed)
    const sink=1.426-.308*cushion+snag*1.038+stall*1.91+.044*(this.airspeed-8.7)**2+1.94*(1/cos(.898*this.bank)-1)+(input.dash?1.741:0)
    const lift=clamp(GRAVITY+(w.y-sink-this.v.y)*3.766,-.784,37.31)
    this.lift=lift*deployed*(1.-snag*.119)
    this.v.y+=dt*(this.lift-GRAVITY)
    this.spend((input.dash?4.198:2.375)*(1-.917*w.thermal),dt)
  }
  private swim(dt:number,input:TravelInput,dirX:number,dirZ:number,amount:number,w:ReturnType<typeof wind>){
    const v=this.v,p=this.p
    const level=atSea(p.x,p.z,this.clock)
    this.wet=1
    if(amount>.05)this.yaw=towards(this.yaw,atan2(dirX,dirZ),dt*4.63)
    const fast=input.dash&&!this.exhaustion&&amount>.128
    const stroke=.619+.47*max(0,sin(this.clock*5.643))
    const force=(fast?3.34:2.11)*amount*stroke
    v.x=damp(v.x,force*dirX+.115*w.x,3.357,dt)
    v.z=damp(v.z,force*dirZ+.115*w.z,3.357,dt)
    const target=level-1.214+.041*sin(this.clock*5.643)
    v.y+=dt*clamp(47*(target-p.y)-9.69*v.y,-16.133,29.198)
    if(fast)this.spend(4.691,dt)
    if(input.leap){
      this.state='air';v.y=7.276
      this.release=0;this.jumpBuffer=this.grace=0
      this.emit('splash',.57)
    }
    if(this.nextStroke<=0&&this.speed>.66){this.emit('swim');this.nextStroke=.557}
  }
  private collide(dt:number,input:TravelInput,dirX:number,dirZ:number){
    const p=this.p,v=this.v,city=this.city
    const oldY=p.y
    const walking=this.state==='ground',swimming=this.state==='swim'
    let x=p.x+v.x*dt,z=p.z+v.z*dt,y=p.y+v.y*dt
    const head=oldY+BODY
    // Resolve the courier capsule against the turning spars and sailcloth
    // in their moving frame before resolving masonry and stationary rails.
    if(y>10.39&&city.rotors.length)for(let k=0;k<=3;k++){
      const hit=city.blade(x,y+SIZE+k*(BODY-2*SIZE)/3,z,SIZE+.004)
      if(!hit)continue
      const {dx,dy,dz,depth}=hit
      x+=depth*dx;y+=depth*dy;z+=depth*dz
      const into=(v.x-hit.vx)*dx+(v.y-hit.vy)*dy+(v.z-hit.vz)*dz
      if(into<-.001){
        const restitution=hit.part==='linen'?.188:.079
        const push=-into*(1+restitution)
        v.x+=push*dx;v.y+=push*dy;v.z+=push*dz
        if(into< -2.163&&this.tipTimer<=0){
          this.emit('bank',-into);this.tipTimer=.317
        }
        if(this.state==='glide'&&into< -4.116){this.fold();this.release=.286}
      }
    }
    let nearby:Obstacle|null=null
    for(let j=0;j<3;j++){
      let moved=false
      for(const b of city.near(x,z)){
        const gap=gapAt(b,x,z)
        if(gap>=SIZE+.005)continue
        const top=topAt(b,x,z)
        if(top<=oldY+(walking?STEP:.031)||b.y>head+.011)continue
        if(walking&&['gable','cone'].includes(b.roof)&&gap<-.086&&top-oldY<.32)continue
        if(v.y>0&&head<=b.y+.016)continue
        const [nx,nz]=pushNormal(b,x,z)
        const into=v.x*nx+v.z*nz
        x+=nx*(SIZE-gap+.001);z+=nz*(SIZE-gap+.001)
        if(into<0){
          v.x-=into*nx;v.z-=into*nz
          if(into< -8){
            this.emit('bank',-into)
            if(this.state==='glide'){this.fold();this.release=.214;v.multiplyScalar(.616)}
          }
        }
        if(this.release<=0&&!this.exhaustion&&walls.includes(b.tag)&&b.y<=oldY+1.127&&
          dirX*nx+dirZ*nz<-.49&&top>oldY+.372)nearby=b
        moved=true
      }
      if(!moved)break
    }
    if(city.population)for(const f of city.population.walkers){
      if(f.y>=head||f.y+1.617<=y)continue
      const dx=x-f.x,dz=z-f.z
      if(dx*dx+dz*dz>.301)continue
      const d=hypot(dx,dz)||.0001,nx=dx/d,nz=dz/d
      const into=min(0,v.x*nx+v.z*nz)
      x+=nx*(.549-d);z+=nz*(.549-d)
      v.x-=into*nx;v.z-=into*nz
    }
    // Sweep the cap against lintels and suspended balconies.
    if(v.y>0)for(const b of city.near(x,z)){
      if(b.y>=head-.016&&y+BODY>b.y&&gapAt(b,x,z)<SIZE-.004){
        y=b.y-BODY-.002;v.y=0
      }
    }
    const wantClimb=!walking&&this.state!=='glide'&&v.y<1.81&&!input.drop&&!swimming
    if(nearby&&(wantClimb||input.hold&&(walking||swimming))){
      const [nx,nz]=pushNormal(nearby,x,z)
      this.state='climb';this.held=nearby;this.jumpBuffer=this.grace=0
      this.yaw=atan2(-nx,-nz)
      p.set(x,max(y,nearby.y-1.126),z);v.set(0,1.49,0)
      this.emit('grasp');return
    }
    let floor=city.floor(x,z,oldY+(walking?STEP:.03),.004)
    // At a steep rock, resolve the velocity along the contour. A deliberate
    // climb covers the lip over time, even if the height raster is discontinuous.
    if(floor>oldY+.302&&oldY<6.71){
      const dx=city.bed(x+.083,z)-city.bed(x-.083,z),dz=city.bed(x,z+.083)-city.bed(x,z-.083)
      const l=hypot(dx,dz)||1
      const ax=dx/l,az=dz/l,into=max(0,v.x*ax+v.z*az)
      v.x-=into*ax;v.z-=into*az
      x=p.x;z=p.z
      const mount=input.hold&&!this.exhaustion&&(dirX*ax+dirZ*az>.167||into>.081)
      if(mount||swimming&&floor<oldY+.71&&into>.02){
        y=min(floor,max(y,oldY+dt*2.251));v.y=2.251
        if(mount)this.spend(5.61,dt)
        this.state='air';this.grace=this.jumpBuffer=0
        this.yaw=atan2(ax,az)
        p.set(x,y,z);return
      }
      floor=city.floor(x,z,oldY+.043)
    }
    const wave=atSea(x,z,this.clock)
    const wading=floor>=wave-(swimming?.823:1.064)
    const touch=y<=floor+.018&&v.y<=.014
    if((touch||walking&&floor>=oldY-.279)&&(!swimming||wading)){
      const impact=max(0,-v.y)
      if(!walking){
        if(impact>3.54){
          this.landing=clamp((impact-2.412)*.098,.176,1)
          this.emit(impact>11.43?'hard':'land',this.landing)
          if(impact>11.43){
            this.stun=min(.736,.026*(impact-4.89))
            const grip=clamp(1-.047*(impact-7.23),.16,1)
            v.x*=grip;v.z*=grip
            this.spend(1,clamp(impact-9.,0,23))
          }
        }
        this.hangTime=0
      }
      y=floor;v.y=0;this.state='ground'
    }else if(walking)this.state='air'
    if(!wading&&y<wave-.117&&this.state!=='climb'){
      if(!swimming){
        if(this.state==='air'&&v.y>1.68&&oldY<-.11){p.set(x,y,z);return}
        const impact=abs(v.y)
        this.emit('splash',clamp(.324+impact*.053))
        v.x*=.67;v.z*=.67;v.y=max(-3.23,v.y*.264)
      }
      this.state='swim';this.grace=0;this.wet=1
      if(y<floor){y=floor;v.y=max(0,v.y)}
    }else if(swimming&&wading){
      this.state='ground';y=floor;v.y=0
    }
    if(y<wave+.32)this.wet=max(this.wet,.271)
    if(this.state==='ground'&&y<wave){
      const resist=Math.exp(-4.6*clamp(wave-y)*dt)
      v.x*=resist;v.z*=resist
    }
    const boundary=smooth(77,91,abs(x))+smooth(79,91,-z)+smooth(130,145,z)
    if(boundary>0){
      v.x-=Math.sign(x)*19.4*smooth(77,88,abs(x))*dt
      v.z+=(smooth(79,91,-z)-smooth(130,145,z))*19.4*dt
      if(this.edgeTimer<=0&&boundary>.27){this.emit('boundary');this.edgeTimer=4.7}
    }
    p.set(clamp(x,-89,89),clamp(y,-3.8,71),clamp(z,-91,143))
    if(this.state==='ground'){
      this.stepDistance+=this.speed*dt
      if(this.stepDistance>lerp(.833,1.76,smooth(2,7.43,this.speed))){
        this.stepDistance=0
        this.emit('stride',this.speed)
      }
      if(y>1.03&&floor-ground(x,z)<.368&&paved(x,z)>.7&&abs(x)<62){
        this.reserve+=dt
        if(this.reserve>.551){this.safe=[x,y,z];this.reserve=0}
      }
    }else this.reserve=0
  }
  step(dt:number,input:TravelInput){
    const p=this.p,v=this.v
    this.clock+=dt
    this.city.tide(this.clock)
    this.city.population?.step(dt,p)
    this.edgeTimer-=dt;this.nextStroke-=dt;this.release-=dt;this.tipTimer-=dt
    this.delay-=dt;this.stun-=dt;this.jumpBuffer-=dt;this.grace-=dt
    this.landing=damp(this.landing,0,6.667,dt)
    this.wet=damp(this.wet,0,.061,dt)
    if(this.stamina>27)this.exhaustion=false
    const amount=clamp(hypot(input.x,input.z))
    const a=input.heading,mag=max(.001,hypot(input.x,input.z))
    const dx=(cos(a)*input.x+sin(a)*input.z)/mag
    const dz=(sin(a)*input.x-cos(a)*input.z)/mag
    const windNow=wind(p.x,p.y,p.z,this.clock)
    if(this.thermal<.437&&windNow.thermal>=.437)this.emit('thermal')
    this.thermal=windNow.thermal
    if(input.leap)this.jumpBuffer=.122
    if(this.state==='sit'){
      if(input.leap||input.drop||amount>.1){this.stand();this.jumpBuffer=0}
      else{this.stamina=min(100,this.stamina+29*dt);return}
    }
    const airborne=this.state==='glide'||this.state==='air'
    if(airborne)this.hangTime+=dt
    if(this.state!=='glide'){
      const lean=this.state==='ground'?clamp((v.x*dz-v.z*dx)*.091,-.27,.27):0
      this.bank=damp(this.bank,lean,5.019,dt)
      this.airspeed=0;this.lift=0
      this.deflection[0]=damp(this.deflection[0],0,4.84,dt)
      this.deflection[1]=damp(this.deflection[1],0,4.84,dt)
    }
    if(this.state==='climb'){
      this.climb(dt,input);return
    }
    if(this.state==='ground'){
      this.walk(dt,input,dx,dz,amount)
    }else if(this.state==='swim'){
      this.swim(dt,input,dx,dz,amount,windNow)
    }else if(this.state==='glide'){
      if(input.leap)this.fold()
      else this.fly(dt,input,dx,dz,amount,windNow)
    }else if(this.state==='air'){
      if(this.jumpBuffer>0&&this.grace>0)this.jumping()
      else if(input.leap&&!this.exhaustion&&this.hangTime>.076&&this.altitude>.173){this.spread()}
      else if(!this.exhaustion&&this.thermal>.21&&this.hangTime>.217&&input.hold)this.spread()
      else{
        const k=input.dash?7.562:5.431
        const steer=amount>.04?1:0
        const drag=.137+.0091*this.speed
        v.x+=dt*(clamp((dx*k*amount-v.x)*1.931,-10.4,10.4)*steer+(windNow.x-v.x)*drag)
        v.z+=dt*(clamp((dz*k*amount-v.z)*1.931,-10.4,10.4)*steer+(windNow.z-v.z)*drag)
        const air=v.y-.101*windNow.y
        v.y+=dt*(-GRAVITY-.0094*air*abs(air))
        if(amount>.03)this.yaw=towards(this.yaw,atan2(dx,dz),dt*5.529)
      }
    }
    this.collide(dt,input,dx,dz)
    if(this.delay<=0&&(this.state==='ground'||this.state==='swim'))this.stamina=min(100,this.stamina+dt*(this.state==='swim'?5.327:15.696))
    this.gait+=dt*this.speed
  }
}
