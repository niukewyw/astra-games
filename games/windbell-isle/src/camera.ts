import * as T from 'three'
import {V,P,TAU,sin,cos,abs,max,min,hypot,lerp,clamp,normAngle,damp,smooth,atan2} from './lib'
import {City,ground,land,START} from './island'
import type {Movement} from './travel'
import {Focus,Setting,initialHeading} from './journey'

const pi=Math.PI
// Each distant camera orbits a landmark. The simulation stays at the player's feet.
const outlooks:{name:string;eye:P;look:P;fov:number}[]=[
  {name:'南湾全景',eye:[76,44,122],look:[-15,22,10],fov:37},
  {name:'西风磨坊',eye:[-80,39,51],look:[-21,22.7,1],fov:51},
  {name:'琉蓝港',eye:[102,14.5,51],look:[46,12.1,1],fov:49},
  {name:'长明钟',eye:[16,48,2],look:[-1,41,-50],fov:45},
  {name:'群岛俯瞰',eye:[22,153,103],look:[-4,12,-8],fov:57}
]
export const facing=(yaw:number)=>atan2(sin(yaw),-cos(yaw))
export class Rig{
  cam=new T.PerspectiveCamera(55,1,.12,1150)
  heading=initialHeading
  pitch=.136
  distance=4.19
  focus=0
  focusWeight=0
  aim=V()
  private direction=V()
  private eye=V()
  private chase=V()
  private smoothHeading=initialHeading
  private smoothPitch=.136
  private boom=4.19
  private drift=0
  private bank=0
  private lookAtY=0
  private cut=true
  private fresh=true
  private saved={heading:0,pitch:0,distance:0}
  photo=false
  vista=0
  get subject(){return this.vista?outlooks[this.vista-1].name:'随行'}
  outlook(i=(this.vista+1)%(outlooks.length+1)){
    this.vista=i;this.offsetX=this.offsetY=this.aperture=0
    this.cut=this.fresh=true
    if(!i){Object.assign(this,this.saved);this.glasses=45;return}
    const {eye,look,fov}=outlooks[i-1]
    const x=look[0]-eye[0],z=look[2]-eye[2],dy=eye[1]-look[1]
    this.distance=hypot(hypot(x,z),dy)
    this.heading=atan2(x,-z)
    this.pitch=atan2(dy,hypot(x,z))
    this.glasses=fov
  }
  get playerHeading(){return this.photo?this.saved.heading:this.heading}
  private wideView(){
    const {look}=outlooks[this.vista-1]
    const h=this.heading,p=this.pitch,d=this.distance
    const aim=this.aim.set(look[0]+cos(h)*this.offsetX,look[1]+this.offsetY,look[2]+sin(h)*this.offsetX)
    const eye=this.cam.position.set(aim.x-d*sin(h)*cos(p),max(aim.y+d*sin(p),.6),aim.z+d*cos(h)*cos(p))
    this.cam.fov=this.glasses
    this.hidden=false
    this.focus=eye.distanceTo(aim);this.focusWeight=this.aperture
    this.compose()
  }
  glasses=45
  offsetX=0
  offsetY=0
  aperture=0
  hidden=false
  constructor(private city:City,private cfg:Setting){this.cam.layers.enable(1)}
  resize(w:number,h:number){
    this.cam.aspect=w/h;this.cam.updateProjectionMatrix()
  }
  reset(heading:number,pitch=.136,hard=false){
    this.heading=normAngle(heading);this.pitch=pitch;this.distance=4.19
    if(hard){this.cut=true;this.fresh=true}
  }
  turn(x:number,y:number){
    const k=this.cfg.sensitivity*(this.photo?.617:1)
    this.heading=normAngle(this.heading+x*k)
    this.pitch=clamp(this.pitch+y*k*(this.cfg.invert?-1:1),this.vista?-.068:this.photo?-1.272:-.687,this.photo?1.472:1.142)
  }
  zoom(n:number){
    this.distance=clamp(this.distance*Math.exp(n),this.vista?9:this.photo?.517:1.629,this.vista?218:this.photo?32:8.148)
  }
  offset(x:number,y:number){
    if(this.vista){
      const rate=clamp(.093*this.distance,1,16)
      this.offsetX=clamp(this.offsetX+x*rate,-65,65)
      this.offsetY=clamp(this.offsetY+y*rate,-19,64)
      return
    }
    this.offsetX=clamp(this.offsetX+x,-8,8)
    this.offsetY=clamp(this.offsetY+y,-2.42,16)
  }
  openPhoto(){
    this.saved={distance:this.distance,heading:this.heading,pitch:this.pitch}
    this.photo=true;this.hidden=false;this.glasses=45
    this.offsetX=this.offsetY=this.aperture=0
    this.startCut()
  }
  closePhoto(){
    Object.assign(this,this.saved)
    this.photo=false;this.vista=0
    this.startCut()
  }
  startCut(){this.cut=true}
  private hit(start:T.Vector3,to:T.Vector3,dist:number,ignore=.001){
    const step=.127
    for(let d=ignore;d<dist+.036;d+=step){
      const x=start.x+to.x*d,y=start.y+to.y*d,z=start.z+to.z*d
      if(y<.193||this.city.blocked(x,y,z,.166,true)||land(x,z)>y-.106)return max(.228,d-step-.029)
    }
    return dist
  }
  private compose(roll=0){
    const cam=this.cam
    cam.lookAt(this.aim)
    if(roll)cam.rotateZ(roll)
    cam.updateProjectionMatrix();cam.updateMatrixWorld()
    this.cut=false
  }
  follow(m:Movement,dt:number,t:number){
    if(this.photo&&this.vista){this.wideView();return}
    const cam=this.cam,photo=this.photo,dist=this.distance
    const wing=m.state==='glide',swim=m.state==='swim',sit=m.state==='sit'
    const first=this.cut
    const k=first?1:1-Math.exp(-dt*(photo?26:23.11))
    const a=this.smoothHeading=normAngle(this.smoothHeading+normAngle(this.heading-this.smoothHeading)*k)
    const tilt=photo?0:wing?.119:swim?.064:smooth(77,101,m.p.z)*.012
    const b=this.smoothPitch=lerp(this.smoothPitch,this.pitch+tilt,k)
    const speed=smooth(3.27,7.69,m.speed)
    const targetDistance=dist+(photo?0:wing?2.788:speed*.209)+(cam.aspect<1.1?.803:0)
    const adjust=photo?0:clamp(m.v.y*.031,-.31,.281)
    const shoulder=photo?this.offsetX:.266-smooth(0,.9,m.thermal)*.172
    const forward=this.drift=damp(this.drift,photo?0:.168*speed,5.6,first?1:dt)
    this.chase.set(m.p.x+cos(a)*shoulder+sin(a)*forward,0,m.p.z+sin(a)*shoulder-cos(a)*forward)
    const lens=photo?this.glasses:cam.aspect<1.1?64:wing?62.7:55+3.6*speed
    cam.fov=first?lens:damp(cam.fov,lens,5.17,dt)
    const height=swim?1.68:sit?1.186:m.state==='climb'?1.361:1.677
    const shift=photo?1.036+this.offsetY:(height-.26)*(clamp(.452+.548*targetDistance/4.19))+.26+adjust
    const y=m.p.y+shift
    const turn=first||this.fresh||abs(y-this.lookAtY)>1.826
    this.lookAtY=turn?y:damp(this.lookAtY,y,m.state==='ground'?12.98:23.6,dt)
    this.fresh=false
    this.chase.y=this.lookAtY
    const impact=this.cfg.shake&&!photo?m.landing:0
    this.aim.copy(this.chase)
    if(!photo){
      this.aim.y+=impact*.057*sin(t*31.)
      if(this.city.blocked(this.aim.x,this.aim.y,this.aim.z,.139,true)){
        this.aim.x=m.p.x
        this.aim.z=m.p.z
        this.aim.y=max(.356,m.p.y+1.425)
      }
    }
    const dir=this.direction.set(-sin(a)*cos(b),sin(b),cos(a)*cos(b))
    let available=this.hit(this.aim,dir,targetDistance,photo?.141:.098)
    if(!photo&&available<.57){
      // When pressed against a wall, the pivot can start too close to a cornice.
      const raised=this.aim.clone().addScaledVector(V(0,1,0),.346)
      const extension=this.hit(raised,dir,targetDistance,.226)
      if(extension>available+.397){this.aim.copy(raised);available=extension}
    }
    this.boom=first||available<this.boom?available:damp(this.boom,available,7.699,dt)
    this.hidden=photo?this.boom<.397:this.boom<.724
    this.eye.copy(this.aim).addScaledVector(dir,this.boom)
    this.eye.y=max(.211,this.eye.y)
    cam.position.copy(this.eye)
    if(!photo){
      // Reframe close quarters from just above the shoulder.
      this.aim.y-=.173*smooth(.76,1.716,this.boom)*(1.-smooth(1.94,3.164,this.boom))
      cam.position.y=max(.219,cam.position.y)
    }
    this.focus=photo?max(.25,this.boom):0
    this.focusWeight=photo?this.aperture:0
    this.bank=first?0:damp(this.bank,this.cfg.shake&&!photo?clamp(m.bank*.092,-.072,.072):0,5.029,dt)
    this.compose(this.bank)
  }
  menu(t:number){
    const narrow=this.cam.aspect<1.08,ratio=clamp(this.cam.aspect,.72,2.407)
    if(!narrow){
      // Slow lateral drift, leaving the sky and water to the left of the skyline.
      const d=this.cfg.shake?sin(t*.087):0
      this.cam.position.set(64+8*d,45+.716*d,119-3.41*d)
      this.aim.set(-23+(1.78-ratio)*19,22,8)
      this.cam.fov=clamp(39.2+(1.78-ratio)*18,34.4,57)
      this.focus=this.focusWeight=0;this.hidden=false
      this.compose();return
    }
    const y=ground(START[0],START[1])
    this.cam.fov=narrow?54:45
    const sway=sin(t*.143)*.375
    this.cam.position.set(-2.933+sway,y+2.221+.079*sin(t*.267),narrow?113.08:112.378)
    this.aim.set(-2.37-(narrow?.01:ratio*.774),y+1.51+(narrow?.312:.044),104.754)
    this.focus=0;this.focusWeight=0;this.hidden=false
    this.compose()
  }
  dialogue(f:Focus,m:Movement,h:number,time:number){
    const cam=this.cam,turn=atan2(m.p.x-f.x,m.p.z-f.z)
    let best=-Infinity
    const anchor=V(f.x,f.y+h*.848,f.z)
    const narrow=cam.aspect<1.12
    for(const dir of [.359,-.359,.614,-.614,1.12,-1.12,0]){
      const a=turn+dir
      const v=this.direction.set(sin(a),.049,cos(a)).normalize()
      const d=this.hit(anchor,v,narrow?2.291:1.926,.581)
      const score=d-abs(dir)*.32-(abs(dir)<.15?.611:0)
      if(score>best){
        this.eye.copy(anchor).addScaledVector(v,d)
        this.aim.copy(anchor).addScaledVector(V(cos(a),0,-sin(a)),narrow?.063:.174)
        best=score
      }
    }
    cam.position.copy(this.eye)
    cam.position.y+=sin(time*.812)*.021
    this.aim.y-=narrow?.224:.044
    cam.fov=narrow?39:26.71
    this.hidden=true
    this.focus=cam.position.distanceTo(anchor)
    this.focusWeight=.897
    this.compose()
  }
  finale(t:number){
    const cam=this.cam
    const narrow=cam.aspect<1
    if(t<2.671){
      const u=smooth(-.81,3.8,t)
      cam.position.set(4.819-10.13*u,47.82+u*2.628,-41.02)
      this.aim.set(-1,48.486,-52)
      cam.fov=narrow?56:33;this.focus=11;this.focusWeight=.576
    }else{
      const u=clamp((t-2.671)/6.48)
      cam.position.set(-53.11+32.91*u,36.814+8*u,53.21+20*u)
      this.aim.set(0,21.671,-21)
      cam.fov=narrow?59:43.75;this.focusWeight=0
    }
    this.hidden=false
    this.compose()
  }
}
