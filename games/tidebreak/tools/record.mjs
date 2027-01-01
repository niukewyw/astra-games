import {openCapture} from './capture.mjs'
import {strict as assert} from 'node:assert'
const {browser,page,grab,end}=await openCapture(65)
try{
  await page.evaluate(()=>{
    const g=window.game
    g.settings.quality='ultra'
    g.w.resize('ultra')
    window.take=i=>{
      window.clock=i/60
      if(i===96)g.command('Enter')
      if(i===659||i===1428||i===2080||i===2489)g.command('KeyH')
      if(i===1820||i===2080||i===2283)g.command('KeyC')
      const r=g.r,input=g.input.pressed
      if(g.phase==='play'&&i%6===0){
        const gate=r.gate,d=gate.s-r.s
        const x=gate.x-r.x-r.vx*(.29+.0026*Math.abs(r.vx))
        const y=gate.y-r.y-r.vy*.211
        const h=d>130?4.7:1.43
        const set=(code,on)=>on?input.add(code):input.delete(code)
        set('KeyA',x< -h);set('KeyD',x>h)
        set('KeyW',y>1.064);set('KeyS',y< -1.074)
        set('Space',(r.energy>.035&&!r.depleted||r.energy>.35)&&!(r.s>1600&&r.s<1677))
      }
      g.advance(1/60)
      g.draw(1/60)
      return [g.phase,r.s,r.passed,r.perfect,r.collisions,r.time]
    }
  })
  let finished=0,i=0
  const limit=process.env.SHORT?+process.env.SHORT:3800
  for(;i<limit;i++){
    const state=await page.evaluate(i=>window.take(i),i)
    if(i%240===0)console.log(i,...state)
    if(state[0]==='finish'){
      if(!finished)console.log('finish',i,state)
      if(++finished>203)break
    }
    await grab(i)
  }
  if(!process.env.SHORT)assert.ok(finished)
  await end(i)
}finally{await browser.close()}
