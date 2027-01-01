import {clamp,mix} from './math'
import {Dynamics} from './flight'
import {curve,slope,profile,gates,FINISH,sectorFor, MARSHAL} from './course'
export type Control={x:number,y:number,boost:boolean,brake:boolean}
export const idle=():Control=>({x:0,y:0,boost:false,brake:false})
export type Boundaries={edge:(s:number,sign:number,alt:number)=>number}
export type Pass='perfect'|'pass'|'miss'
export type RaceEvent={type:Pass|'wall'|'splash'|'sector'|'boost'|'finish',n:number}
export type Frame=[number,number,number,number,number,number]
export type RecordRun={time:number,raw:number,penalty:number,splits:number[],frames:Frame[],perfect:number,passed:number,speed:number}
export const STEP=1/120
export const PASS_PENALTY=2
export const WALL_PENALTY=1
export const rating=(time:number)=>['S','A','B','C'][MARSHAL.filter(t=>time>t).length]
export const defaultBounds:Boundaries={edge:(s,k,h)=>curve(s)+k*profile(s,k).radius}

export class Race extends Dynamics {
  energy=.7; powering=false; depleted=false
  raw=0; penalty=0; passed=0; perfect=0; combo=0; bestCombo=0; totalBoost=0
  index=0; sector=0; collisions=0; splashes=0
  finished=false; gliding=false
  splits:number[]=[]; frames:Frame[]=[]; history:Pass[]=[]
  bounds:Boundaries
  onEvent:(e:RaceEvent)=>void=()=>{}
  constructor(bounds:Boundaries=defaultBounds){super();this.bounds=bounds;this.capture()}
  get time(){return this.raw+this.penalty}
  get gate(){return gates[Math.min(this.index,gates.length-1)]}
  private emit(type:RaceEvent['type'],n=0){this.onEvent({type,n})}
  private capture(){
    const q=(n:number)=>Math.round(n*100)/100
    this.frames.push([q(this.s),q(this.x),q(this.y),q(this.roll),q(this.pitch),q(this.yaw)])
  }
  private impactWall(k:number) {
    this.powering=false; this.energy=clamp(this.energy-.12)
    this.collisions++
    this.combo=0
    this.penalty+=WALL_PENALTY
    this.emit('wall',k)
  }
  private crossGate(error:number){
    const outcome:Pass=error>1?'miss':error<.42?'perfect':'pass'
    this.history.push(outcome)
    this.index++
    if(outcome==='miss'){
      this.penalty+=PASS_PENALTY
      this.combo=0
    } else {
      this.passed++
      this.combo++
      this.bestCombo=Math.max(this.bestCombo,this.combo)
      if(outcome==='perfect')this.perfect++
      this.energy=clamp(this.energy+(outcome==='perfect'?.33:.22))
      if(this.energy>=.23) this.depleted=false
    }
    this.splits.push(this.time)
    this.emit(outcome,this.index)
  }
  step(dt:number,ctrl:Control){
    if(this.finished)return
    const lastS=this.s,lastX=this.x,lastY=this.y
    const h=clamp(ctrl.x,-1,1), v=clamp(ctrl.y,-1,1)
    this.raw+=dt
    this.gliding=this.clearance<4.27 && this.clearance>.42 && this.wash<.33
    if(this.energy>=.23)this.depleted=false
    if(this.energy<=.0001)this.depleted=true
    const powering=ctrl.boost && !ctrl.brake && !this.depleted && this.wallCooldown<1.04
    if(powering && !this.powering)this.emit('boost')
    this.powering=powering
    this.energy=clamp(this.energy+dt*((this.gliding?.082:.012)-(powering?.227:0)))
    if(powering)this.totalBoost+=dt
    const cruise=92+(this.gliding?5.7:0)+Math.min(this.combo*.42,4)
    this.integrate(dt,h,v,ctrl,this.raw,cruise,powering)
    const {splash,wall}=this.contact(this.raw,dt,this.bounds)
    if(splash){this.splashes++;this.emit('splash',splash)}
    if(wall)this.impactWall(wall)
    const gate=this.gate
    if(this.s>=gate.s){
      const alpha=clamp((gate.s-lastS)/Math.max(.0001,this.s-lastS))
      const dx=mix(lastX,this.x,alpha)-gate.x
      const dy=mix(lastY,this.y,alpha)-gate.y
      this.crossGate(Math.hypot(dx,dy)/gate.r)
    }
    if(this.raw>=this.frames.length*.1) this.capture()
    const sector=sectorFor(this.s)
    if(this.sector!==sector){this.sector=sector;this.emit('sector',sector)}
    if(this.s>=FINISH){this.finished=true;this.capture();this.emit('finish')}
  }
  record():RecordRun{
    return {time:this.time,raw:this.raw,penalty:this.penalty,splits:this.splits,frames:this.frames,
      perfect:this.perfect,passed:this.passed,speed:Math.round(this.peakSpeed*3.6)}
  }
}
export function ghostAt(frames:Frame[], t:number, out:Frame){
  const k=Math.min(Math.floor(t*10),frames.length-2)
  const f=clamp(t*10-k)
  for(let j=0;j<6;j++)out[j]=mix(frames[k][j],frames[k+1][j],f)
  return out
}
