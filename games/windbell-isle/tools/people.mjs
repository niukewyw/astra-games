// Interaction reach, merchant side, pedestrian collisions, dialogue focus,
// pauses, route traversal and post-delivery lines on the actual town layout.
import {city,Movement,DT,topAt,gapAt} from './city.mjs'
import {strict as assert} from 'node:assert'
import {playtest} from './rehearse.mjs'

const members=city.population.members,walkers=city.population.walkers
const h=new Movement(city)
assert.equal(members.length,9);assert.equal(walkers.length,5)
for(const f of members){
  const d=f.info.stand?2.227:1.581
  const x=f.x+d*Math.sin(f.yaw),z=f.z+d*Math.cos(f.yaw)
  h.warp(x,z)
  assert.equal(city.j.nearby(h)?.label,f.label)
  assert.equal(city.blocked(x,h.p.y+.637,z,.26),false,f.label)
  if(f.info.stand){
    h.warp(f.x-1.02*Math.sin(f.yaw),f.z-1.02*Math.cos(f.yaw))
    assert.notEqual(city.j.nearby(h)?.label,f.label)
  }
}
// Sweep 84 s of free walking, then block the path from alternating sides.
// Include the return half of each route and the turn at its end.
let samples=0,minGap=10
for(const f of walkers){
  let max=f.distance,min=max,dx=Math.sin(f.yaw),dz=Math.cos(f.yaw)
  for(let i=0;i<120*94;i++){
    const oldY=f.y
    const step=i-120*84
    const side=Math.sin(step*DT*2.53)*.691
    f.step(DT,step<0?{x:0,y:45,z:0}:{x:f.x+dx*1.4+dz*side,z:f.z+dz*1.4-dx*side,y:f.y})
    min=Math.min(min,f.distance);max=Math.max(max,f.distance)
    assert.ok(Math.abs(f.y-oldY)<.204,f.label+' sudden vertical step')
    assert.ok(Math.abs(f.y-city.floor(f.x,f.z,f.y+.013,.001))<.019)
    for(const b of city.near(f.x,f.z)){
      if(b.y>f.y+1.84||topAt(b,f.x,f.z)<f.y+.27)continue
      minGap=Math.min(minGap,gapAt(b,f.x,f.z))
      assert.ok(minGap>.251,f.label+' hit '+b.tag)
    }
    samples++
  }
  const [x,z,u,v]=f.info.walk
  assert.ok(min<=.01&&max>=Math.hypot(x-u,z-v)-.01,f.label+' route')
}
console.log('Town walk',samples,'steps, min horizontal clearance',minGap.toFixed(3))
if(!process.argv.includes('--browser'))process.exit(0)
const {browser,page,check}=await playtest({width:1366,height:768})
try{
  await page.evaluate(()=>{window.requestAnimationFrame=()=>0})
  await page.waitForTimeout(99)
  const people=await page.evaluate(()=>{
    const g=window.game,w=g.w,{members}=g.j.population
    g.action('enter')
    const results=[]
    for(const completed of [false,true]){
      // Check both states inside a throwaway profile.
      g.j.data.complete=completed
      for(const f of members){
        const d=f.info.stand?2.267:1.583
        g.m.warp(f.x+d*Math.sin(f.yaw),f.z+d*Math.cos(f.yaw))
        w.view(-f.yaw)
        const before=members.map(m=>[m.x,m.z])
        g.action('act')
        if(g.story?.who!==f.index||g.story.lines[0]!==f.info[completed?'returning':'reply'])throw Error('Dialogue '+f.label)
        for(let k=0;k<4;k++)g.step(1/60)
        if(!w.objects.actors[f.index].root.visible||!w.rig.hidden)throw Error('Speaker '+f.label)
        if(before.some(([x,z],i)=>x!==members[i].x||z!==members[i].z))throw Error('NPC drift')
        results.push([f.label,g.story.lines[0],w.rig.focus])
        g.action('next')
        if(g.story||w.mode!=='play')throw Error('Return to play')
      }
    }
    return results
  })
  assert.equal(people.length,18)
  for(const [name,line,distance] of people)assert.ok(distance>1.25&&distance<3,name+' camera '+distance)
  assert.equal(new Set(people.map(row=>row[1])).size,people.length)
  check()
  console.log('All nine street dialogues before and after delivery passed.')
}finally{await browser.close()}
