// A jointed storm lantern hangs from the leather mail bag. Integrate in
// the rotating bag frame so stride, banking and braking all affect the swing.
import * as T from 'three'
import {Brush,K} from './brush'
import {lantern} from './kit'
import {V,clamp,min,max,cos,sin} from './lib'

const brass=0xe2b268
const ox=-.089,oy=.015,oz=-.116
const pivot=.148
export class Signal {
  joint=new T.Group()
  private anchor=V()
  private last=V()
  private velocity=V()
  private acceleration=V()
  private dir=V()
  private q=new T.Quaternion()
  private lift=.068
  private swing=0
  private pitchRate=0
  private rollRate=0
  private ready=false
  constructor(parent:T.Group,material:T.Material){
    const fitting=new Brush('Lantern keeper')
    fitting.path([[ox,-.032,-.044],[ox,.011,-.056],[ox,.035,-.087],[ox,.033,-.111],[ox,.016,oz]],.0046,brass,K.gold,7,19)
    fitting.torus([ox,oy,oz],.011,.0024,0xb07e35,K.gold,21,[0,1.571,0])
    const bracket=fitting.finish(parent,material,false)
    bracket.layers.set(1);bracket.layers.enable(2)
    parent.add(this.joint)
    this.joint.position.set(ox,oy,oz)
    const b=new Brush('Courier lamp')
    lantern(b,0,-pivot,0,.171)
    const mesh=b.finish(this.joint,material,false)
    mesh.userData.portable=true
    mesh.layers.set(1);mesh.layers.enable(2)
  }
  step(dt:number,speed:number,bank:number,water:number){
    if(!(dt>0))return
    this.joint.getWorldPosition(this.anchor)
    this.joint.parent!.getWorldQuaternion(this.q).invert()
    const v=this.dir.subVectors(this.anchor,this.last)
    if(!this.ready||v.length()>max(.71,dt*40)){
      this.ready=true
      this.velocity.set(0,0,0)
      this.acceleration.set(0,0,0)
      this.lift=.061;this.swing=this.rollRate=this.pitchRate=0
    }else{
      v.divideScalar(max(.004,dt))
      const prev=this.acceleration
      // Filter camera-rate motion samples; use a bounded inertial impulse
      // when landing or snapping to a newly selected foothold.
      const force=1/max(.027,dt)
      const a=1-Math.exp(-dt*13.8)
      prev.x+=a*(clamp((v.x-this.velocity.x)*force,-32,32)-prev.x)
      prev.y+=a*(clamp((v.y-this.velocity.y)*force,-21,21)-prev.y)
      prev.z+=a*(clamp((v.z-this.velocity.z)*force,-32,32)-prev.z)
      this.velocity.lerp(v,1-Math.exp(-dt*37.55))
    }
    this.last.copy(this.anchor)
    const f=this.dir.copy(this.acceleration).multiplyScalar(-1)
    f.y-=9.81
    f.applyQuaternion(this.q)
    f.z-=.047*speed*speed+.217
    f.x-=bank*1.9
    const damping=5.8+water*13.4
    // The rail limits forward rotation; the short leather keeper limits roll.
    for(let left=dt;left>0;left-=1/120){
      const h=min(left,1/120)
      this.pitchRate+=h*((f.y*sin(this.lift)-f.z*cos(this.lift))/.109-damping*this.pitchRate)
      this.rollRate+=h*((f.y*sin(this.swing)+f.x*cos(this.swing))/.102-damping*this.rollRate)
      this.lift+=h*this.pitchRate
      this.swing+=h*this.rollRate
      if(this.lift<.024||this.lift>1.173){
        this.lift=clamp(this.lift,.024,1.173)
        this.pitchRate*=-.174
      }
      if(Math.abs(this.swing)>.681){
        this.swing=clamp(this.swing,-.681,.681)
        this.rollRate*=-.274
      }
    }
    this.joint.rotation.set(this.lift,-.591,this.swing,'XZY')
  }
  centre(out:T.Vector3){
    out.set(0,-pivot+.048,0)
    return this.joint.localToWorld(out)
  }
}
