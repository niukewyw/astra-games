import {Movement,city,describe,DT,still,sample} from './city.mjs'
import {course} from './route.mjs'
import {strict as assert} from 'node:assert'
const j=city.j,m=new Movement(city)
let clock=0
const log=(s)=>{if(!process.argv.includes('--silent'))console.log(clock.toFixed(2),s,describe(m))}
const game={j,m,talking:false}
const hz=60
const events=[]
m.stepEvent=(e,n)=>{if(e!=='stride'){events.push(e);log(e)}}
const all=!process.argv.includes('--main')
try{
  for(const f of course(game,{log,hz,all})){
    clock+=1/hz
    if(f.action==='act'){
      const which=j.nearby(m)
      game.talking=true
      m.yaw=Math.atan2(which.x-m.p.x,which.z-m.p.z);m.v.set(0,0,0)
      if(which.type==='bell')j.data.charge|=1<<which.index
      if(which.type==='npc')j.data.talked|=1<<which.index
      if(which.type==='end'&&j.count===3)j.data.complete=true
    }else if(f.action==='skip')game.talking=false
    if(!game.talking){
      const input={...still(),...f,drop:!!(f.drop||f.holdDrop)}
      for(let i=0;i<Math.round(1/(DT*hz));i++){
        m.step(DT,input);input.leap=false
      }
      j.check(m,(s,l)=>log((l?'letter ':'location ')+s))
    }
  }
  const missed=j.letters.filter((l,i)=>!(j.data.seeds&(1<<i))).map(l=>l.name)
  console.log(JSON.stringify({seconds:clock,bells:j.count,npc:j.data.talked,places:j.data.visited,seeds:j.leafCount,missed,events,complete:j.data.complete}))
  assert.equal(j.data.complete,true)
  if(all){assert.equal(j.leafCount,16);assert.equal(j.data.talked,15)}
}catch(e){
  console.log(e.message,clock.toFixed(2),describe(m),sample(m.p.x,m.p.z),city.near(m.p.x,m.p.z).filter(o=>Math.hypot(o.x-m.p.x,o.z-m.p.z)<1.428+Math.max(o.w,o.d)).map(o=>[o.tag,o.x,o.z]))
  process.exitCode=1
}
