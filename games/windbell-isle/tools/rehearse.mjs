import {build} from 'esbuild'
import {chromium} from 'playwright-core'
import {pathToFileURL} from 'node:url'
import {resolve} from 'node:path'
import {strict as assert} from 'node:assert'

export async function playtest(setup={}){
  const {width=1920,height=1080,touch=false,qa=true,quality='cinema'}=setup
  const browser=await chromium.launch({channel:process.env.BROWSER||'msedge',headless:true,
    args:['--enable-gpu','--ignore-gpu-blocklist',...(process.platform==='win32'?['--use-angle=d3d11']:[])]})
  try{
    const page=await browser.newPage({viewport:{width,height},hasTouch:touch,acceptDownloads:true,offline:true})
    const errors=[],requests=[]
    page.on('pageerror',err=>{console.error(err);errors.push(err.message.slice(0,600))})
    page.on('console',m=>{
      if(m.type()==='error'){console.log(m.text().slice(0,230));errors.push(m.text().slice(0,1800))}
      if(m.type()==='log')console.log(m.text().slice(0,240))
    })
    page.on('request',r=>{if(r.url().startsWith('http'))requests.push(r.url())})
    await page.addInitScript(q=>{try{if(!localStorage.getItem('windbell.v2.settings'))localStorage.setItem('windbell.v2.settings',JSON.stringify({quality:q}))}catch{}},quality)
    const start=Date.now()
    await page.goto(pathToFileURL(resolve(qa?'.work/qa.html':'index.html')).href)
    await page.waitForFunction(()=>document.getElementById('loader')?.hidden,undefined,{timeout:70000})
    const ready=Date.now()-start
    const check=()=>{
      assert.deepEqual(errors,[])
      assert.deepEqual(requests,[])
    }
    return {browser,page,errors,requests,ready,check}
  }catch(e){await browser.close();throw e}
}

export async function prepareRoute(page,opt={}){
  const driver=await build({entryPoints:['tools/route.mjs'],format:'iife',globalName:'Pilot',bundle:true,write:false,charset:'utf8',platform:'browser'})
  await page.addScriptTag({content:driver.outputFiles[0].text})
  return page.evaluate(settings=>{
    const {course,angle}=Pilot
    const g=window.game
    const {w,m,j}=g
    const fps=settings.hz||60
    const log=[]
    const stamp=(tag)=>log.push([k/fps,tag,m.state,...m.p.toArray(),m.stamina])
    const run=course(g,{...settings,hz:fps,log:stamp})
    const states={},events={}
    const notify=m.stepEvent
    const serial=[]
    let k=0
    const press=(code,on)=>document.body.dispatchEvent(new KeyboardEvent(on?'keydown':'keyup',{code,key:code,bubbles:true,cancelable:true}))
    const key=code=>{press(code,true);press(code,false)}
    const held=new Set()
    function hold(code,on){
      if(on&&!held.has(code)){held.add(code);press(code,true)}
      else if(!on&&held.has(code)){held.delete(code);press(code,false)}
    }
    let aim=0
    m.stepEvent=(e,n)=>{
      events[e]=(events[e]||0)+1
      if(e!=='stride'&&e!=='swim')stamp(e)
      notify(e,n)
    }
    if(settings.startGame!==false)key('Enter')
    const script={
      log,states,events,serial,press,key,
      frame(){
        let step
        try{step=run.next()}catch(e){
          throw new Error(e.message+' at '+k/fps+'s. '+m.state+' '+m.p.toArray().join(',')+'\n'+JSON.stringify(log.slice(-5)))
        }
        k++
        if(step.done)return false
        const i=step.value
        if(i.action)key(({act:'KeyE',skip:'Escape',next:'Enter'})[i.action])
        const h=i.heading??w.rig.heading,p=i.pitch??w.rig.pitch
        w.rig.turn(angle(h-w.rig.heading),p-w.rig.pitch)
        hold('KeyW',!!i.z);hold('ShiftLeft',!!i.dash)
        hold('KeyX',!!(i.drop||i.holdDrop))
        hold('Space',!!(i.leap||i.hold))
        states[m.state]=(states[m.state]||0)+1
        const snap={k,m:m.state,mode:w.mode}
        serial.push(snap)
        return true
      },
      detail(){
        return {frames:k,seconds:k/fps,bells:j.count,notes:j.leafCount,met:j.data.talked,visited:j.data.visited,done:j.data.complete,
          state:w.mode,events,states,position:m.p.toArray(),save:j.saveOK,level:w.tier,quality:w.setting.quality,trace:log}
      }
    }
    window.script=script
    return true
  },opt)
}
export function confirm(data,all=true){
  assert.equal(data.done,true)
  assert.equal(data.bells,3)
  assert.equal(data.visited,127)
  if(all){
    assert.equal(data.notes,16)
    assert.equal(data.met,15)
  }
  assert.ok(data.events.chute>=1&&data.events.grasp>=1)
  assert.equal(data.save,true)
}
