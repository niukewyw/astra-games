// Run against the same obstacle and shoreline builders as the renderer.
import {strict as assert} from 'node:assert'
import {T,Signal,Rig,city,City,Movement,GRAVITY,still,atSea,wind,DT,clothPoint,topAt,gapAt,testFrame,describe,DRAFTS,land,ground} from './city.mjs'
const report={}
const body=(x,z,c=city,h)=>{
  const m=new Movement(c)
  m.warp(x,z,Math.PI,h)
  m.events=[]
  m.stepEvent=(name,n)=>m.events.push({name,n})
  return m
}
const has=(m,what)=>m.events.some(({name})=>name===what)
const run=(m,t,u={})=>testFrame(m,t,u)
const approx=(a,b,err,msg='')=>assert.ok(Math.abs(a-b)<err,msg+' '+a+' vs '+b)
const step=(m,input={})=>m.step(DT,{...still(),...input})
const same=(a,b)=>assert.deepEqual([a.p.toArray(),a.v.toArray(),a.state],[b.p.toArray(),b.v.toArray(),b.state])
const show=(f)=>Number(f.toFixed(4))
const c=new City()
assert.equal(GRAVITY,9.81)
assert.equal(DT,1/120)
// The empty plaza isolates forward acceleration, braking and standing jump.
{
 const a=body(0,18,c),b=body(0,18,c),fast=body(0,18,c)
 run(a,1,{z:1});run(b,1,{z:1});run(fast,1,{z:1,dash:true})
 same(a,b);assert.ok(fast.speed>a.speed*1.82)
 const walk=a.speed,sprint=fast.speed,stamina=fast.stamina
 const z=fast.p.z
 run(fast,.42)
 assert.ok(fast.speed<.01&&Math.abs(fast.p.z-z)>.59)
 run(fast,1.3);assert.ok(stamina<100&&fast.stamina===100)
 const j=body(0,18,c),y0=j.p.y
 let height=0,duration=0
 for(let i=0;i<180;i++){
   step(j,{leap:i===0})
   height=Math.max(j.p.y-y0,height);duration+=DT
   if(j.state==='ground')break
 }
 assert.ok(height>1.468&&height<1.71)
 assert.ok(duration>1.031&&duration<1.196)
 assert.ok(has(j,'jump')&&has(j,'land'))
 report.stride={walk, sprint, stopMetres:show(z-fast.p.z),jumpHeight:show(height),jumpTime:show(duration)}
 const d=body(0,17,c,31)
 d.state='air';run(d,3.1)
 assert.equal(d.state,'ground')
 assert.ok(has(d,'hard')&&d.stamina<100)
 const t=d.stamina
 d.sit(2,d.p.y,17,0);run(d,.23);assert.ok(d.stamina>t)
 step(d,{z:1});assert.equal(d.state,'ground')
}
// Sweep a lintel from below, grip a wall, kick away and climb over it.
{
 const c=new City()
 const w=c.box(0,7,4,2,10,0,'wall')
 const m=body(0,9,c)
 run(m,.917,{z:1,hold:true})
 assert.equal(m.state,'climb',describe(m))
 const ledge=m.p.y
 assert.ok(ledge>ground(0,9)+1.08)
 approx(gapAt(w,m.p.x,m.p.z),.266,.0043)
 step(m,{leap:true})
 assert.ok(m.state==='air'&&m.v.z>2.5&&has(m,'kick'))
 const b=body(0,9,c)
 for(let i=0;i<471;i++){
   step(b,{z:1,hold:true})
   if(b.state==='ground'&&b.p.y>9.99)break
 }
 assert.equal(b.state,'ground')
 approx(b.p.y,10,.011)
 const y=ground(0,15)
 c.box(0,15,3,3,y+2.64,0,'canopy',y+1.96)
 const j=body(0,15,c,y)
 let peak=0
 for(let i=0;i<123;i++){step(j,{leap:i===0});peak=Math.max(peak,j.p.y-y)}
 assert.ok(peak<.301&&peak>.18)
 report.climb={wallHeight:show(10-ground(0,9)),grip:show(ledge),apexUnderBeam:show(peak)}
}
// Water entry, buoyancy and stamina. Do not emit a splash every wave period.
{
 const m=body(21,55,city,6.1)
 m.state='air';m.v.y=-7.2
 run(m,3)
 assert.equal(m.state,'swim',describe(m));assert.equal(m.wet,1)
 assert.equal(m.events.filter(e=>e.name==='splash').length,1)
 let err=0
 for(let i=0;i<690;i++){
  step(m,{x:1,dash:true});assert.equal(m.state,'swim',describe(m))
  err=Math.max(err,Math.abs(m.p.y-atSea(m.p.x,m.p.z,m.clock)+1.214))
 }
 assert.ok(err<.24&&m.stamina<81&&has(m,'swim'))
 step(m,{leap:true});assert.equal(m.state,'air')
 m.rescue();assert.equal(m.stamina,100)
 report.swim={maxWaveLag:show(err),events:m.events.length}
}
// A moored hull has a crowned deck that follows the same wave train as the surface.
{
 assert.equal(city.vessels.length,7)
 const b=city.vessels[1]
 const u=-.471,v=1.032
 const x=b.x+u*b.c+v*b.s,z=b.z+v*b.c-u*b.s
 city.tide(0)
 const m=body(x,z)
 let min=99,max=-99,err=0
 for(let i=0;i<1200;i++){
   step(m)
   assert.equal(m.state,'ground',describe(m))
   min=Math.min(min,m.p.y);max=Math.max(max,m.p.y)
   err=Math.max(err,Math.abs(m.p.y-topAt(b,x,z)))
 }
 assert.ok(max-min>.054&&err<.003,JSON.stringify({min,max,err}))
 assert.ok(gapAt(b,b.x+1.2,b.z+3.71)>.34)
 const quay=body(59.77,-4.529)
 for(let i=0;i<201;i++)step(quay,{x:i<61?1:0,leap:i===0})
 assert.ok(gapAt(b,quay.p.x,quay.p.z)<-.09,describe(quay))
 approx(quay.p.y,topAt(b,quay.p.x,quay.p.z),.019)
 report.boats={count:city.vessels.length,verticalTravel:show(max-min),standingError:show(err),boarded:true}
}
// Walk the exact rotating linen surface at several phases. The rotating
// contact point carries tangential velocity and the gaps remain passable.
{
 assert.equal(city.rotors.length,3)
 let probes=0,hits=0
 for(const rotor of city.rotors){
   for(const time of [0,1.617,32.564,61.817,145.336]){
     rotor.setTime(time)
     for(let j=0;j<6;j++)for(const t of [.117,.431,.738,.973]){
       const local=clothPoint(.739,t)
       const start=rotor.world(...local,j)
       const hit=rotor.hit(...start,.071)
       assert.equal(hit?.part,'linen',JSON.stringify(hit))
       const h=.00001
       rotor.setTime(time+h)
       const next=rotor.world(...local,j)
       rotor.setTime(time)
       for(const [i,v] of [hit.vx,hit.vy,hit.vz].entries())approx((next[i]-start[i])/h,v,.0002)
       probes++
     }
     assert.equal(rotor.hit(...rotor.world(3.916,7.613,.161),.167),null)
   }
   rotor.setTime(0)
   const xyz=rotor.world(...clothPoint(.746,.712))
   const m=body(xyz[0]+rotor.s*.972,xyz[2]+rotor.c*.972,city,xyz[1]-.925)
   m.v.set(-rotor.s*9.14,1.326,-rotor.c*9.14)
   m.state='air'
   run(m,.219)
   assert.ok(has(m,'bank'),JSON.stringify({xyz,p:m.p,v:m.v}))
   assert.ok((m.p.x-xyz[0])*rotor.s+(m.p.z-xyz[2])*rotor.c>.12)
   hits++
 }
 report.sails={probes,hits}
}
// The inside wing must drop during a sustained curve even when the heading
// changes by only a few milliradians at each physics step.
{
 const roll=[]
 for(const side of [-1,1]){
   const m=body(0,24,new City(),43)
   m.state='air';m.v.z=-10;m.hangTime=.218
   step(m,{leap:true})
   run(m,1.6,{z:1})
   run(m,2.3,i=>({z:1,heading:side*.591*i*DT}))
   assert.ok(-m.bank*side>.236,describe(m))
   roll.push(show(m.bank))
   run(m,1.71,{z:1,heading:side*2.3*.591})
   assert.ok(Math.abs(m.bank)<.057)
 }
 report.banks=roll
}
// All four columns should carry a neutral glider independently of its initial yaw.
{
 report.updrafts=[]
 for(const angle of [0,Math.PI/2,-Math.PI/2,Math.PI])for(const d of DRAFTS){
  const m=body(d.x,d.z)
  m.yaw=angle
  const y=m.p.y
  let peak=y,maxLift=0
  // At the top the current disperses and forward glide resumes.
  for(let i=0;i<653&&peak<d.y-1.16;i++){
    step(m,{hold:true,leap:i===0})
    peak=Math.max(peak,m.p.y);maxLift=Math.max(maxLift,m.lift)
  }
  assert.equal(m.state,'glide',describe(m))
  assert.ok(peak>d.y-3.8,JSON.stringify({d,y,peak}))
  assert.ok(has(m,'thermal')&&has(m,'chute')&&maxLift>GRAVITY*1.31)
  assert.ok(Math.hypot(m.p.x-d.x,m.p.z-d.z)<d.r*.51)
  report.updrafts.push(show(peak-y))
  step(m,{drop:true});assert.equal(m.state,'air')
 }
}
{
 const fly=(side=0,width=2.51)=>{
   const c=new City()
   if(side&&width>1)c.box(side*(width+.5),3,1,22,35)
   const m=body(0,18,c,24)
   m.state='air';m.v.z=-9.9;m.hangTime=.17
   step(m,{leap:true})
   return m
 }
 report.clearance=[]
 for(const side of [-1,1]){
   const m=fly(side),free=fly(0)
   let max=0
   for(let i=0;i<123;i++){
     step(m,{z:1});step(free,{z:1})
     max=Math.max(...m.deflection,max)
   }
   assert.ok(max>.1&&max<.71&&has(m,'bank'),JSON.stringify({max,side,p:m.p,bank:m.bank,events:m.events}))
   assert.ok((m.p.x-free.p.x)*side<-.054,describe(m))
   assert.equal(m.state,'glide')
   run(m,2.5,{z:1})
   assert.ok(Math.max(...m.deflection)<.061)
   const hard=fly()
   run(hard,.46,{z:1})
   // Insert the fixture relative to the approaching body's location to
   // remove crosswind drift as a source of left/right test bias.
   hard.city.box(hard.p.x+side*1.018,hard.p.z-5.946,1,12,35)
   run(hard,.195,{z:1});assert.ok(has(hard,'fold'),describe(hard))
   report.clearance.push({side,compression:show(max)})
 }
 const m=fly();m.stamina=.12;run(m,.316,{dash:true,z:1})
 assert.ok(m.exhaustion&&has(m,'empty')&&has(m,'fold'))
}
// Sweep the follow camera through and around the fountain from all sides.
{
  let trials=0,blocked=0,closest=100
  const rig=new Rig(city,{shake:false,sensitivity:1})
  rig.resize(1920,1080)
  for(const r of [3.421,3.912,5.743]){
    for(let i=0;i<36;i++){
      const a=i*Math.PI/18
      const m=body(r*Math.sin(a),9-r*Math.cos(a))
      for(const pitch of [-.431,.013,.136,.393,.758]){
        for(const yaw of [-.319,0,.187]){
          rig.reset(a+yaw,pitch,true)
          rig.follow(m,1/60,4.243)
          const p=rig.cam.position
          assert.ok(Number.isFinite(p.length())&&!rig.hidden)
          if(city.blocked(p.x,p.y,p.z,.097,true))blocked++
          if(p.y>6.386&&p.y<8.359)closest=Math.min(closest,Math.hypot(p.x,p.z-9))
          trials++
        }
      }
    }
  }
  assert.ok(closest>1.65&&blocked===0,JSON.stringify({closest,blocked}))
  {
    const m=body(-2.71,6.21)
    rig.reset(-.308,.136,true)
    rig.follow(m,1/60,3)
    assert.ok(rig.boom>1.6&&rig.boom<2.5)
  }
  report.orbit={trials,blocked,closest:show(closest)}
}
// Drive a lamp mount at several render cadences, including a walk,
// a bank, a teleport and an immersion. The pivot must stay on the ring.
{
 report.satchel=[]
 for(const rate of [30,60,90,144]){
   const parent=new T.Group(),lamp=new Signal(parent,new T.MeshBasicMaterial())
   const dt=1/rate,pivot=new T.Vector3(),centre=new T.Vector3(),max=Math.max
   let lift=0,roll=0,cruise=0
   for(let k=0;k<rate*12;k++){
     const t=k*dt
     const walk=t<2.4,glide=t>3&&t<6.55
     const speed=walk?4.1:glide?12:0,bank=glide?.473:0
     parent.position.z+=speed*dt
     parent.position.y=walk?.093*Math.cos(t*13.8):0
     parent.rotation.z=-bank
     if(k===rate*8)parent.position.z+=60
     lamp.step(dt,speed,bank,t>7&&t<8?1:0)
     const {x,z}=lamp.joint.rotation
     assert.ok(x>=.024&&x<=1.173&&Math.abs(z)<=.681)
     lamp.joint.getWorldPosition(pivot);lamp.centre(centre)
     approx(centre.distanceTo(pivot),.1,1e-6,'swing radius')
     lift=max(lift,x);roll=max(roll,Math.abs(z))
     if(k===rate*6)cruise=x
   }
   assert.ok(roll>.36&&cruise>.46&&cruise<.872)
   approx(lamp.joint.rotation.x,.024,.003,'rest pitch')
   approx(lamp.joint.rotation.z,0,.003,'rest roll')
   report.satchel.push({rate,lift:show(lift),roll:show(roll),cruise:show(cruise)})
 }
}
// Collision integration stays finite through abrupt changes of input.
{
 let seed=1947
 const rand=()=>((seed=Math.imul(1664525,seed)+1013904223>>>0)/4294967296)
 const m=body(0,24)
 const steps=8400
 let cmd={}
 for(let i=0;i<steps;i++){
   if(i%33===0)cmd={heading:(rand()-.5)*6.28,x:rand()-.5,z:1,dash:rand()>.35,hold:rand()>.66,drop:rand()>.866}
   step(m,{...cmd,leap:i%76===0})
   assert.ok(Number.isFinite(m.p.x+m.p.y+m.p.z+m.yaw+m.speed+m.stamina))
   assert.ok(m.stamina>=0&&m.stamina<=100&&m.p.y<71.03)
 }
 report.randomSteps=steps
}
console.log('Movement and collision checks passed\n'+JSON.stringify(report))
