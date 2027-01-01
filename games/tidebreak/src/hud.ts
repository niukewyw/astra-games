import * as THREE from 'three'
import {clamp,pad,formatTime} from './math'
import {gates,FINISH,SECTORS,MARSHAL} from './course'
import {Race,RaceEvent,rating,RecordRun} from './race'
import {Settings,Phase} from './profile'
import type {World} from './world'
import {$} from './input'

const content=(id:string,s:string)=>{
  const el=$(id)
  if(el.textContent!==s)el.textContent=s
}
const seconds=(v:number)=>(v>=0?'+':'−')+Math.abs(v).toFixed(2)+' 秒'
export class HUD {
  private ticks:HTMLElement[]=[]
  private time=0;private note=0;private lastCount=-1
  private target=new THREE.Vector3()
  private center=new THREE.Vector3()
  private lastGate=-1
  private previous:RecordRun|null=null
  private hud=$('hud')
  private marker=$('marker')
  private range=$('gateRange')
  private result=$('feedback')
  private progress=$('trackFill')
  private pointer=$('shipTick')
  private timer=$('countdown')
  private alt=$('altFill')
  private power=$('powerFill')
  constructor(){
    for(const g of gates){
      const e=document.createElement('i')
      e.style.left=(g.s/FINISH*100)+'%'
      $('ticks').append(e);this.ticks.push(e)
    }
  }
  reset(record:RecordRun|null){
    this.time=0;this.note=0;this.lastCount=-1;this.lastGate=-1
    this.previous=record
    content('timeText','00:00.00')
    content('gates','00')
    content('speedText','0')
    content('penalty','')
    this.result.classList.remove('on')
    $('notice').classList.remove('on')
    for(let i=0;i<this.ticks.length;i++)this.ticks[i].className=(i+1)%8===0?'major':''
  }
  notify(text:string,time=1.6){
    this.note=time
    content('notice',text)
    $('notice').classList.add('on')
  }
  event(e:RaceEvent,r:Race){
    if(e.type==='finish')return
    if(e.type==='sector'){
      this.notify('进入 '+SECTORS[e.n],2);return
    }
    if(e.type==='boost')return
    let a='',b='',bad=false
    if(e.type==='wall'){a='擦撞岩壁';b='+1.00 秒';bad=true}
    else if(e.type==='splash'){a='触水减速';b='拉升机头';bad=true}
    else {
      const isPerfect=e.type==='perfect'
      const pass=e.type!=='miss'
      a=pass?isPerfect?'完美穿门':'成功穿门':'错过航门'
      b=pass?(isPerfect?'+33%':'+22%')+' 能量'+(r.combo>1?'　×'+r.combo:''):'+2.00 秒'
      bad=!pass
      this.ticks[e.n-1].classList.add(pass?'hit':'miss')
      if(this.previous){
        const delta=r.time-this.previous.splits[e.n-1]
        this.notify('对比最佳　'+seconds(delta),1.38)
      }
    }
    this.time=1.12
    this.result.querySelector('strong')!.textContent=a
    this.result.querySelector('span')!.textContent=b
    this.result.classList.toggle('bad',bad)
    this.result.classList.remove('on')
    void this.result.offsetWidth
    this.result.classList.add('on')
  }
  showResults(r:Race,pb:RecordRun|null,saved:boolean){
    const rank=rating(r.time)
    content('resultTime',formatTime(r.time))
    content('rank',rank)
    content('resultGates',r.passed+' / '+gates.length)
    content('perfect',String(r.perfect))
    $('peak').innerHTML=Math.round(r.peakSpeed*3.6)+' <small>KM/H</small>'
    content('cost','+'+r.penalty.toFixed(2)+' s')
    const faster=pb?r.time<pb.time:true
    const diff=pb?Math.abs(pb.time-r.time):0
    content('improvement',!saved&&faster?'已记录本次成绩，浏览器禁止本地保存':
      !pb?'首次完赛 · 已记录飞行轨迹':faster?'刷新个人最佳　快了 '+diff.toFixed(2)+' 秒':'个人最佳　'+formatTime(pb.time)+'　+'+diff.toFixed(2)+' 秒')
    const next=MARSHAL['SABC'.indexOf(rank)-1]
    content('goalText',rank==='S'?(r.perfect===24?'全程完美穿门，获得最高评级。':'已获最高评级。试试从每道航门的中心穿过。'):
      '再快 '+(r.time-next).toFixed(2)+' 秒可获 '+('SABC'['SABC'.indexOf(rank)-1])+' 级。'+(r.penalty>0?'减少漏门和碰撞能缩短用时。':'贴海补能，延长推进时间。'))
  }
  private mark(world:World,r:Race,phase:Phase,count:number){
    const g=r.gate,cam=world.cam
    const d=g.s-r.s
    const w=world.displayWidth,h=world.displayHeight
    this.center.set(g.x,g.y,-g.s).project(cam)
    this.target.set(g.x,g.y+g.r+1.43,-g.s).project(cam)
    const cx=(this.center.x*.5+.5)*w,cy=(.5-this.center.y*.5)*h
    let x=(this.target.x*.5+.5)*w,y=(.5-this.target.y*.5)*h
    const near=d<38&&cx>0&&cx<w&&cy>0&&cy<h
    this.marker.hidden=near||r.finished||phase==='grid'||r.raw<.825
    if(this.marker.hidden)return
    const px=clamp(x,w*.088,w*.912),py=clamp(y,h*.21,h*.764)
    const outside=cx<w*.023||cx>w*.977||cy<h*.04||cy>h*.96
    this.marker.classList.toggle('off',outside)
    if(outside)this.marker.style.setProperty('--arrow',(Math.atan2(cy-h*.5,cx-w*.5)-Math.PI*.25)+'rad')
    this.marker.style.transform='translate3d('+Math.round(px)+'px,'+Math.round(py)+'px,0)'
    const climb=g.y-r.y
    const sign=Math.abs(climb)<5.6?'':climb>0?'↑ ':'↓ '
    const txt=(g.finish?'终点　':'')+sign+Math.max(0,Math.round(d))+' m'
    if(this.range.textContent!==txt)this.range.textContent=txt
  }
  draw(world:World,r:Race,phase:Phase,count:number,dt:number,touch:boolean,held:boolean,config:Settings){
    if(phase!=='grid'&&phase!=='play'||held)return
    this.time-=dt;this.note-=dt
    if(this.note<=0)$('notice').classList.remove('on')
    if(this.time<=0)this.result.classList.remove('on')
    this.hud.classList.toggle('touch',touch)
    $('touch').hidden=!touch
    const grid=phase==='grid'
    const c=grid?Math.ceil(count):r.raw<.76?0:-1
    if(this.lastCount!==c){
      this.lastCount=c;this.timer.hidden=c<0
      if(c>=0)this.timer.innerHTML='<b>'+(c||'GO')+'</b>'
    }
    $('keyHelp').classList.toggle('on',!touch&&r.raw<(this.previous?1.64:6.2))
    content('speedText',String(grid?0:Math.round(r.speed*3.6)))
    content('timeText',formatTime(r.time))
    content('penalty',r.penalty>0?'+'+r.penalty+'s':'')
    content('gates',pad(r.passed))
    content('altText',pad(Math.round(r.y)))
    content('skim',r.gliding?'贴海充能':'目标 '+pad(Math.round(r.gate.y))+' M')
    content('powerText',Math.round(r.energy*100)+'%')
    content('powerState',r.depleted?'充能中':r.powering?'推进中':r.braking>.5?'减速中':'推进就绪')
    this.hud.classList.toggle('powering',r.powering)
    this.hud.classList.toggle('empty',r.depleted)
    this.hud.classList.toggle('skim',r.gliding)
    this.alt.style.width=(r.y/44*100).toFixed(2)+'%'
    this.power.style.width=(r.energy*100).toFixed(2)+'%'
    const pc=(r.s/FINISH*100).toFixed(3)+'%'
    this.pointer.style.left=pc;this.progress.style.width=pc
    content('remain',((FINISH-r.s)/1000).toFixed(2)+' KM')
    if(r.index!==this.lastGate){
      this.lastGate=r.index
      content('sector',pad(r.sector+1)+'　'+SECTORS[r.sector])
      $('targetAlt').style.left=(r.gate.y/44*100)+'%'
    }
    this.mark(world,r,phase,count)
  }
}
