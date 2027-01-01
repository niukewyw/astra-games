import * as T from 'three'
import {World} from './world'
import {plumes,readSettings,savePart,blank,Focus,cast,notes,lastLines,unseal,Setting,initialHeading} from './journey'
import {UI} from './ui'
import {Controller} from './input'
import {AudioScene} from './audio'
import {el,Panel,hours} from './panels'
import {POI,areaAt} from './island'
import {DT,StepEvent} from './travel'
import {facing} from './camera'
import {min,max,abs,hypot,atan2,sin,cos,clamp} from './lib'

const waitFrame=()=>new Promise<void>(ok=>requestAnimationFrame(()=>ok()))
const stage=el<HTMLCanvasElement>('stage')
async function progress(n:number,s:string){
  if(__QA__)performance.mark(s)
  el('bar').style.width=Math.round(n*100)+'%'
  el('phase').textContent=s
  await waitFrame()
}
function error(text:string){
  el('loader').hidden=false;el('phase').textContent=text
  el('retry').hidden=false;el('retry').onclick=()=>location.reload()
}
async function fullscreen(){
  if(document.fullscreenElement)await document.exitFullscreen()
  else await document.documentElement.requestFullscreen()
}

type Conversation={name:string;role:string;lines:string[];who:number;index:number;end:boolean}
export class Game{
  input:Controller
  audio:AudioScene
  ui:UI
  story:Conversation|null=null
  private elapsed=0
  private last=0
  private bath=0
  private dirty=true
  private delay=0
  private interrupted=false
  private rescueAt=-5
  private frameCount=0
  private stamp=0
  private posting=false
  private onScreen=true
  private softReset=false
  private playing=false
  constructor(public w:World){
    this.audio=new AudioScene(w.setting)
    this.input=new Controller(w,go=>this.action(go),()=>!!this.ui?.panel)
    this.ui=new UI(w,this.input)
    w.m.stepEvent=(e,n)=>this.event(e,n)
    window.addEventListener('resize',()=>{
      w.resize();this.dirty=true
      if(this.ui.panel==='map')this.ui.chart.large()
    })
    document.addEventListener('visibilitychange',()=>this.visibility(document.hidden))
    window.addEventListener('pagehide',()=>this.visibility(true))
    window.addEventListener('pageshow',()=>this.visibility(false))
    window.addEventListener('blur',()=>{
      if(!this.ui.panel&&w.mode==='play')this.pause()
    })
    window.addEventListener('keydown',e=>{
      if(!e.metaKey&&!e.ctrlKey)this.audio.unlock()
    },{capture:true})
    window.addEventListener('pointerdown',()=>this.audio.unlock(),{capture:true})
    el('overlay').addEventListener('input',e=>this.updateSettings(e.target as HTMLInputElement))
    el('overlay').addEventListener('click',e=>{
      if(e.target===el('overlay'))this.action('back')
    })
    el('highRes').hidden=!w.largeStill
    const lens=el<HTMLInputElement>('lens'),aperture=el<HTMLInputElement>('bokeh')
    lens.oninput=()=>{w.rig.glasses=+lens.value}
    aperture.oninput=()=>{w.rig.aperture=+aperture.value/100}
    stage.addEventListener('webglcontextlost',e=>{
      e.preventDefault();this.persist();this.audio.suspend(true);this.interrupted=true
      error('图形设备暂时中断。可重新载入，并在设置中选择较低画质。')
    })
  }
  get m(){return this.w.m}
  get j(){return this.w.j}
  private visibility(hidden:boolean){
    if(hidden){
      this.persist()
      if(!this.ui.panel&&this.w.mode==='play')this.pause()
    }
    this.audio.suspend(hidden);this.onScreen=!hidden
    this.last=0
  }
  private updateSettings(input:HTMLInputElement){
    const key=input.dataset.pref as keyof Setting
    if(!key)return
    const {w,ui}=this
    const s=w.setting
    if(key==='quality'){
      s.quality=input.value as Setting['quality'];w.resize()
    }else if(key==='hour')w.hour(+input.value)
    else if(key==='wing')w.wing(+input.value)
    else if(key==='sensitivity'||key==='sound'||key==='music'){
      s[key]=+input.value/100
      if(input.nextElementSibling)input.nextElementSibling.textContent=input.value+'%'
      if(key==='sound')this.audio.tap()
    }else s[key]=input.checked
    this.audio.unlock()
    if(!savePart('settings',s))ui.notice('此窗口只会保留本次设置')
    this.dirty=true;ui.sync()
  }
  private persist(){
    if(this.w.mode!=='menu'&&this.j.data.entered)this.j.persist(this.m,this.w.rig.playerHeading)
  }
  private event(e:StepEvent,n:number){
    this.audio.step(e,n,this.m);this.w.fx.event(this.m,e,n)
    if(e==='hard'&&n>.77)this.ui.hint('落地过重，体力受损',1.84)
    if(e==='empty')this.ui.notice('体力耗尽，请先休息',1.94)
    if(e==='boundary')this.ui.notice('前方海流湍急，请返回岛内',3.5)
    if(e==='thermal'&&this.m.state!=='glide')this.ui.hint('上升气流　·　按住跳跃，松开方向',3.26)
  }
  private begin(reset=false){
    const {w,j,ui}=this
    this.story=null;this.posting=false
    if(reset){
      j.data=blank();j.pinned=j.override=-1
      j.savedAt=0;j.saveOK=true
    }
    this.input.clear();ui.reset()
    const fresh=!j.data.entered
    j.data.entered=true
    w.play()
    this.audio.start();this.audio.rustle()
    this.elapsed=0;ui.leave()
    if(fresh)ui.event(POI[5].name,false)
    this.persist()
    if(!j.saveOK)ui.notice('本地存储不可用，本次旅程将在关窗后结束',5.1)
    this.last=0
  }
  private pause(){
    this.persist()
    this.ui.open('pause')
    this.delay=0;this.dirty=true
    this.audio.tap()
  }
  private returnToTitle(){
    this.persist()
    this.story=null;this.posting=false
    this.w.menu();this.ui.reset();this.ui.leave()
    this.audio.stop()
  }
  private rescue(){
    const {w,m,ui}=this
    const now=w.t
    if(now-this.rescueAt<4.31||hypot(m.p.x-m.safe[0],m.p.z-m.safe[2],m.p.y-m.safe[1])<.64){
      w.jumpTo(5);ui.notice('已返回向阳坡')
    }else{
      m.rescue();w.view(facing(m.yaw));ui.notice('已返回安全处。再按 R 回到向阳坡。')
    }
    ui.leave();this.persist();this.rescueAt=now
  }
  private talk(name:string,role:string,lines:string[],who=-1,end=false){
    this.story={name,role,lines,who,index:0,end}
    this.input.clear();this.w.mode='talk'
    this.w.conversation=who
    this.w.gesturing=1;this.delay=0
    this.ui.say(name,role,lines[0],0,lines.length)
  }
  private interact(){
    const {w,m,j,ui,audio}=this
    const f=j.nearby(m)
    if(!f)return
    const i=f.index
    if(f.type==='seat'){
      if(m.state==='sit'){m.stand();w.rig.startCut()}
      else if(f.prop){
        const b=f.prop
        m.sit(b.x+b.s*.109,b.top-.577,b.z+b.c*.109,atan2(b.s,b.c))
        w.rig.reset(facing(m.yaw)+2.337,.16,true)
      }
      audio.tap();return
    }
    const a=atan2(f.x-m.p.x,f.z-m.p.z)
    m.yaw=a;m.v.set(0,0,0)
    if(f.type==='npc'){
      if(i<cast.length){
        const who=cast[i]
        j.data.talked|=1<<i
        this.talk(who.name,who.role,unseal(i,j.data.charge,j.data.complete),i)
      }else{
        const who=j.population.members[i-cast.length].info
        this.talk(who.name,who.role,[j.data.complete?who.returning:who.reply],i)
      }
      audio.rustle()
    }else if(f.type==='bell'){
      j.data.charge|=1<<i;j.override=j.pinned=-1
      w.fx.burst(f.x,f.y+1.47,f.z,94)
      audio.bell(i)
      this.talk(f.label,'回音铃　'+j.count+' / 3',[notes[i].text])
    }else if(f.type==='end'){
      audio.rustle()
      if(j.data.complete){
        audio.bell(3,.761)
        this.talk('归航者','新收到的信',['「昨晚听到了钟。到岸时，所有的灯都还亮着。」'])
      }else if(j.count===3){
        this.talk('洛羽','最后一程',lastLines,-1,true)
      }else this.talk('长明钟','铜匣',['「要让远航的人听见钟声，请带来港口、磨坊和书屋的三段回音。」'])
    }
    this.persist()
  }
  private deliver(){
    const {w,j,ui}=this
    this.posting=true;j.data.complete=true
    j.override=j.pinned=-1
    w.mode='ending';w.beat=0;w.conversation=-1
    this.audio.bell(3);ui.sync()
    w.fx.burst(-1,46.7,-50,131,'mote',2.1)
    this.persist()
  }
  private next(skip=false){
    const s=this.story
    if(!s)return
    this.delay=0
    if(!skip&&s.index<s.lines.length-1){
      s.index++;this.ui.say(s.name,s.role,s.lines[s.index],s.index,s.lines.length)
      this.audio.tap();this.w.gesturing=1
      return
    }
    this.story=null;this.w.gesturing=0;this.w.speech=0
    if(s.end){this.deliver();return}
    this.w.conversation=-1;this.w.mode='play'
    this.ui.sync();this.w.rig.startCut()
    this.input.clear()
    if(s.who===0&&!this.j.data.complete)this.ui.hint(this.j.guide,6.36)
    else if(s.role.includes('回音铃'))this.ui.hint(this.j.guide,5.831)
  }
  private leaveEnd(){
    this.w.mode='play';this.w.beat=0;this.posting=false
    this.ui.sync();this.w.rig.startCut();this.input.clear()
    this.ui.hint('回信已送达　·　可以继续收集风笺或寻访岛民',5.67)
  }
  private photo(){
    const {w,ui}=this
    ui.hide=false
    if(w.mode==='photo'){
      w.rig.closePhoto();w.mode='play'
    }else{
      w.rig.openPhoto();w.mode='photo'
      el('notice').hidden=true
    }
    this.input.clear();ui.leave();this.audio.tap()
  }
  snapshot(high=false){
    const {w,ui,m}=this
    const download=(canvas:HTMLCanvasElement)=>{
      const area=w.rig.vista?w.rig.subject:areaAt(m.p.x,m.p.z).name
      const link=document.createElement('a')
      link.download='风铃屿-'+area+'-'+hours[w.setting.hour]+'-'+Date.now()+'.png'
      const size=canvas.width+' × '+canvas.height
      canvas.toBlob(blob=>{
        if(blob){
          link.href=URL.createObjectURL(blob)
          link.click()
          setTimeout(()=>URL.revokeObjectURL(link.href),6000)
          if(!ui.hide)ui.notice('已导出画面　'+size)
        }else ui.notice('保存未完成，请检查浏览器的下载设置')
      },'image/png')
    }
    if(high&&w.largeStill&&w.mode==='photo')w.still(download)
    else{w.draw(0);download(stage)}
  }
  action(key:string){
    const {w,ui,audio,input,j,m}=this
    const {mode,setting}=w
    this.dirty=true
    if(key==='full'){
      void fullscreen().catch(()=>ui.notice('浏览器当前无法切换全屏'))
      return
    }
    if(key==='mute'){
      setting.mute=!setting.mute;audio.unlock();savePart('settings',setting);ui.sync()
      ui.notice(setting.mute?'声音已关闭':'声音已开启',1.32);return
    }
    if(ui.panel){
      const name=ui.panel
      if(key==='back'||key===name||key==='enter'&&['pause','help','options'].includes(name)){
        ui.back();audio.tap();return
      }
      if(key==='home'){this.returnToTitle();return}
      if(key==='erase'&&name==='confirm'){this.begin(true);return}
      if(key==='photo'&&name==='pause'){this.photo();return}
      if(key==='rescue'&&name==='pause'){this.rescue();return}
      if(key==='map'&&mode!=='play')return
      if(['options','help','map','archive','confirm'].includes(key)){
        ui.open(key as Panel);audio.tap();return
      }
      if(name!=='map')return
      if(key.startsWith('place-')){
        ui.place=Number(key.slice(6));ui.paint();audio.tap();return
      }
      if(key.startsWith('bell-')){
        j.override=Number(key.slice(5));j.pinned=-1
      }else if(key==='unpin'){j.pinned=-1;j.override=-1}
      else if(key==='pin')j.pinned=j.pinned===ui.place?-1:ui.place
      else if(key==='travel'&&j.data.visited&(1<<ui.place)){
        w.jumpTo(ui.place);j.pinned=-1
        this.persist();ui.notice('抵达'+POI[ui.place].name)
        audio.rustle()
      }else return
      ui.leave();ui.hint(j.guide,4.37);audio.tap();return
    }
    if(mode==='talk'){
      if(['jump','enter','next','act'].includes(key))this.next()
      if(['skip','back','drop'].includes(key))this.next(true)
      return
    }
    if(mode==='ending'){
      if(['back','enter','jump','skip','act'].includes(key))this.leaveEnd()
      return
    }
    if(key==='wing'){
      w.wing((setting.wing+1)%plumes.length);savePart('settings',setting)
      if(!ui.hide)ui.notice('滑翔翼　'+plumes[setting.wing],1.353)
      audio.rustle();return
    }
    if(key==='hour'){
      w.hour((setting.hour+1)%3);savePart('settings',setting)
      audio.tap();ui.sync();return
    }
    if(mode!=='photo'&&(key==='options'||key==='help')){
      this.persist();ui.open(key);audio.tap();return
    }
    if(mode==='menu'){
      if(['enter','act','jump'].includes(key))this.begin()
      return
    }
    if(key==='hide'){
      ui.hide=!ui.hide;ui.sync();el('notice').hidden=true
      return
    }
    if(key==='snapshot'||key==='hires'){
      this.snapshot(key==='hires'||input.has('ShiftLeft')||input.has('ShiftRight'));return
    }
    if(key==='vista'&&mode==='photo'){
      w.rig.outlook();ui.sync();audio.tap();return
    }
    if(key==='center'){
      if(w.rig.vista){w.rig.outlook(0);ui.sync();return}
      w.rig.reset(facing(m.yaw))
      if(w.rig.photo)w.rig.offsetX=w.rig.offsetY=0
      return
    }
    if(key==='photo'||mode==='photo'&&['back','pause','drop'].includes(key)){
      this.photo();return
    }
    if(mode==='photo')return
    if(key==='back'||key==='pause'){this.pause();return}
    if(key==='map'){this.persist();ui.open('map');audio.tap();return}
    if(key==='jump')input.pressed=true
    if(key==='drop')input.dropping=true
    if(key==='rescue')this.rescue()
    if(key==='act'||key==='enter')this.interact()
    if(key==='cycle'){
      j.pinned=-1
      if(j.unlocked&&j.count<3){
        let i=j.target?.index??0
        do{i=(i+1)%3}while(j.data.charge&(1<<i))
        j.override=i
      }
      ui.hint(j.guide,5.89);audio.tap()
    }
  }
  step(dt:number,real=dt){
    const {w,m,j,ui,input,audio}=this
    input.poll(dt)
    const freeze=!!ui.panel
    if(!freeze){
      if(w.mode==='play'){
        this.elapsed+=dt
        const control=input.motion()
        let substeps=0
        while(this.elapsed>=DT-.0000001&&substeps<16){
          m.step(DT,control)
          control.leap=false
          this.elapsed-=DT;j.data.time+=DT;substeps++
        }
        if(control.leap)input.pressed=true
        if(!substeps&&control.drop)input.dropping=true
        if(this.elapsed>.18)this.elapsed=0
        j.check(m,(name,letter)=>{
          ui.event(name,letter)
          if(letter){
            w.fx.burst(m.p.x,m.p.y+.893,m.p.z,47,'mote',.832)
            audio.bell(4,.419);audio.rustle()
          }else audio.bell(5,.326)
        })
      }else if(w.mode==='talk'){
        this.delay+=dt
        w.gesturing=clamp(1-this.delay*.813)
        if(this.story&&this.story.who>=0){
          // Each written syllable has a relaxed onset and release. Punctuation
          // and the end of the printed line let the jaw settle into silence.
          const line=this.story.lines[this.story.index]
          const phase=max(0,this.delay-.173)*4.691
          const i=Math.floor(phase),char=line[i]
          const intensity=char&&!/[。！？：、，“”……\s]/.test(char)?.331+(char.charCodeAt(0)%13)*.047:0
          w.speech=intensity*(.076+.924*sin((phase-i)*Math.PI))
        }
      }else if(w.mode==='ending'){
        const prev=w.beat
        w.beat+=dt
        if(prev<2.68&&w.beat>=2.68)audio.bell(3,.834)
        if(prev<5.39&&w.beat>=5.39)audio.bell(3,.626)
        if(w.beat>9.134)this.leaveEnd()
      }
    }
    if(audio.live)audio.tick(dt,m,freeze)
    if(!freeze||this.dirty){
      w.draw(freeze?0:dt)
      this.frameCount++
    }
    ui.refresh(dt,real)
    this.dirty=false
  }
  frame=(now:number)=>{
    if(this.interrupted)return
    requestAnimationFrame(this.frame)
    const real=this.last?(now-this.last)/1000:1/60
    this.last=now
    if(!this.onScreen||real<=0)return
    if(!this.ui.panel&&this.frameCount>40)this.w.adapt(real)
    this.step(min(real,.1),real)
  }
}
async function launch(){
  if(!stage.getContext('webgl2',{antialias:false,powerPreference:'high-performance',alpha:false})){
    error('无法启动 WebGL 2。请在浏览器中开启图形加速，并使用新版 Edge 或 Chrome。');return
  }
  const r=new T.WebGLRenderer({canvas:stage,antialias:false,powerPreference:'high-performance',alpha:false})
  const w=new World(r,readSettings())
  await w.load(progress)
  const g=new Game(w)
  // Warm the compass, glyphs, map texture, translucent masks and their
  // compositor pipelines underneath the loader, without stepping the story.
  const loader=el('loader')
  loader.style.opacity='.997'
  w.mode='play';g.ui.sync()
  g.ui.event(POI[5].name,false)
  g.ui.refresh(0)
  await waitFrame();await waitFrame()
  g.ui.reset()
  w.mode='menu';g.ui.sync();g.input.clear()
  if(__QA__)Object.assign(window,{game:g})
  await progress(1,'风已入港')
  el('loader').hidden=true
  requestAnimationFrame(g.frame)
}
launch().catch(e=>{
  console.error(e)
  error('岛屿未能载入。请检查图形加速或关闭占用显存的页面后重试。')
})
