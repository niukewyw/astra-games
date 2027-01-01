import {V,TAU,sin,cos,clamp,lerp,max,min,hypot,abs,round,atan2} from './lib'
import {areaAt,POI} from './island'
import {Panel,panels,el,hours,hoursIcon,icon} from './panels'
import {Chart} from './chart'
import type {World} from './world'
import type {Focus} from './journey'
import type {Controller} from './input'

export function content(tag:Element,text:string){
  if(tag.textContent!==text)tag.textContent=text
}
const label=(id:string,text:string)=>content(el(id),text)
type Toast={name:string;letter:boolean}
export class UI{
  panel:Panel=''
  stack:Panel[]=[]
  chart:Chart
  place=0
  hide=false
  cue=''
  toastTime=0
  noticeTime=0
  toast:Toast[]=[]
  private point=V()
  private goal=document.createElement('div')
  private residents:HTMLDivElement[]=[]
  private time=0
  private lastTask=''
  private lastHint=''
  private topHint=''
  private controlHint=0
  private frame=0
  private clock=0
  private fps=0
  private buildTimer=0
  private state=''
  private updateMap=false
  private lastGoal=''
  constructor(public w:World,public control:Controller){
    this.chart=new Chart(w)
    const stack=el('marks')
    this.goal.className='flag'
    stack.appendChild(this.goal)
    for(const f of w.j.people){
      const label=document.createElement('div')
      label.className='flag';label.innerHTML='<span class="person">'+f.label+'</span>'
      stack.appendChild(label);this.residents.push(label)
    }
    this.sync()
  }
  reset(){
    this.lastTask=this.lastHint=''
    this.toastTime=this.noticeTime=0
    this.toast=[]
    for(const id of ['found','arrival','notice','helpTip'])el(id).hidden=true
  }
  sync(){
    const {mode,setting:s,m,j}=this.w
    document.body.dataset.scene=mode
    const panel=this.panel
    const clean=this.hide&&!panel
    el('home').hidden=mode!=='menu'||!!panel
    el('hud').hidden=mode!=='play'||clean||!!panel
    el('speech').hidden=mode!=='talk'||!!panel
    el('curtain').hidden=mode!=='ending'||!!panel
    el('photoUI').hidden=mode!=='photo'||clean||!!panel
    el('stats').hidden=!s.stats||clean||!!panel
    el('overlay').hidden=!panel
    el('reveal').hidden=!(clean&&this.control.touch)
    if(mode==='photo'&&!this.hide){
      label('vistaName',this.w.rig.subject)
      el<HTMLInputElement>('lens').value=String(this.w.rig.glasses)
      el<HTMLInputElement>('bokeh').value=String(this.w.rig.aperture*100)
    }
    if(mode==='menu'){
      const {checkpoint,entered}=j.data
      const loc=areaAt(checkpoint.at[0],checkpoint.at[2])
      label('stepIn',entered?'继续旅程':'启程')
      el('last').hidden=!entered
      if(entered)label('last',loc.name+'　·　'+j.chapter)
    }
    if(mode==='play'&&!clean&&!panel){
      this.chart.miniature(this.time,true)
      this.updateMap=false
    }
    document.querySelectorAll('.sunUse').forEach(use=>use.setAttribute('href','#'+hoursIcon[s.hour]))
    document.querySelectorAll('.soundUse').forEach(use=>use.setAttribute('href',s.mute?'#mute':'#sound'))
    document.querySelectorAll('.hourText').forEach(p=>content(p,hours[s.hour]))
  }
  open(panel:Panel,remember=true){
    if(remember&&this.panel&&this.panel!==panel)this.stack.push(this.panel)
    this.panel=panel
    this.control.clear()
    this.hide=false
    if(panel==='map'){
      const f=this.w.j.target
      this.place=f?.type==='bell'?[1,2,4][f.index]:f?.type==='station'?f.index:f?.type==='end'?3:0
    }
    this.paint()
    this.sync()
    if(panel==='map')this.chart.large()
  }
  back(){
    const p=this.stack.pop()??''
    this.open(p,false)
  }
  leave(){
    this.stack.length=0
    this.open('',false)
  }
  paint(){
    el('overlay').innerHTML=panels(this.panel,this.w,this.place,this.control.touch)
    if(this.panel==='map')this.chart.large()
  }
  say(name:string,role:string,text:string,index:number,n:number){
    label('who',name);label('role',role);label('line',text)
    label('counter',index+1+' / '+n)
    content(document.querySelector('.continue span')!,index+1===n?'收起':'继续')
    this.sync()
  }
  hint(s:string,seconds=3.6){
    this.topHint=s;this.controlHint=seconds
  }
  notice(s:string,t=2.57){
    label('notice',s)
    el('notice').hidden=false
    this.noticeTime=t
  }
  event(name:string,letter:boolean){
    this.toast.push({name,letter})
    this.updateMap=true
  }
  private toasts(dt:number){
    this.toastTime-=dt
    if(this.toastTime<=0){
      el('found').hidden=el('arrival').hidden=true
      const q=this.toast.shift()
      if(q){
        this.toastTime=q.letter?2.439:2.781
        if(q.letter){
          content(document.querySelector('#found span')!,'风笺　'+q.name)
          el('found').hidden=false
        }else{
          content(document.querySelector('#arrival p')!,'初次到访')
          content(document.querySelector('#arrival h2')!,q.name)
          el('arrival').hidden=false
        }
      }
    }else{
      const alpha=String(clamp(this.toastTime*2.61))
      el('arrival').style.opacity=el('found').style.opacity=alpha
    }
  }
  private flags(act:Focus|null){
    const {j,m,cam,rig}=this.w
    const f=this.w.setting.guidance?j.target:null
    const pos=m.p,wide=innerWidth,tall=innerHeight,u=this.point
    const padding=Math.min(91,wide*.091)
    const place=(obj:HTMLElement,x:number,y:number)=>{
      obj.style.transform='translate3d('+round(x)+'px,'+round(y)+'px,0) translate(-50%,-100%)'
    }
    let goalVisible=false
    if(f&&!(act&&act.index===f.index&&f.type===act.type)){
      const dx=f.x-pos.x,dz=f.z-pos.z
      const dist=hypot(dx,dz,f.y-pos.y)
      if(dist>1.515){
        u.set(f.x,f.y+(f.type==='npc'?2.467:2.371),f.z).project(cam)
        const x=wide*(.5+u.x*.5),y=tall*(.5-u.y*.5)
        const inside=u.z<1&&u.z>0&&x>padding&&x<wide-padding&&y>tall*.156&&y<tall*.843
        const az=atan2(dx,-dz)-rig.heading
        const n=round(dist)+' m'
        goalVisible=true
        const signature=inside?f.type:'off'
        if(this.lastGoal!==signature){
          this.goal.innerHTML=inside?'<span class="dial"></span><span class="point"></span>':'<span class="arrow">'+icon('goto')+'</span><span class="dial"></span>'
          this.lastGoal=signature
        }
        content(this.goal.querySelector('.dial')!,n)
        if(inside)place(this.goal,x,y)
        else{
          const ax=sin(az),ay=-cos(az)
          const arrow=this.goal.querySelector<HTMLElement>('.arrow')!
          const close=u.z>0&&u.z<1
          // Blend the projected bearing toward the compass as the target
          // passes the camera plane. Do not drag a marker through the map.
          const blend=close?clamp((max(abs(u.x),abs(u.y))-1.13)*.49):1
          const xx=lerp(clamp(x,padding,wide-padding),wide*.5+ax*(wide*.5-padding),blend)
          const yy=lerp(clamp(y,tall*.256,tall*.82),tall*.536+ay*tall*.289,blend)
          const angle=atan2(yy-tall*.5,xx-wide*.5)
          const overMap=xx<min(208,wide*.213)&&yy<min(274,tall*.361)
          place(this.goal,xx,overMap?min(tall*.49,264):yy)
          arrow.style.transform='rotate('+angle+'rad)'
        }
      }
    }
    if(this.goal.hidden===goalVisible)this.goal.hidden=!goalVisible
    this.residents.forEach((obj,i)=>{
      const a=j.people[i]
      let visible=hypot(a.x-pos.x,a.z-pos.z,a.y-pos.y)<=10.861&&this.w.objects.actors[i].root.visible
      if(f&&f.type==='npc'&&f.index===i&&!(act&&act.index===i))visible=false
      if(visible){
        u.set(a.x,a.y+this.w.objects.actors[i].height+.206,a.z).project(cam)
        visible=u.z>0&&u.z<1&&abs(u.x)<.94&&abs(u.y)<.81
        if(visible)place(obj,(.5+u.x*.5)*wide,(.5-u.y*.5)*tall)
      }
      if(obj.hidden===visible)obj.hidden=!visible
    })
  }
  private message(act:Focus|null){
    const {m,j}=this.w
    const touch=this.control.touch,pad=this.control.gamepad
    if(!this.w.setting.guidance)return ''
    if(m.state==='swim')return touch?'靠近栈桥，向前游并按住跳跃攀上岸':'靠近码头，向前游并按住空格攀上岸'
    if(m.state==='climb')return touch?'摇杆向上攀爬，向下键放手':'W　向上攀爬　　　X　放手　　　空格　蹬墙'
    if(m.state==='sit')return '移动即可起身'
    if(m.state==='glide'){
      if(m.thermal>.246)return '松开方向，乘气流上升'
      return touch?'朝目的地滑翔，向下键收翼':'Shift　加速　　　X　收翼'
    }
    if(m.thermal>.259)return touch?'上升气流　·　按住跳跃，松开方向':'上升气流　·　按住空格，松开方向'
    if(m.state==='air'&&m.v.y<1.5&&m.altitude>2.5)return touch?'再点一次跳跃，展开滑翔翼':'空格　展开滑翔翼'
    if(this.controlHint>0)return this.topHint
    if(m.exhaustion)return '体力不足，稍作休息'
    if(act)return ''
    if(m.safeGround&&m.nearWall)return touch?'靠墙向前跳可攀爬':'贴墙向前跳　·　按 W 攀爬'
    const t=j.data.time
    if(t<6.3)return touch?'左侧摇杆移动，拖动画面转向':pad?'左摇杆移动　·　右摇杆转向　·　RB 疾跑':'W A S D　移动　·　拖动画面转向　·　C 回正'
    if(t<11.6)return touch?'点击小地图，查看旅程':'M　海岛图　·　I　旅行手册　·　P　留影'
    return ''
  }
  refresh(dt:number,frameTime=dt){
    const {w}=this,{m,j}=w
    this.time+=dt;this.frame++
    if(this.noticeTime>0){
      this.noticeTime-=dt
      if(this.noticeTime<=0)el('notice').hidden=true
    }
    if(!el('stats').hidden){
      this.clock+=frameTime
      if(this.clock>.49){
        this.fps=round(this.frame/this.clock)
        this.frame=this.clock=0
        label('stats',this.fps+' FPS   '+w.wide+' × '+w.tall+'   '+['流畅','均衡','电影'][w.tier])
      }
    }else{this.clock=this.frame=0}
    if(w.mode==='ending'){
      el('finalSay').style.opacity=String(clamp((w.beat-3.02)*.82))
      return
    }
    if(w.mode!=='play'||this.panel)return
    this.controlHint-=dt
    this.toasts(dt)
    if(this.hide)return
    const act=j.nearby(m)
    this.flags(act)
    this.chart.miniature(this.time,this.updateMap);this.updateMap=false
    label('chapter',j.chapter);label('task',j.task)
    label('bearing',['N','NE','E','SE','S','SW','W','NW'][(round(w.rig.heading/TAU*8)+8)%8])
    label('nBells',j.count+' / 3');label('nNotes',j.leafCount+' / 16')
    const meter=document.querySelector<HTMLElement>('#stamina .meter i')!
    meter.style.transform='scaleX('+clamp(m.stamina*.01)+')'
    meter.style.backgroundColor=m.exhaustion||m.strained?'#ffab79':'#a0ead7'
    content(document.querySelector('#stamina small')!,String(round(m.stamina)))
    el('do').hidden=!act
    if(act){
      content(document.querySelector('#do span')!,act.type==='end'?(j.count===3?'投递回信':'查看铜匣'):act.type==='bell'?'取回'+act.label:act.type==='npc'?'与'+act.label+'交谈':act.label)
      content(document.querySelector('#do kbd')!,this.control.gamepad?'X':'E')
    }
    const flying=m.state==='glide'||m.state==='climb'||m.state==='air'&&m.altitude>2.5
    el('flight').hidden=!flying
    if(flying)label('flight','海拔 '+m.p.y.toFixed(1)+' m　'+(m.v.y>=0?'↑ ':'↓ ')+abs(m.v.y).toFixed(1)+' m/s')
    const message=this.message(act)
    if(message!==this.lastHint||el('helpTip').hidden===!!message){
      el('helpTip').hidden=!message
      label('helpTip',message);this.lastHint=message
    }
  }
}
