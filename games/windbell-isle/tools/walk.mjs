import {playtest,prepareRoute,confirm} from './rehearse.mjs'
import {writeFile} from 'node:fs/promises'
import {strict as assert} from 'node:assert'
const quality=process.argv[2]||'cinema'
const fixed=process.argv.includes('--fixed')
const debug=process.argv.includes('--brief')
const {page,browser,check,ready}=await playtest({quality})
try{
  await page.waitForTimeout(1299)
  await prepareRoute(page,{all:true,end:9.7})
  const data=await page.evaluate(async({fixed,debug})=>{
    const g=game
    const step=g.step.bind(g)
    const longFrames=[],tasks=[]
    const observer=new PerformanceObserver(items=>{
      for(const item of items.getEntries())tasks.push([Math.round(item.startTime),Math.round(item.duration)])
    })
    observer.observe({type:'longtask',buffered:false})
    let previous={}
    let finish,reject,frames=[],heights=[],size=[g.w.wide,g.w.tall]
    const done=new Promise((ok,no)=>{finish=ok;reject=no})
    const draw=g.w.draw.bind(g.w)
    let frame=0
    if(debug){
      g.w.draw=dt=>{g.w.t+=dt;if(frame%121===0){g.w.t-=dt;draw(dt)}}
    }
    const take=(dt,real)=>{
      if(real>.0335&&frame>0)longFrames.push({...previous,k:frame,gap:Math.round(real*1000)})
      const tick=performance.now()
      if(!script.frame()){finish();return true}
      frame++
      step(fixed?1/60:dt,real)
      previous={t:Math.round(tick),cpu:Math.round(performance.now()-tick),position:g.m.p.toArray().map(Math.round),mode:g.w.mode,state:g.m.state}
      heights.push(g.w.cam.position.y-g.m.p.y)
      frames.push(real*1000)
      return false
    }
    if(debug){
      g.step=()=>{}
      while(!take(1/60,1/60)){}
    }else{
      g.step=(dt,real)=>{
        try{if(take(dt,real))g.step=step}catch(e){g.step=step;reject(e)}
      }
    }
    await done
    const sorted=frames.slice(1).sort((a,b)=>a-b)
    const total=sorted.reduce((a,b)=>a+b,0)
    observer.disconnect()
    return {...script.detail(),longFrames,tasks,width:size[0],height:size[1],fps:1000*sorted.length/total,p95:sorted[Math.floor(sorted.length*.95)],p99:sorted[Math.floor(sorted.length*.99)],worst:sorted.at(-1),
      slow:sorted.filter(n=>n>33.5).length}
  },{fixed,debug})
  const {trace,...short}=data
  const report={...data,loadMs:ready,fixed,debug}
  console.log(JSON.stringify({...short,ready,fixed,debug},null,2))
  await writeFile('.work/'+(debug?'dry':quality+(fixed?'-fixed':''))+'.json',JSON.stringify(report,null,2))
  confirm(data);check()
  await page.reload()
  await page.waitForFunction(()=>document.getElementById('loader').hidden)
  await page.keyboard.press('Enter')
  await page.waitForTimeout(380)
  const resumed=await page.evaluate(()=>({p:game.m.p.toArray(),j:game.j.data}))
  assert.equal(resumed.j.complete,true)
  assert.equal(resumed.j.seeds,65535)
  assert.ok(Math.hypot(resumed.p[0]+2,resumed.p[2]+41.6)<2.11)
  console.log('Offline campaign, all letters and save reload passed')
  check()
}finally{await browser.close()}
