import {chromium} from 'playwright-core'
import {build} from 'esbuild'
import {strict as assert} from 'node:assert'
import {pathToFileURL} from 'node:url'
import {mkdir,readFile} from 'node:fs/promises'
const bundle=await build({entryPoints:['src/race.ts'],bundle:true,format:'esm',write:false})
const {Race,idle,STEP,ghostAt,rating}=await import('data:text/javascript;base64,'+Buffer.from(bundle.outputFiles[0].contents).toString('base64'))
const fly=(decide)=>{
  const r=new Race()
  const events=[]
  r.onEvent=({type})=>events.push(type)
  for(let i=0;!r.finished&&i<200/STEP;i++){
    r.step(STEP,decide(r))
    assert.ok(r.energy>=0&&r.energy<=1&&r.y>=1.46&&r.y<=44.01)
    assert.ok(Number.isFinite(r.x+r.vx+r.y+r.s+r.time))
  }
  assert.ok(r.finished)
  assert.equal(r.s,6240)
  assert.equal(r.splits.length,24)
  assert.equal(events.at(-1),'finish')
  assert.equal(r.penalty,2*(24-r.passed)+r.collisions)
  assert.equal(r.history.filter(x=>x==='perfect').length,r.perfect)
  return {r,events}
}
const idleLap=fly(idle)
assert.ok(idleLap.r.passed<19)
const wall=fly(()=>({x:1,y:-1,brake:false,boost:true}))
assert.ok(wall.events.includes('wall')&&wall.events.includes('splash'))
const onCourse=fly(r=>{
  const x=r.gate.x-r.x-r.vx*.12, y=r.gate.y-r.y-r.vy*.12
  const guide=(x,max)=>Math.max(-1,Math.min(1,x/max))
  return {x:guide(x,8),y:guide(y,4),brake:false,boost:true}
})
assert.equal(onCourse.r.passed,24)
assert.equal(rating(onCourse.r.time),'S')
const frames=onCourse.r.record().frames
const sample=ghostAt(frames,4.01,[0,0,0,0,0,0])
assert.ok(sample[0]>=frames[40][0]&&sample[0]<frames[41][0])
console.log('Flight model checks passed')
const browser=await chromium.launch({
  channel:process.env.BROWSER||'msedge',headless:true,
  args:['--enable-gpu','--ignore-gpu-blocklist',...(process.platform==='win32'?['--use-angle=d3d11']:[])]
})
try{
  await mkdir('.work/test',{recursive:true})
  const filename=pathToFileURL('index.html').href
  const errors=[],remotes=[]
  async function launch(w,h,touch){
    const c=await browser.newContext({viewport:{width:w,height:h},acceptDownloads:true,hasTouch:touch,offline:true})
    const p=await c.newPage()
    p.setDefaultTimeout(13000)
    p.on('request',r=>{if(/^https?:/.test(r.url()))remotes.push(r.url().split('/')[2])})
    p.on('pageerror',err=>errors.push(err.message))
    p.on('console',m=>{if(m.type()==='error')errors.push(m.text().slice(0,500))})
    await p.goto(filename)
    await p.waitForFunction(()=>document.querySelector('#loader').hidden)
    assert.equal(await p.getAttribute('body','data-phase'),'home')
    return p
  }
  const p=await launch(1440,810,false)
  const snap=async(id,page=p)=>{await page.waitForTimeout(390);await page.screenshot({path:'.work/test/'+id+'.jpg',quality:94})}
  const key=k=>p.keyboard.press(k)
  const visible=id=>p.locator('#'+id).isVisible()
  const read=id=>p.locator('#'+id).textContent()
  const settings=()=>p.locator('#homeScreen [data-action=settings]').click()
  await snap('title')
  await p.click('#nextPaint');assert.equal(await read('paintName'),'深潜')
  await key('ArrowLeft');assert.equal(await read('paintName'),'日珥')
  await p.click('#sound');assert.match(await p.getAttribute('#sound','title'),/开启/)
  await p.click('#sound')
  await p.locator('#homeScreen [data-action=guide]').click()
  assert.ok(await visible('guidePanel'))
  await p.click('#guideBack')
  await settings()
  for(const preset of ['eco','high','ultra','auto']){
    await p.selectOption('#quality',preset)
    await p.waitForTimeout(112)
  }
  await p.click('#stats');await key('Escape')
  await key('Enter');await p.waitForSelector('body[data-phase=grid]')
  await p.waitForSelector('body[data-phase=play]')
  await p.keyboard.down('Space')
  await p.waitForFunction(()=>+document.getElementById('gates').innerText>0)
  assert.ok(Number(await read('speedText'))>375)
  await snap('boost')
  await key('h')
  assert.equal(await p.locator('#hud').evaluate(el=>getComputedStyle(el).opacity),'0')
  await key('h')
  assert.equal(await p.locator('#hud').evaluate(el=>getComputedStyle(el).opacity),'1')
  await p.keyboard.up('Space')
  await p.keyboard.down('s');await p.waitForTimeout(623);await p.keyboard.up('s')
  assert.ok(+await read('altText')<5)
  await key('p');assert.ok(await visible('photoMode'))
  const t=await read('timeText')
  await p.mouse.move(470,373)
  await p.mouse.down();await p.mouse.move(844,398,{steps:5});await p.mouse.up()
  await p.mouse.wheel(0,-280)
  await key('h');assert.equal(await visible('savePhoto'),false)
  await key('h')
  await p.click('#tune')
  for(const [name,x] of [['angle',37],['aperture',58],['tilt',-7]]){
    await p.locator('#'+name).fill(String(x))
  }
  await p.click('#raceGates')
  assert.equal(await p.isChecked('#raceGates'),false)
  await p.mouse.move(740,343)
  await p.mouse.down({button:'right'});await p.mouse.move(827,338,{steps:5});await p.mouse.up({button:'right'})
  await snap('optics')
  const old=await p.locator('#world').evaluate(c=>[c.width,c.height])
  const download=p.waitForEvent('download')
  await p.click('#savePhoto')
  const item=await download
  const png=await readFile(await item.path())
  assert.equal(png.toString('ascii',1,4),'PNG')
  assert.ok(png.length>15000)
  assert.deepEqual([png.readUInt32BE(16),png.readUInt32BE(20)],old)
  if(await visible('saveLarge')){
    const done=p.waitForEvent('download')
    await key('Shift+J')
    const full=await readFile(await (await done).path())
    assert.deepEqual([full.readUInt32BE(16),full.readUInt32BE(20)],[3840,2160])
    assert.deepEqual(await p.locator('#world').evaluate(c=>[c.width,c.height]),old)
    console.log('3840 × 2160 export and render-size restoration passed')
  }
  await p.click('#resetLens')
  assert.equal(await p.isChecked('#raceGates'),true)
  assert.equal(await p.inputValue('#aperture'),'0')
  await p.click('#tune')
  assert.equal(t,await read('timeText'))
  await key('Escape')
  await p.keyboard.down('a');await p.keyboard.down('w');await p.waitForTimeout(660)
  await p.keyboard.up('a');await p.keyboard.up('w')
  assert.ok(+await read('altText')>7)
  await key('c');await snap('far')
  await key('c');await snap('nose')
  await key('Escape');assert.ok(await visible('pausePanel'))
  const z=await read('timeText')
  await p.locator('#pausePanel [data-action=settings]').click()
  assert.equal(await p.inputValue('#cameraMode'),'2')
  await p.selectOption('#cameraMode','0')
  await key('Escape')
  await p.waitForTimeout(310)
  assert.equal(z,await read('timeText'))
  await p.click('#resume')
  await key('r')
  await p.waitForSelector('body[data-phase=grid]')
  assert.equal(await read('gates'),'00')
  await key('Escape')
  await p.locator('#pausePanel [data-action=home]').click()
  await p.reload()
  await p.waitForFunction(()=>document.querySelector('#loader').hidden)
  assert.ok(await visible('statsText'))
  await p.context().close()
  console.log('Offline, photo, audio UI, settings, timing, controls and restart passed')
  const touch=await launch(390,844,true)
  for(const [width,height] of [[320,568],[390,844],[768,1024],[844,390],[1024,768],[1280,720],[2160,900]]){
    await touch.setViewportSize({width,height})
    await touch.waitForTimeout(320)
    const rects=await touch.evaluate(()=>['.title-art','.race-data','#launch','.subnav','.record','.livery','#utilities'].map(sel=>{
      const {x,y,right,bottom}=document.querySelector(sel).getBoundingClientRect()
      return {sel,x,y,right,bottom}
    }))
    for(const [i,r] of rects.entries()){
      assert.ok(r.x>=-1&&r.right<=width+1&&r.y>=-1&&r.bottom<=height+1,JSON.stringify({width,height,r}))
      for(const b of rects.slice(i+1)){
        const intersect=Math.min(r.right,b.right)>Math.max(r.x,b.x)+1&&Math.min(r.bottom,b.bottom)>Math.max(r.y,b.y)+1
        assert.ok(!intersect,JSON.stringify({width,height,r,b}))
      }
    }
  }
  await touch.setViewportSize({width:844,height:390})
  await touch.tap('#launch')
  await touch.waitForSelector('body[data-phase=play]')
  const cdp=await touch.context().newCDPSession(touch)
  const send=(type,touchPoints)=>cdp.send('Input.dispatchTouchEvent',{type,touchPoints})
  await send('touchStart',[{x:98,y:312,id:1},{x:778,y:332,id:2}])
  await send('touchMove',[{x:134,y:272,id:1},{x:778,y:332,id:2}])
  await touch.waitForTimeout(1060)
  await snap('touch',touch)
  assert.ok(+await touch.innerText('#speedText')>387)
  assert.ok(+await touch.innerText('#altText')>12)
  await send('touchEnd',[])
  await touch.tap('#pauseButton')
  assert.ok(await touch.isVisible('#resume'))
  await touch.context().close()
  console.log('Responsive layout and multitouch passed')
  assert.deepEqual(errors,[]);assert.deepEqual(remotes,[])
  console.log('No remote requests or browser errors')
}finally{await browser.close()}
