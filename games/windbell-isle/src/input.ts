import {clamp,hypot,min,max,abs} from './lib'
import {Movement,TravelInput} from './travel'
import type {World} from './world'

const keymap:Record<string,string>={
 Enter:'enter',NumpadEnter:'enter',Escape:'back',Space:'jump',KeyE:'act',KeyX:'drop',KeyC:'center',
 KeyH:'hide',KeyM:'map',KeyP:'photo',KeyB:'vista',KeyJ:'snapshot',KeyF:'full',KeyR:'rescue',KeyT:'hour',
 KeyV:'mute',KeyI:'help',KeyO:'options',KeyQ:'cycle',KeyG:'wing',Tab:'map'
}
const goPhoto=(key:string)=>['KeyB','KeyJ','KeyP','KeyT','KeyH','KeyG','KeyC'].includes(key)
const allow=new Set(['ShiftLeft','ShiftRight','KeyA','KeyW','KeyS','KeyD','ArrowLeft','ArrowUp','ArrowRight','ArrowDown','Equal','Minus','KeyZ','KeyY'])
const button=['jump','drop','act','cycle','','','','','map','pause','center','center','hour','photo','cycle','cycle']
const nz=(v:number)=>abs(v)<.147?0:(v-Math.sign(v)*.147)/.853

export class Controller{
  keys=new Set<string>()
  touches=new Map<number,string>()
  joy={x:0,z:0}
  gamepad=false
  gameXY={x:0,z:0}
  pressed=false
  dropping=false
  switching=false
  touch=matchMedia('(pointer:coarse)').matches
  private was=new Set<number>()
  private down=new Set<number>()
  private rotate=new Map<number,[number,number]>()
  private stickId=-1
  private lastFrame=false
  private anchor={x:0,y:0,r:0}
  private knob=document.querySelector<HTMLElement>('#stick i')!
  private bind=document.querySelector<HTMLElement>('#stick')!
  private point=false
  constructor(public w:World,private action:(key:string)=>void,private blocked:()=>boolean){
    const stage=w.r.domElement
    if(this.touch)document.body.dataset.touch='yes'
    window.addEventListener('keydown',e=>{
      if(e.ctrlKey||e.altKey||e.metaKey||e.isComposing)return
      const el=e.target as HTMLElement
      const form=el.closest('input,button,select')
      if(e.code==='Tab'&&this.blocked())return
      if(form&&e.code!=='Escape'&&e.code!=='KeyM'){
        if((el.matches('input,select')&&!(this.w.mode==='photo'&&goPhoto(e.code)))||['Enter','Space'].includes(e.code))return
      }
      const go=keymap[e.code]
      if(!go&&!allow.has(e.code))return
      e.preventDefault()
      if(e.repeat||this.keys.has(e.code))return
      this.keys.add(e.code)
      if(go)this.action(go)
    })
    window.addEventListener('keyup',e=>this.keys.delete(e.code))
    window.addEventListener('blur',()=>this.clear())
    window.addEventListener('contextmenu',e=>e.preventDefault())
    window.addEventListener('pointerdown',e=>{
      if(e.pointerType==='touch'){
        document.body.dataset.touch='yes';this.touch=true
      }
      this.point=true
    },{capture:true})
    stage.addEventListener('pointerdown',e=>{
      if(!this.canAim)return
      e.preventDefault()
      stage.setPointerCapture(e.pointerId)
      this.rotate.set(e.pointerId,[e.clientX,e.clientY])
    })
    stage.addEventListener('pointermove',e=>{
      const old=this.rotate.get(e.pointerId)
      if(!old||!this.canAim)return
      const x=e.clientX,y=e.clientY,dx=x-old[0],dy=y-old[1]
      if(this.rotate.size>1){
        const other=[...this.rotate.entries()].find(t=>t[0]!==e.pointerId)![1]
        const d=hypot(old[0]-other[0],old[1]-other[1]),n=hypot(x-other[0],y-other[1])
        if(d>5&&n>5)w.rig.zoom(clamp(Math.log(d/n),-.2,.2))
        if(w.mode==='photo')w.rig.offset(-dx*.004,dy*.004)
      }else if(w.mode==='photo'&&e.buttons===2)w.rig.offset(-dx*.0039,dy*.0039)
      else{
        const scale=(e.pointerType==='touch'?4.468:3.116)/max(414,min(1196,innerHeight))
        w.rig.turn(dx*scale,dy*scale*.851)
      }
      old[0]=x;old[1]=y
    })
    stage.addEventListener('wheel',e=>{
      if(this.canAim){e.preventDefault();w.rig.zoom(clamp(.00147*e.deltaY,-.3,.3))}
    },{passive:false})
    this.bind.addEventListener('pointerdown',e=>{
      e.preventDefault()
      if(this.stickId!==-1)return
      this.bind.setPointerCapture(e.pointerId);this.stickId=e.pointerId
      const rect=this.bind.getBoundingClientRect()
      this.anchor={x:rect.x+rect.width*.5,y:rect.y+rect.height*.5,r:rect.width*.384}
      this.slide(e)
    })
    this.bind.addEventListener('pointermove',e=>this.slide(e))
    for(const el of document.querySelectorAll<HTMLButtonElement>('#actions button')){
      el.addEventListener('pointerdown',e=>{
        e.preventDefault()
        el.setPointerCapture(e.pointerId)
        const key=el.dataset.key!
        this.touches.set(e.pointerId,key);el.classList.add('down')
        if(keymap[key])this.action(keymap[key])
      })
      el.addEventListener('lostpointercapture',()=>el.classList.remove('down'))
    }
    const end=(e:PointerEvent)=>{
      this.touches.delete(e.pointerId)
      this.rotate.delete(e.pointerId)
      if(this.stickId===e.pointerId)this.rest()
    }
    window.addEventListener('pointerup',end)
    window.addEventListener('pointercancel',end)
    window.addEventListener('lostpointercapture',end)
    document.addEventListener('click',e=>{
      const b=(e.target as Element).closest<HTMLElement>('[data-go]')
      if(!b)return
      const key=b.dataset.go
      if(key){e.preventDefault();b.blur();this.action(key)}
    })
    window.addEventListener('pointerup',()=>this.point=false)
  }
  private get canAim(){return !this.blocked()&&(this.w.mode==='play'||this.w.mode==='photo')}
  private rest(){
    this.stickId=-1;this.joy.x=this.joy.z=0
    this.knob.style.transform=''
  }
  private slide(e:PointerEvent){
    if(this.stickId!==e.pointerId)return
    const {x,y,r}=this.anchor
    const dx=e.clientX-x,dy=e.clientY-y,u=max(r,hypot(dx,dy))
    this.joy.x=dx/u;this.joy.z=-dy/u
    this.knob.style.transform='translate('+dx/u*r+'px,'+dy/u*r+'px)'
  }
  has(k:string){
    return this.keys.has(k)||[...this.touches.values()].includes(k)
  }
  clear(){
    this.keys.clear();this.touches.clear();this.rotate.clear();this.rest()
    this.pressed=this.dropping=false
    this.gameXY.x=this.gameXY.z=0
    for(const el of document.querySelectorAll('#actions .down'))el.classList.remove('down')
  }
  poll(dt:number){
    const {w}=this
    const pad=navigator.getGamepads?.()?.[0]
    const axis=(i:number)=>pad?nz(pad.axes[i]??0):0
    this.gamepad=!!pad
    this.down.clear()
    if(pad)for(let i=0;i<pad.buttons.length;i++){
      if(pad.buttons[i].pressed){
        this.down.add(i)
        if(!this.was.has(i)&&button[i]){
          let choice=button[i]
          const focus=document.activeElement as HTMLElement
          if(this.blocked()||w.mode==='menu'){
            const panel=document.querySelector<HTMLElement>(this.blocked()?'#overlay':'#home')!
            const items=[...panel.querySelectorAll<HTMLElement>('button:enabled:not([hidden]), input, select')]
            if(i===0){
              if(items.includes(focus))focus.click()
              else this.action('enter')
              continue
            }
            if(i===1||i===9&&this.blocked())choice='back'
            else if(i>=12&&i<=15){
              const idx=items.indexOf(focus),step=i===12||i===14?-1:1
              items[(idx+step+items.length)%items.length]?.focus()
              continue
            }
          }
          this.action(choice)
        }
      }
    }
    const prev=this.was;this.was=this.down;this.down=prev
    this.gameXY.x=axis(0);this.gameXY.z=-axis(1)
    if(!this.canAim)return
    const k=2.134*dt
    const dx=+this.has('ArrowRight')-+this.has('ArrowLeft')+axis(2)
    const dy=+this.has('ArrowDown')-+this.has('ArrowUp')+axis(3)
    w.rig.turn(dx*k,dy*k*.691)
    const zoom=+this.has('Minus')-+this.has('Equal')
    if(zoom)w.rig.zoom(zoom*dt*1.612)
    if(w.mode==='photo'){
      const z=this.has('ShiftLeft')?5.66:1.173
      w.rig.offset((+this.has('KeyD')-+this.has('KeyA')+this.gameXY.x)*dt*z,(+this.has('KeyW')-+this.has('KeyS')+this.gameXY.z)*dt*z)
    }
  }
  motion():TravelInput{
    const leap=this.pressed,drop=this.dropping
    this.pressed=this.dropping=false
    return {
      x:clamp(+this.has('KeyD')-+this.has('KeyA')+this.joy.x+this.gameXY.x,-1,1),
      z:clamp(+this.has('KeyW')-+this.has('KeyS')+this.joy.z+this.gameXY.z,-1,1),
      heading:this.w.rig.heading,dash:this.has('ShiftLeft')||this.has('ShiftRight')||this.was.has(5)||this.was.has(7),
      hold:this.has('Space')||this.was.has(0),leap,drop:drop||this.has('KeyX')||this.was.has(1)
    }
  }
}
