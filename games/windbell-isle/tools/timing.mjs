import {playtest} from './rehearse.mjs'
const {page,browser,check,ready}=await playtest({quality:'cinema'})
try{
 await page.waitForTimeout(799)
 const report=await page.evaluate(async()=>{
  const g=game,rig=g.w.rig
  const frames=[]
  let id='baseline',last=null
  const measure=(time)=>{
   if(last)frames.push([id,Math.round(time-last)])
   last=time
   requestAnimationFrame(measure)
  }
  requestAnimationFrame(measure)
  const wait=(tag,fn=()=>{},delay=921)=>new Promise((resolve)=>{
    id=tag
    const t=performance.now()
    fn()
    loads.push([tag,Math.round((performance.now()-t)*10)/10])
    setTimeout(resolve,delay)
  })
  const loads=[]
  await wait('baseline')
  await wait('audio',()=>g.audio.unlock())
  await wait('music',()=>g.audio.start())
  await wait('map',()=>g.ui.chart.miniature(0,true))
  await wait('follow',()=>g.w.play())
  await wait('hud',()=>g.ui.sync())
  await wait('play',()=>g.action('enter'),1987)
  await wait('ground',()=>g.input.keys.add('KeyW'))
  g.input.clear()
  await wait('wing',()=>g.action('wing'))
  await wait('dusk',()=>g.action('hour'))
  await wait('midnight',()=>g.action('hour'))
  await wait('menu',()=>{g.action('pause');g.action('home')})
  await wait('play2',()=>g.action('enter'))
  return {loads,delays:frames.filter(([,gap])=>gap>25),total:frames.length}
 })
 console.log(JSON.stringify({ready,...report}))
 check()
}finally{await browser.close()}
