// Dynamics tests independent of the canvas and the RAF cadence.
import {build} from 'esbuild'
import {strict as assert} from 'node:assert'
const out=await build({entryPoints:['src/race.ts'],bundle:true,format:'esm',write:false})
const {Race,idle,STEP}=await import('data:text/javascript;base64,'+Buffer.from(out.outputFiles[0].contents).toString('base64'))
const test=(seconds,controls,setup={},bounds)=>{
  const r=Object.assign(new Race(bounds),setup)
  r.events=[]
  r.onEvent=e=>r.events.push({...e,raw:r.raw})
  for(let i=0;i<Math.round(seconds/STEP);i++){
    r.step(STEP,{...idle(),...controls})
    for(const k of ['x','y','s','vx','vy','speed','roll','attack','gForce','clearance','energy'])assert.ok(Number.isFinite(r[k]),k)
  }
  return r
}
const report={}
assert.equal(STEP,1/120)
const flat={edge:(_,sign)=>sign*1000}
const boost=test(2.15,{boost:true})
const cruise=test(2.15,{})
const brake=test(2.15,{brake:true})
assert.ok(boost.speed>cruise.speed+37&&brake.speed<cruise.speed-28)
assert.ok(boost.energy<cruise.energy-.39)
assert.deepEqual(boost.record(),test(2.15,{boost:true}).record())
const conflict=test(.7,{brake:true,boost:true})
assert.equal(conflict.powering,false)
report.speedKmh=[brake,cruise,boost].map(r=>Math.round(3.6*r.speed))
const up=test(.7,{y:1})
const down=test(.35,{y:-1})
assert.ok(up.y>12&&up.pitch>.14&&down.y<7&&down.pitch<-.083)
const ceiling=test(4,{y:1},{},flat)
assert.ok(ceiling.y<=44&&ceiling.y>41)
const low=test(1.11,{},{y:3.411,clearance:2.5},flat)
const high=test(1.11,{},{y:24},flat)
assert.ok(low.energy>high.energy+.062)
report.recovery=[low,high].map(r=>+r.energy.toFixed(3))
report.wingtips=[]
for(const sign of [-1,1]){
 const first=test(STEP,{x:sign},{},flat)
 const turn=test(.65,{x:sign},{},flat)
 assert.ok(Math.abs(first.roll)<.012&&-turn.roll*sign>.5&&turn.vx*sign>18)
 const shallow=test(STEP,{},{roll:.69*sign,speed:119,y:3.13,vy:-4},flat)
 assert.equal(shallow.splashes,1)
 assert.equal(shallow.splashSide,-sign)
 assert.ok(Math.abs(shallow.splashX)>4&&shallow.vy>0&&shallow.speed<116&&shallow.wet>.35)
 report.wingtips.push({roll:sign,contactX:+shallow.splashX.toFixed(2),retainedSpeed:+shallow.speed.toFixed(2)})
 const wall=test(STEP,{x:sign},{x:sign*18,vx:sign*41,speed:122},{edge:(_,s)=>s*21})
 assert.equal(wall.collisions,1)
 assert.equal(wall.penalty,1)
 assert.equal(wall.direction,sign)
 assert.ok(wall.speed<95&&wall.vx*sign<0)
}
const dip=test(.862,{y:-1},{y:3.66,vy:-5,speed:136},flat)
const marks=dip.events.filter(e=>e.type==='splash')
assert.ok(marks.length>=1)
for(let j=1;j<marks.length;j++)assert.ok(marks[j].raw-marks[j-1].raw>=.687)
const dry=test(.8,{boost:true},{energy:0})
assert.ok(dry.depleted&&!dry.powering&&dry.thrust===0)
console.log('Flight dynamics, contact direction and input replay passed\n'+JSON.stringify(report))
