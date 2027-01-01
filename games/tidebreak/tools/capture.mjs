// Reproducible local capture with the actual game's rendering and event sounds.
// Use a separate Edge profile and write output to the project's .work only.
import {chromium} from 'playwright-core'
import {pathToFileURL} from 'node:url'
import {writeFile,mkdir} from 'node:fs/promises'
import {strict as assert} from 'node:assert'

export async function openCapture(seconds=65,width=1920,height=1080){
  const browser=await chromium.launch({channel:process.env.BROWSER||'msedge',headless:true,
    args:['--enable-gpu','--ignore-gpu-blocklist',...(process.platform==='win32'?['--use-angle=d3d11']:[])]})
  try{
    const page=await browser.newPage({viewport:{width,height},offline:true})
    const errors=[]
    page.on('pageerror',err=>{console.error(err.message);errors.push(err.message)})
    page.on('console',m=>{if(m.type()==='error'){console.error(m.text().slice(0,500));errors.push(m.text().slice(0,200))}})
    const dir='.work/film'
    await mkdir(dir,{recursive:true})
    await page.addInitScript(seconds=>{
      // Schedule the same audio graph against the fixed video clock.
      window.clock=0
      window.AudioContext=function(){
        const offline=window.offline=new OfflineAudioContext(2,48000*seconds,48000)
        return new Proxy(offline,{
          get(c,k){
            if(k==='currentTime')return window.clock
            if(k==='state')return 'running'
            if(k==='resume'||k==='suspend')return async()=>{}
            const v=c[k]
            return typeof v==='function'?v.bind(c):v
          }
        })
      }
      HTMLMediaElement.prototype.play=async()=>{}
    },seconds)
    await page.goto(pathToFileURL('.work/qa.html').href)
    await page.waitForFunction(()=>window.game&&document.getElementById('loader').hidden)
    const realFrame=await page.evaluate(()=>{
      // Only stop the application's animation scheduler, never advance simulation
      // as a function of how long JPEG encoding took on this machine.
      window.requestAnimationFrame=()=>0
      window.stopwatch=new WeakMap()
      return performance.now()
    })
    await page.waitForTimeout(130)
    const grab=async i=>{
      await page.evaluate(()=>{
        for(const a of document.getAnimations()){
          if(!window.stopwatch.has(a)){
            window.stopwatch.set(a,window.clock)
            a.pause()
          }
          a.currentTime=1000*(window.clock-window.stopwatch.get(a))
        }
      })
      const jpg=await page.screenshot({type:'jpeg',quality:95,timeout:20000})
      await writeFile(dir+'/'+String(i).padStart(5,'0')+'.jpg',jpg)
      assert.equal(errors.length,0)
    }
    const end=async frames=>{
      const data=await page.evaluate(async()=>{
        const b=await window.offline.startRendering()
        const l=b.getChannelData(0),r=b.getChannelData(1)
        const s=new Int16Array(l.length*2)
        for(let i=0;i<l.length;i++){
          s[i*2]=Math.min(32767,Math.max(-32767,l[i]*32767))
          s[i*2+1]=Math.min(32767,Math.max(-32767,r[i]*32767))
        }
        const bytes=new Uint8Array(s.buffer)
        let b64=''
        for(let i=0;i<bytes.length;i+=24000)b64+=btoa(String.fromCharCode(...bytes.subarray(i,i+24000)))
        return b64
      })
      await writeFile(dir+'/effects.raw',Buffer.from(data,'base64'))
      await writeFile(dir+'/length.txt',String(frames))
      console.log('Captured',frames,'frames including interface, game effects audio and controls.')
      assert.equal(errors.length,0)
    }
    return {browser,page,grab,end}
  }catch(e){await browser.close();throw e}
}
