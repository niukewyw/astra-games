import {idle,Control} from './race'
import type {Settings} from './profile'
import {clamp} from './math'

export const $=<T extends HTMLElement=HTMLElement>(id:string)=>document.getElementById(id) as T
export const actionKeys=['Space','KeyA','KeyW','KeyD','KeyS','ArrowLeft','ArrowRight','ArrowUp','ArrowDown','ShiftLeft','ShiftRight','ControlLeft','ControlRight','KeyR','KeyC','Escape','KeyP','KeyF','KeyM','Enter','KeyH','KeyJ','NumpadEnter','Equal','Minus']
export class Input {
  pressed=new Set<string>()
  command:(s:string)=>void=()=>{}
  gameplay=false
  dialog=false
  photo=false
  touch=matchMedia('(pointer: coarse)').matches
  usingPad=false
  data:Control=idle()
  private joyX=0;private joyY=0
  private boosting=false;private braking=false
  private pointer=-1
  private prevButtons:number[]=[]
  private stick=$('thumb')
  private hold=$('thumbArea')
  private area=$('padZone')
  constructor(private settings:Settings){
    if(this.touch)document.body.classList.add('touch-screen')
    addEventListener('keydown',evt=>{
      const code=evt.code
      if(evt.ctrlKey||evt.altKey||evt.metaKey||!actionKeys.includes(code))return
      const element=evt.target as HTMLElement
      if(this.dialog&&['INPUT','SELECT'].includes(element?.tagName)&&code!=='Escape'&&code!=='KeyM')return
      if(this.photo&&element?.tagName==='INPUT'&&(code.startsWith('Arrow')||code==='Space'))return
      const button=element?.closest('button')
      if(button&&button.matches(':focus-visible')&&['Enter','NumpadEnter','Space'].includes(code))return
      if(this.dialog&&code.startsWith('Arrow'))return
      evt.preventDefault()
      this.pressed.add(code)
      this.usingPad=false
      if(!evt.repeat)this.command(code)
    })
    addEventListener('keyup',e=>this.pressed.delete(e.code))
    addEventListener('blur',()=>this.clear())
    addEventListener('pointerdown',e=>{
      if(e.pointerType==='touch'&&!this.touch){
        this.touch=true;document.body.classList.add('touch-screen')
      }
    },{passive:true})
    this.area.onpointerdown=e=>{
      e.preventDefault()
      if(this.pointer!==-1)return
      this.pointer=e.pointerId
      this.area.setPointerCapture(e.pointerId)
      const b=this.area.getBoundingClientRect(),r=this.hold.offsetWidth/2
      this.hold.style.left=clamp(e.clientX-b.left-r,8,Math.max(8,b.width-2*r-10))+'px'
      this.hold.style.bottom=clamp(b.bottom-e.clientY-r,8,Math.max(8,b.height-2*r-8))+'px'
      this.drag(e)
    }
    this.area.onpointermove=e=>this.drag(e)
    this.area.onlostpointercapture=()=>this.center()
    this.area.onpointerup=this.area.onpointercancel=e=>{if(this.pointer===e.pointerId)this.center()}
    for(const code of ['boostBtn','brakeBtn']){
      const el=$(code)
      const toggle=(v:boolean)=>{
        if(code==='boostBtn')this.boosting=v
        else this.braking=v
        el.classList.toggle('pressed',v)
      }
      el.onpointerdown=e=>{e.preventDefault();el.setPointerCapture(e.pointerId);toggle(true)}
      el.onlostpointercapture=el.onpointercancel=el.onpointerup=()=>toggle(false)
    }
  }
  private drag(e:PointerEvent){
    if(e.pointerId!==this.pointer)return
    const b=this.hold.getBoundingClientRect(),r=b.width*.37
    const dx=e.clientX-b.left-b.width/2,dy=e.clientY-b.top-b.height/2
    const ratio=Math.min(1,r/Math.max(Math.hypot(dx,dy),.001))
    this.joyX=this.deadzone(dx*ratio/r)
    this.joyY=this.deadzone(-dy*ratio/r)
    this.stick.style.transform='translate('+dx*ratio+'px,'+dy*ratio+'px)'
  }
  private deadzone(n:number){
    return Math.sign(n)*clamp((Math.abs(n)-.135)/.865)
  }
  private center(){
    this.joyX=this.joyY=0;this.pointer=-1;this.stick.style.transform=''
    this.hold.style.left=this.hold.style.bottom=''
  }
  clear(){
    this.pressed.clear()
    this.center()
    this.boosting=this.braking=false
    $('boostBtn').classList.remove('pressed');$('brakeBtn').classList.remove('pressed')
  }
  has(...keys:string[]){return keys.some(k=>this.pressed.has(k))}
  sample(){
    const pad=Array.from(navigator.getGamepads?.()??[]).find(p=>p&&p.connected&&p.mapping==='standard')
    let x=Number(this.has('KeyD','ArrowRight'))-Number(this.has('KeyA','ArrowLeft'))+this.joyX
    let y=Number(this.has('KeyW','ArrowUp'))-Number(this.has('KeyS','ArrowDown'))+this.joyY
    let boost=this.has('Space')||this.boosting
    let brake=this.has('ShiftLeft','ShiftRight')||this.braking
    if(pad){
      const p=(n:number)=>pad.buttons[n]?.pressed||false
      x+=this.deadzone(pad.axes[0]||0);y-=this.deadzone(pad.axes[1]||0)
      boost=boost||pad.buttons[7]?.value>.23||p(0)
      brake=brake||pad.buttons[6]?.value>.23
      const actions:[number,string][]=[[9,'Escape'],[3,'KeyC'],[2,'KeyR'],[1,'Back'],[0,'Enter'],[12,'Up'],[13,'Down'],[14,'Left'],[15,'Right']]
      for(const [j,code] of actions){
        if(p(j)&&!this.prevButtons[j]){
          this.usingPad=true
          this.command(code)
        }
        this.prevButtons[j]=Number(p(j))
      }
    }else this.prevButtons=[]
    this.data.x=clamp(x,-1,1);this.data.y=clamp(y,-1,1)
    this.data.boost=boost;this.data.brake=brake
    return this.data
  }
}
