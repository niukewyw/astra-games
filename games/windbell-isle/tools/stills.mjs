// Scout compositions or save directly from the high resolution in-game lens.
// The glider climbs and turns using the ordinary fixed step flight integrator.
import {playtest} from './rehearse.mjs'
import {mkdir,writeFile} from 'node:fs/promises'
import {strict as assert} from 'node:assert'
const proof=process.argv.includes('--proof')
const only=process.argv.filter(n=>n.startsWith('--select='))[0]?.slice(9)?.split(',')
const folder=proof?'.work/proofs':'预览'
await mkdir(folder,{recursive:true})
const {browser,page,check}=await playtest({width:proof?1024:1920,height:proof?576:1080,quality:'cinema'})
try{
  await page.evaluate(()=>{window.requestAnimationFrame=()=>0})
  await page.waitForTimeout(65)
  await page.evaluate(()=>{
    const g=window.game,w=g.w,{m,rig:r}=w
    w.t=4.172;g.action('enter')
    const {PI,sin,cos,atan2,hypot}=Math
    window.compose=options=>{
      const {place=[-1.91,108,.0264],flight,vista=0,look=[],hour=0,time=4.169,wing=0,high,person,follow=false}=options
      if(w.mode==='photo')g.action('photo')
      if(w.mode==='talk')g.action('skip')
      if(w.setting.hour!==hour)w.hour(hour)
      w.t=time
      w.wing(wing)
      const [x,z,a]=place
      m.warp(x,z,PI-a);w.view(a);m.stamina=100;m.wet=0;m.exhaustion=false
      g.ui.hide=true;g.ui.reset();g.ui.sync()
      const idle=()=>({x:0,z:0,heading:a,dash:false,leap:false,hold:false,drop:false})
      const pose=()=>w.hero.pose(1/60,w.t,{state:m.state,speed:m.speed,bank:m.bank,vertical:m.v.y,deflection:m.deflection,city:w.city,wind:1.231})
      for(let k=0;k<42;k++)pose()
      if(flight){
        const [peak,length,first,delay,ramp,last]=flight
        let go=false
        for(let k=0;k<60*length;k++){
          const control=idle()
          if(m.p.y>peak)go=true
          if(!go){control.hold=true;control.leap=k===0}
          else{
            control.z=1
            const f=Math.max(0,Math.min(1,(k/60-delay)/ramp))
            control.heading=first+(last-first)*f*f*(3-2*f)
          }
          m.step(1/120,control);control.leap=false;m.step(1/120,control)
          w.t+=1/60
          pose()
        }
        if(m.state!=='glide')throw Error('Flight missed at '+m.p.toArray()+' '+m.state)
      }
      if(person!==undefined){
        const f=w.j.person(person)
        if(g.j.nearby(m)?.index!==person)throw Error(f.label+' unavailable')
        g.action('act');w.gesturing=.386
      }
      w.draw(1/60)
      if(!follow&&person===undefined){
        g.action('photo')
        if(vista)r.outlook(vista)
        const [heading=r.heading,pitch=r.pitch,distance=r.distance,lens=r.glasses,offsetX=0,offsetY=0,f=.0]=look
        Object.assign(r,{heading,pitch,distance,glasses:lens,offsetX,offsetY,aperture:f})
        r.startCut()
      }
      let data,width,height
      const save=canvas=>{
        width=canvas.width;height=canvas.height
        data=canvas.toDataURL('image/jpeg',high?.962:.911).split(',')[1]
      }
      w.draw(0)
      if(high)w.still(save)
      else save(w.r.domElement)
      const p=[...m.p.toArray(),atan2(sin(m.yaw),-cos(m.yaw)),m.bank]
      return {width,height,pose:p.map(x=>Math.round(x*100)/100),data}
    }
  })
  async function still(name,options={}){
    if(only&&!only.includes(name))return
    const result=await page.evaluate(x=>window.compose(x),{...options,high:!proof})
    assert.equal(result.width,proof?1024:3840);assert.equal(result.height,proof?576:2160)
    console.log(name,result.pose.join(' '))
    const data=Buffer.from(result.data,'base64')
    await writeFile(folder+'/'+(proof?'':'风铃屿-')+name+'.jpg',data)
    check()
  }
  await still('南湾全景',{vista:1})
  await still('白鸥桥',{place:[-.46,63.24,.018],look:[-.017,.031,4.77,48,-.384,.576]})
  const fly={place:[14,-16,2.081],flight:[33.981,9.82,2.268,2.9,6.84,5.416],time:8.374,look:[-.977,.292,7.672,53,0,.61]}
  const skyline={...fly,flight:[33.64,9.5,2.281,5.2,3.81,5.401],look:[-.876,.29,7.129,54,0,.66]}
  await still('霁雪',{...skyline,wing:0})
  await still('星汐',{...fly,wing:1})
  await still('丹霞',{...fly,flight:[33.915,9.6,2.067,3.27,7.104,4.269],look:[-2.037,.244,7.839,49,0,.608],wing:2,hour:1})
  await still('晴帆市集',{place:[-3.721,9.847,-1.576],look:[-1.354,.065,3.24,54,.817,.447,.124]})
  await still('海风过境',{place:[57.521,14.439,1.869],look:[1.473,.071,4.146,53,-.946,.748,.071]})
  await still('灯火',{vista:2,hour:2})
  await still('暮色',{vista:3,hour:1})
  await still('长明钟',{vista:4,hour:2,look:[.413,.138,29.617,46,.58,.857]})
  if(proof)for(const [hour,tag] of [[0,'钟面'],[1,'夕钟'],[2,'夜钟']]){
    await still(tag,{vista:4,hour,look:[-.276,.034,17.412,35,-.406,-3.536]})
  }
  await still('旅行者',{place:[-.81,63,.026],time:2.59,look:[2.804,-.014,2.146,25,-.182,.318,.577]})
  await still('月升',{place:[.861,75,.009],hour:2,time:8.863,look:[-.214,-.054,5.049,46,-.231,.841]})
  await still('邮灯',{place:[-.443,62,.009],hour:2,time:5.119,look:[-.366,.026,1.673,29,.09,-.126,.396]})
  await still('岔路',{place:[-2.71,6.21,-.308],time:2.34,look:[-.344,-.031,2.281,49,.471,.426,.052]})
  if(proof){
    await still('岔路夕照',{place:[-2.71,6.21,-.308],hour:1,time:4.354,look:[-.328,-.031,2.274,49,.418,.426,.12]})
    await still('指路',{place:[-2.81,6.071,-.374],time:3.262,look:[-.261,-.055,2.716,56,.511,.422,.147]})
    await still('小巷',{place:[-1.76,6.038,-.601],hour:2,time:4.319,look:[-.514,-.024,1.511,61,.324,.618,.021]})
    await still('泊岸',{place:[57.172,12.826,.017],hour:2,look:[.531,-.027,2.987,43,.016,.21,.46]})
    await still('市集入夜',{place:[-.532,19.144,.076],hour:2,time:5.9,look:[.054,.021,3.178,51,-.617,.382,.1]})
    await still('临街灯火',{place:[-3.721,9.847,-1.576],hour:2,time:2.712,look:[-1.256,.033,3.146,50,.694,.31,.124]})
    await still('飞星',{place:[6,-43,2.976],hour:2,flight:[48.2,7.5,2.9,4.8,4.333,3.441],wing:0,look:[3.38,.276,6.47,55,0,.331]})
    for(const [tag,angle,time] of [['眨眼',2.91,4.141],['侧脸',3.84,5.781],['脸',3.219,6.31],['逆光',2.81,7.37]]){
      await still(tag,{place:[-.714,61.442,.029],time,look:[angle,-.041,1.073,28,-.064,.437,.374],hour:tag==='逆光'?1:0})
    }
  }
  await still('领港员',{place:[56.935,9.122,-1.39],person:1})
  await still('磨坊主',{place:[-28.924,8.218,-1.319],person:2})
}finally{await browser.close()}
