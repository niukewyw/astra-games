import {chromium} from 'playwright-core'
import {pathToFileURL} from 'node:url'
import {writeFile,mkdir} from 'node:fs/promises'
import {strict as assert} from 'node:assert'
const mode=process.argv[2]||'auto'
const [width,height]=(process.env.VIEW||'1920x1080').split('x').map(Number)
const browser=await chromium.launch({channel:process.env.BROWSER||'msedge',headless:true,
  args:['--enable-gpu','--ignore-gpu-blocklist',...(process.platform==='win32'?['--use-angle=d3d11']:[])]})
try{
 const page=await browser.newPage({viewport:{width,height},offline:true})
 const errors=[]
 page.on('console',m=>{if(['warning','error'].includes(m.type()))errors.push(m.text().slice(0,800))})
 page.on('pageerror',e=>errors.push(e.message))
 page.setDefaultTimeout(16000)
 await mkdir('.work/lap',{recursive:true})
 await page.goto(pathToFileURL('.work/qa.html').href)
 await page.waitForFunction(()=>window.game&&document.getElementById('loader').hidden)
 await page.locator('#homeScreen [data-action=settings]').click()
 await page.selectOption('#quality',mode)
 await page.keyboard.press('Escape')
 await page.click('#launch')
 // Exercise digital controls with 100 ms decisions. No writes to physics or race state.
 await page.evaluate(()=>{
   const g=window.game
   const times=[],events=[],route=[],frames=[]
   let last=0,lastInput=-10,next=0
   const marks=[360,803,1500,1850,2315,2550,2720,3120,3628,4160,4530,4785,5300,5800,6120]
   const input=g.input.pressed
   const set=(code,active)=>active?input.add(code):input.delete(code)
   const current=g.r.onEvent
   g.r.onEvent=e=>{
     if(e.type!=='boost')events.push([e.type,g.r.s.toFixed(2),g.r.x.toFixed(2),g.r.y.toFixed(2)])
     current(e)
   }
   window.measurement={times,route,frames,events,marks,shot:-1}
   function steer(now){
     const r=g.r
     if(g.phase==='finish'){
       window.measurement.done=true
       return
     }
     if(g.phase==='play'){
       if(last&&r.raw>.55)times.push(now-last)
       last=now
       if(r.raw-lastInput>.0999){
         const gate=r.gate
         const d=gate.s-r.s
         const x=gate.x-r.x-r.vx*(.29+.0026*Math.abs(r.vx))
         const y=gate.y-r.y-r.vy*.211
         const margin=d>130?4.7:1.43
         set('KeyA',x< -margin);set('KeyD',x>margin)
         set('KeyW',y<-.94?false:y>1.064)
         set('KeyS',y< -1.074)
         set('Space',(r.energy>.035&&!r.depleted||r.energy>.35)&&!(r.s>1600&&r.s<1677))
         route.push([r.raw,r.s,r.x,r.y,r.index,r.energy,r.vx,r.vy,g.w.level,g.w.renderer.info.render.calls,g.w.renderer.info.render.triangles])
         if(next<marks.length&&r.s>=marks[next])window.measurement.shot=next++
         lastInput=r.raw
       }
     }
     requestAnimationFrame(steer)
   }
   requestAnimationFrame(steer)
 })
 const start=Date.now()
 let prev=-1
 while(Date.now()-start<132000){
   const {shot,done,marks}=await page.evaluate(()=>{const {shot,done,marks}=window.measurement;return {shot,marks,done}})
   if(done)break
   if(shot>prev){
     prev=shot
     await page.screenshot({path:'.work/lap/'+marks[shot]+'.jpg',quality:95})
   }
   await page.waitForTimeout(185)
 }
 await page.waitForFunction(()=>window.game.phase==='finish')
 await page.waitForTimeout(3000)
 await page.screenshot({path:'.work/lap/report.jpg',quality:96})
 const results=await page.evaluate(()=>{
   const m=window.measurement,g=window.game,r=g.r
   const gl=g.w.renderer.getContext(),debug=gl.getExtension('WEBGL_debug_renderer_info')
   const gpu=debug?gl.getParameter(debug.UNMASKED_RENDERER_WEBGL):'unavailable'
   const frames=m.times.slice().sort((a,b)=>a-b)
   const percentile=t=>frames[Math.floor(t*frames.length)]
   return {
     gpu,size:[g.w.actualWidth,g.w.actualHeight],level:g.w.level,frames:frames.length,
     averageFPS:1000*frames.length/frames.reduce((a,b)=>a+b,0),p50:percentile(.5),p95:percentile(.95),p99:percentile(.99),
     slowFrames:frames.filter(x=>x>33.5).length,passed:r.passed,perfect:r.perfect,penalty:r.penalty,collisions:r.collisions,
     raw:r.raw,time:r.time,peak:r.peakSpeed*3.6,record:JSON.parse(localStorage.getItem('tidebreak.v1.record')).time,
     summary:document.querySelector('#finishScreen').innerText,trace:m
   }
 })
 results.errors=errors
 await writeFile('.work/lap/'+mode+'.json',JSON.stringify(results))
 const {trace,...brief}=results
 console.log(brief)
 assert.equal(errors.length,0)
 assert.ok(results.passed>=22)
 assert.equal(results.time,results.record)
 await page.reload()
 await page.waitForFunction(()=>window.game&&document.getElementById('loader').hidden)
 assert.equal(await page.evaluate(()=>window.game.best?.time),results.time)
 await page.click('#launch')
 await page.waitForFunction(()=>window.game.phase==='play'&&window.game.r.s>430)
 await page.screenshot({path:'.work/lap/ghost.jpg',quality:95})
 assert.ok(await page.evaluate(()=>window.game.w.ghost.visible))
 console.log('Best lap restored. Ghost verified.')
}finally{await browser.close()}
