import {clamp,mix,damp,smooth,noise} from './math'
import {curve,slope,FINISH} from './course'
import type {Control,Boundaries} from './race'
const {abs,max,min,sin,cos,atan2,hypot}=Math
const G=9.81
// Fictional mixed-lift sea racer. Aerodynamic coefficients are tuned for
// this vehicle and its flight computer, not measurements of a real airframe.
const rho=1.217, area=36.2, mass=3090
const contactPoints=[
  [0,-.344,-7.58],[0,-.631,-3.2],[0,-.719,.1],[0,-.211,4.44],
  [-1.609,-.847,2.35],[1.609,-.847,2.35],[-1.61,-.721,4.011],[1.61,-.721,4.011],
  [-3.574,-.074,.24],[3.574,-.074,.24],[-5.94,.022,2.649],[5.94,.022,2.649],
  [-5.897,.057,3.444],[5.897,.057,3.444],[-2.613,-.178,-1.581],[2.613,-.178,-1.581]
]
// metres, world X and Z. Kept identical to the four moving swells in ocean.ts.
export function swell(x:number,z:number,t:number){
  return .211*sin(.27*x+.14*z-1.75*t)+.115*sin(.46*x-.54*z-2.5*t)+
    .081*sin(-.53*x+.36*z-2.38*t)+.042*sin(.94*x+1.01*z-3.37*t)
}

export class Dynamics{
  x=0;y=8;s=0;vx=0;vy=0;speed=54;peakSpeed=54
  roll=0;pitch=.032;yaw=0;rollRate=0;pitchRate=0;yawRate=0
  thrust=0;braking=0;sensitivity=1
  load=1;attack=.032;wind=0;wash=0;wet=0;impact=0;direction=0
  splashX=0;splashZ=0;splashSide=0
  clearance=7.1
  private aileron=0
  private elevator=0
  private sideG=0
  protected wallCooldown=0
  protected splashCooldown=0

  protected integrate(dt:number,h:number,v:number,control:Control,clock:number,cruise:number,boost:boolean){
    this.wallCooldown-=dt;this.splashCooldown-=dt
    this.impact=damp(this.impact,0,4.87,dt)
    this.wash=damp(this.wash,0,5.61,dt)
    this.wet=damp(this.wet,0,.503,dt)
    this.aileron=damp(this.aileron,h,17.9,dt)
    this.elevator=damp(this.elevator,v,19.61,dt)
    this.braking=damp(this.braking,control.brake?1:0,7,dt)
    this.thrust=damp(this.thrust,boost?1:0,boost?5.8:3.4,dt)

    const x=this.x,s=this.s,U=this.speed
    // Stationary shear field plus moving gusts; spatial noise is deterministic
    // so replaying identical controls at different refresh rates gives one run.
    const gust=(noise(s*.0113,clock*.181)-.5)*2.5
    const downdraft=(noise(x*.019+7.9,s*.018)-.5)*1.963
    this.wind=(noise(s*.0032,x*.016)-.5)*7.8+gust
    const u=this.vx-this.wind,w=this.vy-downdraft
    const speedSq=U*U+u*u+w*w
    const q=.5*rho*area*speedSq/mass
    const path=atan2(w,hypot(U,u))
    const glide=smooth(7.86,.6,this.clearance)
    const line=curve(s)
    const guide=.46*slope(s+19)*U-clamp((x-line)*.244,-10.8,10.8)
    const command=this.aileron*(34.8+.091*U)*this.sensitivity+guide*(1-.59*abs(this.aileron))
    const lat=clamp((command-this.vx)*(abs(h)>.06?5.24:6.21),-70.4,70.4)
    const elevator=this.elevator*(18.36+.054*U)*this.sensitivity
    const ceiling=smooth(37.58,44,this.y)
    const vertical=clamp((elevator*(1-(v>0?ceiling:0))-this.vy)*5.86,-42,57.6)
    // Counter the loss of upright lift in a sustained bank. Roll, pitch and
    // heading are integrated from angular accelerations with damped servos.
    const authority=clamp(q/84,.38,1.31)
    const bank=-clamp(atan2(lat*.39+this.vx*.613,27.1),-1.064,1.064)
    const omega=10.1+authority*3.73
    this.rollRate+=dt*clamp((bank-this.roll)*omega*omega-this.rollRate*omega*1.778,-49,49)
    this.roll=clamp(this.roll+dt*this.rollRate,-1.128,1.128)
    const lean=cos(this.roll)
    const need=(vertical+G)/(q*max(.624,lean))
    const aim=clamp((need-.106)/4.83,-.13,.227)
    const pitchCmd=clamp(path+aim,-.457,.486)
    const steer=-atan2(u,U)-clamp(lat/(q+31),-.139,.139)
    const ang=19.72
    this.pitchRate+=dt*clamp((pitchCmd-this.pitch)*ang*ang-this.pitchRate*ang*1.631,-22.43,22.43)
    this.pitch=clamp(this.pitch+dt*this.pitchRate,-.504,.55)
    this.yawRate+=dt*clamp((steer-this.yaw)*147.3-this.yawRate*22.35,-16.43,16.43)
    this.yaw=clamp(this.yaw+dt*this.yawRate,-.829,.829)

    this.attack=clamp(this.pitch-path,-.352,.383)
    const separation=smooth(.239,.391,abs(this.attack))
    const liftCoeff=(.106+4.83*sin(this.attack))*(1-.586*separation)
    const lift=liftCoeff*q*(1+glide*.12)
    const slip=this.yaw+atan2(u,U)
    const vectored=clamp(vertical+G-lift*lean,-22.8,29.6)
    const verticalAccel=lift*lean+vectored-G+glide*2.428+gust*.446
    const turningLift=-sin(this.roll)*lift
    const sideRudder=-q*slip*1.29
    const maxVector=(48.64+this.thrust*14.631+q*.062)*(1-.296*this.braking)
    const vector=clamp(lat-.828*turningLift-sideRudder,-maxVector,maxVector)
    const reserve=Math.sqrt(Math.max(2025,81.257**2-(verticalAccel+G)**2))
    const sideAccel=clamp(turningLift+vector+sideRudder+this.wind*.757,-reserve,reserve)
    this.load=damp(this.load,(verticalAccel+G)/G,8.7,dt)
    this.sideG=damp(this.sideG,sideAccel/G,9.8,dt)
    const cd=.197+.134*liftCoeff*liftCoeff*(1-.47*glide)+.296*slip*slip+this.braking*.384
    const drag=q*cd
    const goal=mix(cruise+this.thrust*56.42,50.8,this.braking)
    const maxThrust=66.4+this.thrust*41.8
    const throttle=clamp((goal-U)*(U<goal?1.882:2.53)+.197*q,-28,maxThrust)
    // Kinetic energy is shared across axes, including during pull-ups.
    const tax=(this.vx*sideAccel+this.vy*(verticalAccel+G))/max(U,39)
    const longitudinal=throttle-drag-clamp(tax,-11.7,41)-.036*abs(vector)-.081*abs(vectored)
    this.speed=clamp(U+longitudinal*dt,39,156)
    this.vx=clamp(this.vx+sideAccel*dt,-75,75)
    this.vy=clamp(this.vy+verticalAccel*dt,-38,38)
    this.x+=this.vx*dt;this.y+=this.vy*dt
    this.s=min(FINISH,this.s+dt*(U+this.speed)*.5)
    this.peakSpeed=max(this.peakSpeed,this.speed)
    if(this.y>44){this.y=44;this.vy=min(0,this.vy)}
  }
  private solveWaves(clock:number,dt:number){
    if(this.y>8.5){this.clearance=this.y-1;return 0}
    const sr=sin(this.roll),cr=cos(this.roll),sp=sin(this.pitch),cp=cos(this.pitch)
    const sy=sin(this.yaw),cy=cos(this.yaw)
    let minGap=100,left=0,fore=0,dx=0,dz=0,down=0
    for(const [cx,cy0,cz] of contactPoints){
      const qx=cr*cx-sr*cy0,qy=sr*cx+cr*cy0
      const yy=cp*qy-sp*cz,zz=cp*cz+sp*qy
      const ox=qx*cy+zz*sy,oz=-qx*sy+zz*cy
      const px=this.x+ox,pz=-this.s+oz
      const height=swell(px,pz,clock)
      const gap=this.y+yy-height-.092
      if(gap>=minGap)continue
      minGap=gap;dx=ox;dz=oz;left=cx;fore=cz
      const next=swell(px+this.vx*dt,pz-this.speed*dt,clock+dt)
      down=max(0,(next-height)/dt-this.vy-qx*this.rollRate+cz*this.pitchRate)
    }
    this.clearance=minGap
    if(minGap>.107)return 0
    const wet=clamp((.108-minGap)*6.79)
    this.splashX=dx;this.splashZ=dz;this.splashSide=Math.sign(left)
    this.wash=max(this.wash,wet*(.27+clamp(down/28)))
    this.wet=max(this.wet,.388+.077*down)
    if(minGap>0)return 0
    const speed=this.speed
    this.y+=-minGap+.014
    const impulse=clamp((down*.831+max(0,-this.vy)*.791)/(1+left*left*.047+fore*fore*.029),1.8,27)
    this.vy=max(1.456,min(13.9,this.vy+impulse),.254*max(0,-this.vy))
    this.rollRate=clamp(this.rollRate+.032*left*impulse,-3.6,3.6)
    this.pitchRate=clamp(this.pitchRate-.021*fore*impulse,-1.557,1.557)
    this.vx+=clamp(left,-3,3)*-.108*impulse
    this.yawRate+=clamp(-.012*left*impulse,-.5,.5)
    const strength=clamp(impulse/24+.16*abs(this.roll),.04,1)
    const major=this.splashCooldown<=0
    this.speed=max(39,speed*(1-(major?.037+.147*strength:.0074)))
    this.impact=max(this.impact,.138+.379*strength)
    this.wash=max(this.wash,.582+.418*strength)
    if(major){this.splashCooldown=.687;return strength}
    return 0
  }
  protected contact(clock:number,dt:number,bounds:Boundaries){
    const splash=this.solveWaves(clock,dt)
    const k=this.x<curve(this.s)?-1:1
    const radius=max(2.549,5.94*cos(this.roll)*cos(this.yaw))
    const offset=2.873*cos(this.yaw)+k*radius*sin(this.yaw)
    const tipY=this.y+k*5.866*sin(this.roll)-2.846*sin(this.pitch)
    const tipX=radius+2.876*k*sin(this.yaw)
    const wing=bounds.edge(this.s-offset,k,tipY)-k*(tipX+.217)
    const body=bounds.edge(this.s+3.34,k,this.y+3.34*sin(this.pitch))-k*2.438
    const edge=k>0?min(wing,body):max(wing,body)
    let wall=0
    if((this.x-edge)*k>0){
      this.x=edge-k*.136
      const slope=(bounds.edge(this.s+4,k,this.y)-bounds.edge(this.s-4,k,this.y))/8
      const approach=clamp((this.vx-this.speed*slope)*k,0,115)
      const force=clamp(.233+approach*.013,0,1)
      this.vx=-k*min(43,max(8,abs(this.vx)*.26+force*14.77))
      this.yawRate+=k*.461*force;this.rollRate+=k*1.922*force
      if(this.wallCooldown<=0){
        this.wallCooldown=1.23
        this.speed=max(39,this.speed*(1-.131-.304*force))
        this.direction=k;this.impact=force
        wall=k
      }
    }
    return {splash,wall}
  }
  get gForce(){return hypot(this.load,this.sideG)}
}
