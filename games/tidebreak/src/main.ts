import {World} from './world'
import {loadMaps} from './scene'
import {loadSettings,loadRecord,saveSettings,saveRecord,Settings,Phase,ViewMode} from './profile'
import {Race,RaceEvent,STEP} from './race'
import {Sound} from './sound'
import {Input,$} from './input'
import {HUD} from './hud'
import {liveries} from './metal'
import {clamp,formatTime} from './math'
import type {Quality} from './post'

type Panel='pause'|'settings'|'guide'|null
const panels={pause:['PAUSED','飞行暂停'],settings:['SETTINGS','设置'],guide:['FLIGHT GUIDE','飞行指南']}
const canvas=$<HTMLCanvasElement>('world')
const select=(id:string)=>$<HTMLSelectElement>(id)
const field=(id:string)=>$<HTMLInputElement>(id)
const press=(id:string,fn:()=>void)=>{$(id).onclick=fn}
const delayFrame=()=>new Promise<void>(ok=>requestAnimationFrame(()=>ok()))
const setIcon=(id:string,symbol:string,name:string)=>{
  $(id).querySelector('use')!.setAttribute('href','#'+symbol)
  $(id).setAttribute('aria-label',name);$(id).title=name
}
function loading(pc:number,msg:string){
  $('loadLine').firstElementChild!.setAttribute('style','width:'+pc+'%')
  $('loadMsg').textContent=msg
}

export class Game {
  settings=loadSettings()
  best=loadRecord()
  phase:Phase='home'
  dialog:Panel=null
  hud=new HUD()
  sound=new Sound(this.settings)
  input=new Input(this.settings)
  r:Race
  count=0;acc=0;last=0
  private frames=0;private period=0
  private framePending=true
  private pausedByPhoto=false
  private toastTimer=0
  private skip=0
  private lastRender=0
  private startDelay=0
  constructor(public w:World){
    this.r=new Race(w.field)
    this.input.command=this.command
    this.install()
    this.applySettings()
    this.w.resize(this.settings.quality)
    this.setScreen()
    this.draw(0)
  }
  private save(){
    if(!saveSettings(this.settings))$('profileNote').textContent='当前浏览器禁止本地存储，设置只在本次游戏中生效。'
    this.framePending=true
  }
  private applySettings(){
    const s=this.settings
    select('quality').value=s.quality
    select('cameraMode').value=String(s.camera)
    for(const k of ['motion','ghost','stats','mute'] as const)field(k).checked=s[k]
    for(const k of ['music','sfx','sensitivity'] as const){
      field(k).value=String(Math.round(s[k]*100))
      field(k).nextElementSibling!.textContent=field(k).value+'%'
    }
    this.livery(0,false)
    this.syncSound()
    $('statsText').hidden=!s.stats
  }
  private syncSound(){
    field('mute').checked=this.settings.mute
    setIcon('sound',this.settings.mute?'soundOff':'soundOn',this.settings.mute?'开启声音 (M)':'静音 (M)')
  }
  private livery(delta:number,save=true){
    const n=this.settings.livery=(this.settings.livery+delta+liveries.length)%liveries.length
    $('paintName').textContent=liveries[n].name
    document.querySelectorAll<HTMLElement>('[data-paint]').forEach(b=>b.setAttribute('aria-pressed',String(Number(b.dataset.paint)===n)))
    if(save)this.save()
  }
  private setScreen(){
    const panel=this.dialog,home=this.phase==='home',finish=this.phase==='finish',photo=this.w.photo
    const plain=panel===null&&!photo
    document.body.dataset.phase=plain?this.phase:photo?'photo':'overlay'
    $('homeScreen').hidden=!home||!plain
    $('utilities').hidden=(!home&&!finish)||!plain
    $('hud').hidden=home||finish||!plain
    $('finishScreen').hidden=!finish||!plain
    $('photoMode').hidden=!photo
    $('overlay').hidden=!panel
    $('statsText').hidden=!this.settings.stats||photo
    this.input.gameplay=!home&&!finish&&plain
    this.input.dialog=!!panel
    this.input.photo=photo
    if(panel){
      for(const k of Object.keys(panels))$(k+'Panel').hidden=k!==panel
      $('panelTag').textContent=panels[panel][0]
      $('panelTitle').textContent=panels[panel][1]
      document.querySelector<HTMLElement>('.panel')!.scrollTop=0
      $<HTMLButtonElement>('photo').disabled=this.phase==='grid'
    }
    if(!home&&!finish)this.input.clear()
    this.framePending=true
    this.sound.suspend(!!panel||photo)
    this.last=performance.now()
    ;(document.activeElement as HTMLElement)?.blur()
  }
  private open(panel:Panel){
    this.dialog=panel
    this.setScreen()
  }
  private close(){
    this.open((this.phase==='play'||this.phase==='grid')&&this.dialog!=='pause'?'pause':null)
  }
  private changeCamera(){
    this.settings.camera=((this.settings.camera+1)%3) as ViewMode
    select('cameraMode').value=String(this.settings.camera)
    this.save()
    this.hud.notify(['追尾视角','远景视角','机头视角'][this.settings.camera],1.31)
  }
  private audioToggle(){
    this.sound.unlock()
    this.settings.mute=!this.settings.mute
    this.syncSound();this.save()
    if(this.phase==='play')this.hud.notify(this.settings.mute?'声音已关闭':'声音已开启')
  }
  private toast(message:string){
    $('toast').textContent=message;$('toast').hidden=false
    clearTimeout(this.toastTimer)
    this.toastTimer=window.setTimeout(()=>{$('toast').hidden=true},2050)
  }
  private async fullscreen(){
    try{
      if(!document.fullscreenElement)await document.documentElement.requestFullscreen()
      else await document.exitFullscreen()
    }catch{this.toast('此浏览器暂不支持全屏')}
  }
  private photo(){
    if(this.phase!=='play')return
    if(!this.w.photo){
      this.pausedByPhoto=this.dialog==='pause'
      this.dialog=null;this.w.startPhoto()
      this.optics(false)
      $('photoMode').firstElementChild!.removeAttribute('hidden')
    }else{
      this.w.photo=false
      this.dialog=this.pausedByPhoto?'pause':null
    }
    this.setScreen()
  }
  private optics(open:boolean){
    $('optics').hidden=!open
    $('tune').setAttribute('aria-expanded',String(open))
  }
  private saving=false
  private capture(large=false){
    if(this.saving)return
    this.saving=true
    const date=new Date().toISOString().replaceAll(':','-').slice(0,19)
    const write=(target:HTMLCanvasElement)=>{
      const size=target.width+'×'+target.height
      target.toBlob(blob=>{
        this.saving=false
        if(!blob){this.toast('无法保存照片');return}
        const url=URL.createObjectURL(blob),a=document.createElement('a')
        a.href=url;a.download='掠潮-'+date+'-'+size+'.png'
        a.click();setTimeout(()=>URL.revokeObjectURL(url),5000)
        this.toast('已导出 PNG 照片　'+size)
      },'image/png')
    }
    try{
      if(large&&this.w.largeStill)this.w.still(()=>this.draw(0),write)
      else{this.draw(0);write(canvas)}
    }catch{
      this.saving=false
      this.toast('无法导出，请降低画质或改用普通保存')
    }
  }
  private enterHome(){
    this.sound.stop();this.sound.press()
    this.phase='home';this.dialog=null;this.w.reset()
    this.r=new Race(this.w.field)
    this.hud.reset(this.best)
    this.count=0;this.acc=0
    this.setScreen()
    $('pbTime').textContent=this.best?formatTime(this.best.time):'––:––.––'
  }
  start(){
    this.sound.start()
    this.w.reset()
    document.body.classList.remove('clean')
    this.r=new Race(this.w.field)
    this.r.onEvent=this.event
    this.r.sensitivity=this.settings.sensitivity
    this.hud.reset(this.best)
    this.acc=0;this.count=3;this.phase='grid';this.dialog=null
    this.sound.tick(3);this.setScreen()
  }
  private event=(e:RaceEvent)=>{
    this.sound.event(e)
    this.hud.event(e,this.r)
    if(e.type==='pass'||e.type==='perfect')this.w.feedback=e.type==='pass'?.29:.55
    if(e.type==='wall')this.w.fx.hit(this.r)
    if(e.type==='finish'){
      this.phase='finish'
      this.dialog=null
      const old=this.best
      let saved=true
      if(!old||old.time>this.r.time){
        this.best=this.r.record()
        saved=saveRecord(this.best)
      }
      this.hud.showResults(this.r,old,saved)
      this.setScreen()
    }
  }
  private menuNavigation(code:string){
    const section=this.dialog?$('overlay'):this.phase==='home'?$('homeScreen'):$('finishScreen')
    const list=Array.from(section.querySelectorAll<HTMLElement>('button:not([disabled]),select,input')).filter(el=>el.offsetWidth>0)
    const index=list.indexOf(document.activeElement as HTMLElement)
    if(code==='Enter'&&index>=0){
      const el=list[index]
      if(el.tagName==='SELECT')return true
      el.click();return true
    }
    const delta=code==='Up'||code==='Left'?-1:1
    if(code==='Left'||code==='Right'){
      const el=list[index]
      if(el instanceof HTMLSelectElement){el.selectedIndex=clamp(el.selectedIndex+delta,0,el.options.length-1);el.dispatchEvent(new Event('change'));return true}
      if(el instanceof HTMLInputElement&&el.type==='range'){el.stepUp(delta*5);el.dispatchEvent(new Event('input'));return true}
    }
    if(['Up','Down','Left','Right'].includes(code)){
      list[(index+list.length+delta)%list.length]?.focus();return true
    }
    return false
  }
  command=(code:string)=>{
    const enter=code==='Enter'||code==='NumpadEnter'
    const back=code==='Escape'||code==='Back'
    if(code==='KeyM'){this.audioToggle();return}
    if(code==='KeyF'){void this.fullscreen();return}
    if(this.w.photo){
      if(code==='KeyP'||back)this.photo()
      if(code==='KeyH'){$('photoMode').firstElementChild!.toggleAttribute('hidden')}
      if(code==='KeyJ')this.capture(this.input.has('ShiftLeft','ShiftRight'))
      return
    }
    if(this.dialog){
      if(back){this.close();return}
      if(this.input.usingPad&&this.menuNavigation(code))return
      if(this.dialog==='pause'){
        if(code==='KeyR')this.start()
        else if(code==='KeyP')this.photo()
        else if(enter)this.close()
      }
      return
    }
    if(this.phase==='home'||this.phase==='finish'){
      if(enter||code==='Space'||code==='KeyR'&&this.phase==='finish'){this.start();return}
      if(this.phase==='home'){
        if(['ArrowLeft','KeyA','Left'].includes(code))this.livery(-1)
        if(['ArrowRight','KeyD','Right'].includes(code))this.livery(1)
      }
      if(this.phase==='finish'&&back)this.enterHome()
      return
    }
    if(back){this.open('pause');return}
    if(code==='KeyH'&&this.phase==='play')document.body.classList.toggle('clean')
    if(code==='KeyC')this.changeCamera()
    if(code==='KeyP')this.photo()
    if(code==='KeyR')this.start()
  }
  private install(){
    $('pbTime').textContent=this.best?formatTime(this.best.time):'––:––.––'
    press('launch',()=>this.start());press('retry',()=>this.start())
    press('sound',()=>this.audioToggle());press('fullscreen',()=>void this.fullscreen())
    press('prevPaint',()=>{this.sound.press();this.livery(-1)})
    press('nextPaint',()=>{this.sound.press();this.livery(1)})
    document.querySelectorAll<HTMLElement>('[data-paint]').forEach(el=>el.onclick=()=>{this.sound.press();this.livery(Number(el.dataset.paint)-this.settings.livery)})
    press('dismiss',()=>this.close());press('guideBack',()=>this.close())
    press('touchCam',()=>this.changeCamera())
    press('pauseButton',()=>this.open('pause'))
    press('restart',()=>this.start());press('resume',()=>this.close())
    press('photo',()=>this.photo());press('closePhoto',()=>this.photo())
    press('savePhoto',()=>this.capture())
    $('saveLarge').hidden=!this.w.largeStill
    press('saveLarge',()=>this.capture(true))
    press('tune',()=>this.optics($('optics').hidden))
    const refresh=()=>{
      const l=this.w.lens
      for(const k of ['angle','aperture','tilt'] as const){
        const e=field(k)
        l[k]=Number(e.value)
        e.nextElementSibling!.textContent=e.value+(k==='aperture'?'%':'°')
      }
      l.gates=field('raceGates').checked
      this.framePending=true
    }
    $('optics').oninput=refresh
    press('resetLens',()=>{
      for(const k of ['angle','aperture','tilt'])field(k).value=field(k).defaultValue
      field('raceGates').checked=true
      this.w.lens.x=this.w.lens.y=0
      refresh()
    })
    document.querySelectorAll<HTMLElement>('[data-action]').forEach(el=>el.onclick=()=>{
      const command=el.dataset.action
      if(command==='home'){this.enterHome();return}
      this.sound.press();this.open(command as Panel)
    })
    $('overlay').addEventListener('pointerdown',e=>{if(e.target===$('overlay'))this.close()})
    document.addEventListener('fullscreenchange',()=>{
      const full=!!document.fullscreenElement
      setIcon('fullscreen',full?'shrink':'full',full?'退出全屏 (F)':'全屏 (F)')
    })
    if(!document.fullscreenEnabled)$('fullscreen').hidden=true
    select('quality').onchange=()=>{
      this.settings.quality=select('quality').value as Quality
      this.w.resize(this.settings.quality);this.save()
    }
    select('cameraMode').onchange=()=>{
      this.settings.camera=Number(select('cameraMode').value) as ViewMode
      this.save()
    }
    for(const k of ['motion','ghost','stats','mute'] as const)field(k).onchange=()=>{
      this.settings[k]=field(k).checked
      this.syncSound();$('statsText').hidden=!this.settings.stats
      this.save()
    }
    for(const k of ['music','sfx','sensitivity'] as const)field(k).oninput=()=>{
      this.settings[k]=Number(field(k).value)/100
      field(k).nextElementSibling!.textContent=field(k).value+'%'
      this.r.sensitivity=this.settings.sensitivity
      this.save()
    }
    const area=$('photoMode')
    const pts=new Map<number,PointerEvent>()
    area.onpointerdown=e=>{
      if((e.target as HTMLElement).closest('.photobar'))return
      pts.set(e.pointerId,e);area.setPointerCapture(e.pointerId)
    }
    area.onpointermove=e=>{
      const last=pts.get(e.pointerId)
      if(!last||!this.w.photo)return
      if(pts.size>1){
        const other=Array.from(pts.values()).find(p=>p.pointerId!==e.pointerId)!
        const d=(p:PointerEvent)=>Math.hypot(p.clientX-other.clientX,p.clientY-other.clientY)
        this.w.orbitBy(0,0,(d(last)-d(e))*.045)
        this.w.offsets((e.clientX-last.clientX)/innerWidth,(e.clientY-last.clientY)/innerHeight)
      }else if(e.buttons===2){
        this.w.offsets(2*(e.clientX-last.clientX)/innerWidth,2*(e.clientY-last.clientY)/innerHeight)
      }else this.w.orbitBy((last.clientX-e.clientX)*.006,(e.clientY-last.clientY)*.005)
      pts.set(e.pointerId,e);this.framePending=true
    }
    area.onpointerup=area.onpointercancel=area.onlostpointercapture=e=>{pts.delete(e.pointerId)}
    area.onwheel=e=>{e.preventDefault();this.w.orbitBy(0,0,e.deltaY*.015);this.framePending=true}
    area.ondblclick=e=>{if(e.target===area&&area.firstElementChild!.hasAttribute('hidden'))area.firstElementChild!.removeAttribute('hidden')}
    area.oncontextmenu=e=>e.preventDefault()
    addEventListener('pointermove',e=>{if(this.phase==='home'&&!this.dialog&&e.pointerType==='mouse')this.w.cursor(e.clientX,e.clientY)})
    addEventListener('resize',()=>{
      this.w.resize(this.settings.quality)
      this.framePending=true
    })
    const pause=()=>{
      if((this.phase==='grid'||this.phase==='play')&&!this.dialog&&!this.w.photo)this.open('pause')
      this.input.clear()
    }
    addEventListener('blur',pause)
    document.addEventListener('visibilitychange',()=>{
      if(document.hidden){pause();this.sound.suspend(true)}
      else{this.last=performance.now();this.framePending=true}
    })
    addEventListener('pagehide',()=>this.sound.suspend(true))
    canvas.addEventListener('webglcontextlost',e=>{
      e.preventDefault();pause()
      this.toast('图形设备已暂停，正在恢复')
    })
    canvas.addEventListener('webglcontextrestored',()=>{
      this.w.resize(this.settings.quality);this.framePending=true
    })
  }
  advance(dt:number){
    const cmd=this.input.sample()
    const held=this.w.photo||!!this.dialog
    if(this.w.photo){
      const change=(Number(this.input.has('Minus'))-Number(this.input.has('Equal')))*dt*12
      if(cmd.x||cmd.y||change){
        this.w.orbitBy(cmd.x*dt*1.36,-cmd.y*dt*.82,change)
        this.framePending=true
      }
    }
    this.sound.update(dt,this.phase,this.r,held||document.hidden)
    if(held)return
    if(this.phase==='grid'){
      const prev=Math.ceil(this.count)
      this.count=Math.max(0,this.count-dt)
      if(Math.ceil(this.count)<prev)this.sound.tick(Math.ceil(this.count))
      if(this.count===0){this.phase='play';document.body.dataset.phase='play';this.acc=0}
      return
    }
    if(this.phase==='play'){
      this.acc+=dt
      while(this.acc>=STEP&&!this.r.finished){
        this.r.step(STEP,cmd)
        this.acc-=STEP
      }
    }
  }
  draw(dt:number){
    const held=this.w.photo||!!this.dialog
    this.w.render(this.r,this.phase,this.count,held?0:dt,this.settings,this.best)
    this.hud.draw(this.w,this.r,this.phase,this.count,dt,this.input.touch,held,this.settings)
    this.framePending=false
  }
  loop=(now:number)=>{
    requestAnimationFrame(this.loop)
    if(document.hidden)return
    const elapsed=Math.max(0,(now-this.last)/1000)
    const dt=Math.min(elapsed,.113)
    this.last=now
    this.advance(dt)
    const idle=this.phase==='home'||this.phase==='finish'
    if(!this.framePending){
      if(this.w.photo||this.dialog)return
      if(idle&&now-this.lastRender<1000/60-1.1)return
    }
    const diff=Math.min(.15,(now-this.lastRender)/1000)
    this.lastRender=now
    this.draw(Math.max(diff,0))
    this.frames++;this.period+=diff
    if(!idle&&!this.dialog&&!this.w.photo)this.w.adapt(elapsed)
    if(this.period>.66){
      if(this.settings.stats)$('statsText').textContent=Math.round(this.frames/this.period)+' FPS  '+this.w.actualWidth+' × '+this.w.actualHeight+'  '+['流畅','高','电影'][this.w.level]
      this.period=0;this.frames=0
    }
  }
}

async function init(){
  loading(19,'正在载入海岸材质')
  if(!canvas.getContext('webgl2',{alpha:false,antialias:false,powerPreference:'high-performance'}))throw new Error('GL')
  const maps=await loadMaps()
  loading(45,'正在构建曦光海峡')
  await delayFrame();await delayFrame()
  const w=new World(canvas,maps)
  loading(82,'正在校准飞行仪表')
  await delayFrame();await delayFrame()
  const game=new Game(w)
  loading(100,'航线就绪')
  await delayFrame();await delayFrame()
  $('loader').classList.add('leaving')
  window.setTimeout(()=>{$('loader').hidden=true},520)
  game.last=performance.now()
  requestAnimationFrame(game.loop)
  // Test instrumentation, when needed, is inserted only in a temporary build.
  return game
}
void init().catch(err=>{
  console.error(err)
  loading(0,err?.message==='GL'?'无法启动 WebGL 2。请在 Edge 或 Chrome 中开启硬件加速后重试。':'图形初始化失败，请刷新页面或使用支持 WebGL 2 的浏览器。')
})
