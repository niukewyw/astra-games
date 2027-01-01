// Pose the aircraft by flying the same controls used for the video.
// The saved images are rendered by the game's own photo mode.
import {openCapture} from './capture.mjs'
import {mkdir,writeFile} from 'node:fs/promises'
import {strict as assert} from 'node:assert'

const proof=process.argv.includes('--proof')
const only=process.argv.find(n=>n.startsWith('--select='))?.slice(9).split(',')
const dir=proof?'.work/proofs':'预览'
await mkdir(dir,{recursive:true})
const {page,browser}=await openCapture(65,proof?1024:1920,proof?576:1080)
try{
  await page.evaluate(()=>{
    const g=window.game,w=g.w
    g.settings.quality='ultra';w.resize('ultra')
    const film=w.film.render.bind(w.film),mirror=w.sea.reflect.bind(w.sea)
    let capture=true
    w.film.render=(...a)=>{if(capture)film(...a)}
    w.sea.reflect=(...a)=>{if(capture)mirror(...a)}
    window.flight=({s,livery,settings,low,proof})=>{
      w.photo=false
      g.settings.livery=livery
      g.start()
      w.clock=2.9
      let i=0
      const r=g.r,keys=g.input.pressed
      capture=false
      for(;i<3090&&r.s<s;i++){
        window.clock=i/60
        if(g.phase==='play'&&i%6===0){
          const gate=r.gate,d=gate.s-r.s
          const x=gate.x-r.x-r.vx*(.29+.0026*Math.abs(r.vx))
          const y=(low&&r.s>s-145?2.727:gate.y)-r.y-r.vy*.211
          const h=d>130?4.7:1.43
          const set=(code,on)=>on?keys.add(code):keys.delete(code)
          set('KeyA',x< -h);set('KeyD',x>h)
          set('KeyW',y>1.064);set('KeyS',y< -1.074)
          set('Space',(r.energy>.035&&!r.depleted||r.energy>.35)&&!(r.s>1600&&r.s<1677))
        }
        g.advance(1/60)
        if(r.s>s-160)g.draw(1/60)
        else w.clock+=1/60
      }
      g.command('KeyP')
      const [yaw,pitch,radius,angle,aperture,tilt=0,x=0,y=0,gates=false]=settings
      Object.assign(w,{yaw,pitch,radius})
      Object.assign(w.lens,{angle,aperture,tilt,x,y,gates})
      capture=true
      let pixels
      const store=c=>{pixels=[c.width,c.height,c.toDataURL('image/jpeg',proof?.914:.965).split(',')[1]]}
      if(proof){g.draw(0);store(w.renderer.domElement)}
      else w.still(()=>g.draw(0),store)
      return [pixels,[r.s,r.y,r.roll,r.speed].map(n=>+n.toFixed(2)),w.photo,r.collisions]
    }
  })
  async function still(name,s,livery,settings,low=false){
    if(only&&!only.includes(name))return
    const [[w,h,data],state,photo,hits]=await page.evaluate(q=>window.flight(q),{s,livery,settings,low,proof})
    assert.equal(photo,true);assert.equal(hits,0)
    assert.deepEqual([w,h],proof?[1024,576]:[3840,2160])
    const buf=Buffer.from(data,'base64')
    assert.ok(buf.length>w*h*.04)
    await writeFile(dir+'/'+(proof?'':'掠潮-')+name+'.jpg',buf)
    console.log(name,state.join(' '))
  }
  await still('日珥',281,0,[-2.476,.284,16.512,37,53,-6,.077,-.164],true)
  await still('深潜',781,1,[2.201,.16,18.92,34,57,-4,-.127,-.048])
  await still('极昼',4365,2,[-.671,.223,18.96,36,41,7,-.041,-.213])
  await still('折光',1681,0,[.171,.102,16.241,41,18,-1,.042,.064],true)
  if(proof){
    await still('巡弋',406,2,[-1.167,.31,18.22,32,31,-6,-.141,.062])
    await still('尾焰',1175,0,[.346,.228,11.171,39,58,7,.083,-.117])
    await still('浮光',4238,1,[2.689,.431,17.93,36,42,0,.061,-.221],true)
    await still('破浪',1681,0,[.171,.102,15.263,42,18,-1,.032,-.168],true)
  }
}finally{await browser.close()}
