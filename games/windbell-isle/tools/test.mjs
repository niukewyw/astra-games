// Exercise the actual distribution offline. The touch check uses a separate
// temporary Edge context, so saves in the player's browser cannot be changed.
import {playtest} from './rehearse.mjs'
import {strict as assert} from 'node:assert'
import {mkdir,readFile} from 'node:fs/promises'
await mkdir('.work/test',{recursive:true})
const snap=async(p,k)=>{
  await p.waitForTimeout(354)
  await p.screenshot({path:'.work/test/'+k+'.jpg',quality:91})
}
const screen=async(p,k)=>{
 const state=await p.getAttribute('body','data-scene')
 assert.equal(state,k)
}
const click=(p,k)=>p.locator('[data-go="'+k+'"]:visible').first().click()
const settings=(p,name='settings')=>p.evaluate(name=>JSON.parse(localStorage.getItem('windbell.v2.'+name)||'null'),name)
const view=(p,id)=>p.locator('#'+id).isVisible()
const verify=async(p,names)=>{
 const status=await p.evaluate(list=>{
  const bad=[]
  for(const name of list){
    const node=document.querySelector(name)
    if(!node){bad.push('absent '+name);continue}
    const box=node.getBoundingClientRect()
    if(!box.width||!box.height||box.left< -2||box.top< -2||box.right>innerWidth+2||box.bottom>innerHeight+2)
     bad.push([name,...[box.x,box.y,box.width,box.height].map(Math.round)])
  }
  return bad
 },names)
 assert.deepEqual(status,[],JSON.stringify([p.viewportSize(),status]))
}
async function desktop(){
 const {page:p,browser,ready,check}=await playtest({width:1440,height:810,qa:false,quality:'auto'})
 const key=k=>p.keyboard.press(k)
 p.setDefaultTimeout(11000)
 try{
  console.log('Offline entry',ready,'ms')
  assert.equal(await p.evaluate(()=>!!window.game),false)
  await screen(p,'menu')
  await snap(p,'home')
  await verify(p,['#home [data-go="enter"]','#home [data-go="options"]'])
  await click(p,'help')
  assert.ok((await p.locator('.panel').innerText()).includes('滑翔翼'))
  await key('Escape')
  await click(p,'options')
  await p.selectOption('[data-pref="wing"]','2')
  await p.selectOption('[data-pref="quality"]','high')
  await p.locator('[data-pref="stats"]').check()
  assert.equal((await settings(p)).wing,2)
  await snap(p,'options')
  await click(p,'back')
  await key('v')
  assert.equal((await settings(p)).mute,true)
  await key('v')
  assert.equal((await settings(p)).mute,false)
  await key('Enter')
  await screen(p,'play')
  await p.waitForTimeout(940)
  assert.ok(await view(p,'hud')&&await view(p,'stats'))
  await key('g')
  assert.equal((await settings(p)).wing,0)
  await p.keyboard.down('w')
  await p.keyboard.down('Shift')
  await p.waitForTimeout(1164)
  await key('Space')
  await p.waitForTimeout(419)
  await key('Space')
  await p.keyboard.up('Shift');await p.keyboard.up('w')
  await snap(p,'glide')
  await key('p')
  await screen(p,'photo')
  await verify(p,['#photoTools','.photoTop','#photoTools [data-go="snapshot"]'])
  const stage=p.locator('#stage')
  const bounds=await stage.boundingBox()
  const at={x:bounds.width*.5,y:bounds.height*.56}
  await p.mouse.move(at.x,at.y);await p.mouse.down()
  await p.mouse.move(at.x+128,at.y-17,{steps:4});await p.mouse.up()
  await p.mouse.wheel(0,-61)
  await key('g')
  assert.equal((await settings(p)).wing,1)
  await key('b')
  assert.equal(await p.innerText('#vistaName'),'南湾全景')
  await key('t');assert.equal((await settings(p)).hour,1)
  await snap(p,'evening')
  await p.locator('#lens').focus()
  await key('ArrowRight')
  await key('t');assert.equal((await settings(p)).hour,2)
  await key('h');assert.ok(!(await view(p,'photoUI')))
  const [file]=await Promise.all([p.waitForEvent('download'),key('j')])
  assert.match(file.suggestedFilename(),/风铃屿-南湾全景-月夜-.*\.png/)
  await file.saveAs('.work/test/night.png')
  const data=await readFile('.work/test/night.png')
  assert.ok(data.length>150000)
  assert.deepEqual([data.readUInt32BE(16),data.readUInt32BE(20)],[1440,810])
  const [print]=await Promise.all([p.waitForEvent('download'),key('Shift+j')])
  const hd=await readFile(await print.path())
  if(await p.evaluate(()=>!document.getElementById('highRes').hidden)){
    assert.deepEqual([hd.readUInt32BE(16),hd.readUInt32BE(20)],[3840,2160])
    assert.deepEqual(await stage.evaluate(s=>[s.width,s.height]),[1440,810])
  }
  await key('h');await key('t')
  for(const name of ['西风磨坊','琉蓝港','长明钟','群岛俯瞰','随行']){
    await click(p,'vista');assert.equal(await p.innerText('#vistaName'),name)
  }
  await key('Escape')
  await screen(p,'play')
  await key('x')
  await p.waitForTimeout(1679)
  await key('h');assert.ok(!(await view(p,'hud')))
  await key('h');assert.ok(await view(p,'hud'))
  await key('m');await snap(p,'map')
  await click(p,'place-1')
  assert.equal(await p.locator('[data-go="travel"]').isDisabled(),true)
  await click(p,'pin')
  assert.ok(!(await view(p,'overlay')))
  const save=await settings(p,'trip')
  assert.ok(save.entered&&save.checkpoint.at[2]<106,JSON.stringify(save))
  await key('m')
  await click(p,'place-5')
  assert.equal(await p.locator('[data-go="travel"]').isDisabled(),false)
  await click(p,'travel')
  await p.waitForTimeout(131)
  assert.equal((await settings(p,'trip')).checkpoint.at[2],108)
  await key('Escape');await click(p,'archive');await snap(p,'journal')
  await click(p,'confirm');await click(p,'back');await click(p,'back')
  await click(p,'home')
  await screen(p,'menu')
  assert.equal(await p.textContent('#stepIn'),'继续旅程')
  await p.reload()
  await p.waitForFunction(()=>document.querySelector('#loader').hidden,null,{timeout:70000})
  assert.equal(await p.textContent('#stepIn'),'继续旅程')
  assert.equal((await settings(p)).wing,1)
  assert.equal((await settings(p)).quality,'high')
  await p.locator('#home [data-go="enter"]').click()
  await key('Escape')
  await click(p,'archive');await click(p,'confirm');await click(p,'erase')
  await screen(p,'play')
  const reset=await settings(p,'trip')
  assert.ok(reset.entered&&!reset.complete&&reset.seeds===0&&reset.charge===0&&reset.visited===32)
  assert.equal(await p.evaluate(()=>document.getElementById('stage').getContext('webgl2').getError()),0)
  check();console.log('Launch, navigation, settings, inputs, glider, photo, PNG, saves and reset passed')
 }finally{await browser.close()}
}
async function touch(){
 const {page:p,browser,check}=await playtest({qa:false,touch:true,width:854,height:393,quality:'low'})
 try{
  const sizes=[[844,390],[667,375],[568,320],[1024,768],[430,932],[390,844],[360,740],[320,568]]
  for(const [width,height] of sizes){
   await p.setViewportSize({width,height});await p.waitForTimeout(117)
   await verify(p,['#home [data-go="enter"]','#home [data-go="options"]','#home [data-go="hour"]'])
  }
  await p.tap('[data-go="enter"]')
  for(const [width,height] of sizes){
    await p.setViewportSize({width,height});await p.waitForTimeout(170)
    await verify(p,['#mini','#stick','#actions [data-key="Space"]','#actions [data-key="KeyX"]','#actions [data-key="ShiftLeft"]','#hud [data-go="pause"]'])
    await snap(p,'play-'+width)
    await p.tap('#hud [data-go="photo"]')
    await verify(p,['.photoTop','#photoTools','#photoTools [data-go="snapshot"]'])
    await p.tap('[data-go="vista"]')
    await verify(p,['.photoTop'])
    await p.tap('#photoUI [data-go="photo"]')
  }
  await p.setViewportSize({width:844,height:390});await p.waitForTimeout(450)
  const pt=async(q,id,x=.5,y=.5)=>{
    const b=await p.locator(q).boundingBox()
    return {x:b.x+x*b.width,y:b.y+y*b.height,id}
  }
  const cdp=await p.context().newCDPSession(p)
  const dispatch=(type,...touchPoints)=>cdp.send('Input.dispatchTouchEvent',{type,touchPoints})
  const stick=await pt('#stick',0,.5,.13),sprint=await pt('[data-key="ShiftLeft"]',1),jump=await pt('[data-key="Space"]',2)
  await dispatch('touchStart',stick)
  await dispatch('touchStart',stick,sprint)
  await p.waitForTimeout(872)
  await dispatch('touchStart',stick,sprint,jump)
  await p.waitForTimeout(168)
  await snap(p,'three-fingers')
  await dispatch('touchEnd')
  await p.waitForTimeout(1491)
  await p.tap('#mini')
  await snap(p,'touch-map')
  const save=await settings(p,'trip')
  assert.ok(save.checkpoint.at[2]<105.5,JSON.stringify(save))
  await p.tap('header [data-go="back"]')
  await p.tap('#hud [data-go="pause"]')
  await snap(p,'touch-pause')
  await click(p,'options')
  await snap(p,'touch-settings')
  check()
  console.log('8 responsive layouts and sprint/jump multitouch passed')
 }finally{await browser.close()}
}
if(!process.argv.includes('--touch'))await desktop()
if(!process.argv.includes('--desktop'))await touch()
console.log('No runtime network requests or page errors')
