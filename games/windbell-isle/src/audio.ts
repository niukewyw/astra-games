import music from '../assets/breeze.mp3'
import {clamp,damp,max,sin,rng} from './lib'
import type {Setting} from './journey'
import {Movement,StepEvent} from './travel'
import {paved} from './island'

export class AudioScene{
  private ctx?:AudioContext
  private master?:GainNode
  private sea?:GainNode
  private breeze?:GainNode
  private fabric?:GainNode
  private flow?:GainNode
  private gust?:BiquadFilterNode
  private noise?:AudioBuffer
  private timer=0
  private score=new Audio()
  private random=rng(814)
  private held=false
  live=false
  constructor(private config:Setting){
    this.score.preload='auto';this.score.src=music;this.score.loop=true;this.score.volume=0
  }
  unlock(){
    if(!this.ctx&&window.AudioContext){
      const c=this.ctx=new AudioContext()
      const main=this.master=c.createGain(),lim=c.createDynamicsCompressor()
      main.gain.value=this.config.mute?0:this.config.sound
      lim.threshold.value=-12;lim.knee.value=8;lim.ratio.value=7;lim.release.value=.18
      main.connect(lim).connect(c.destination)
      const buf=this.noise=c.createBuffer(1,c.sampleRate*4,c.sampleRate)
      const data=buf.getChannelData(0)
      for(let i=0;i<data.length;i++)data[i]=this.random()*2-1
      const air=(hz:number,q:number,tag=false)=>{
        const node=c.createBufferSource(),f=c.createBiquadFilter(),g=c.createGain()
        f.type='bandpass';f.frequency.value=hz;f.Q.value=q
        node.buffer=buf;node.loop=true;g.gain.value=0
        node.connect(f).connect(g).connect(main);node.start(0,this.random()*2)
        if(tag)this.gust=f
        return g
      }
      this.sea=air(697,.412)
      this.breeze=air(263,.738,true)
      this.fabric=air(2275,.471)
      this.flow=air(4287,.416)
    }
    if(this.ctx?.state==='suspended')void this.ctx.resume().catch(()=>{})
    if(!this.held&&this.live&&!this.config.mute)void this.score.play().catch(()=>{})
  }
  start(){
    this.live=true;this.held=false
    this.unlock()
  }
  stop(){
    this.live=false;this.score.pause()
    this.score.currentTime=0
    if(this.master&&this.ctx)this.master.gain.setTargetAtTime(0,this.ctx.currentTime,.21)
  }
  suspend(on:boolean){
    if(on===this.held)return
    this.held=on
    if(on){
      this.score.pause()
      if(this.master&&this.ctx)this.master.gain.setTargetAtTime(0,this.ctx.currentTime,.041)
    }else if(this.live)this.unlock()
  }
  private partial(hz:number,to:number,volume:number,seconds:number,offset=0){
    const c=this.ctx
    if(!c||!this.master||this.config.mute)return
    const t=c.currentTime+offset
    const osc=c.createOscillator(),g=c.createGain()
    osc.frequency.setValueAtTime(hz,t);osc.frequency.exponentialRampToValueAtTime(to,t+seconds)
    g.gain.setValueAtTime(0,t);g.gain.linearRampToValueAtTime(volume,t+.007)
    g.gain.exponentialRampToValueAtTime(.00001,t+seconds)
    osc.connect(g).connect(this.master);osc.start(t);osc.stop(t+seconds+.005)
  }
  private brush(hz:number,to:number,duration:number,volume:number,offset=0,q=.73){
    const c=this.ctx
    if(!c||!this.master||!this.noise||this.config.mute)return
    const start=c.currentTime+offset
    const node=c.createBufferSource(),filter=c.createBiquadFilter(),g=c.createGain()
    node.buffer=this.noise;node.loop=true
    filter.type='bandpass';filter.Q.value=q
    filter.frequency.setValueAtTime(hz,start);filter.frequency.exponentialRampToValueAtTime(to,start+duration)
    g.gain.setValueAtTime(0,start);g.gain.linearRampToValueAtTime(volume,start+.07*duration)
    g.gain.exponentialRampToValueAtTime(.00001,start+duration)
    node.connect(filter).connect(g).connect(this.master)
    node.start(start,this.random()*3);node.stop(start+duration+.01)
  }
  bell(i=0,level=1){
    // Inharmonic partials of a single struck bell, with a slightly beating rim.
    const f=[719,533,982,176,1128,946][i]||719
    const big=i===3
    const k=(big?2.453:1)
    const partials=[[.502,.089,2.783],[1,.18,2.576],[1.004,.041,2.12],[1.192,.063,1.76],
      [1.496,.034,1.241],[2.022,.032,.926],[2.686,.024,.851],[3.317,.024,.793],[4.416,.018,.455]]
    for(const [r,g,d] of partials)this.partial(f*r*1.002,r*f,g*level,d*k)
    this.brush(3904,1247,.186,level*.048)
  }
  tap(){this.brush(1064,494,.151,.071);this.partial(443,329,.024,.146)}
  rustle(){this.brush(8762,1223,.817,.087);this.brush(2467,7387,.628,.052,.067)}
  step(event:StepEvent,v:number,m:Movement){
    if(!this.live||this.held)return
    if(event==='stride'||event==='land'||event==='hard'){
      const land=event!=='stride',water=m.p.y<.41
      const wood=m.p.x>34&&m.p.z<20&&m.p.z> -12||m.p.y>16&&m.p.x< -30
      const stone=!wood&&(paved(m.p.x,m.p.z)>.4||m.p.y>7&&m.p.z<35)
      const strength=land?.777+.834*v:.24+.064*v
      const a=(water?5934:wood?569:stone?1731:3893)*(.74+.615*this.random())
      this.brush(a,233,.236,strength*.234)
      this.brush(a*1.54,a*.66,.179,strength*.116,.072)
      this.partial(wood?178:126,54,strength*(wood?.079:.058),.181)
      if(water||m.wet>.68)this.brush(4653,728,.383,.072,.015)
    }else if(event==='jump'||event==='kick'||event==='grasp'){
      this.brush(982,2711,.346,.105);this.brush(379,198,.217,.164)
    }else if(event==='splash'||event==='swim'){
      this.brush(398,2764,.537,.237*v);this.brush(4467,762,event==='swim'?.61:1.36,.231*v,.084)
      this.partial(191,64,.087,.274)
    }else if(event==='chute'){
      this.brush(169,913,1.144,.421)
      this.brush(1651,296,.628,.251,.094)
      this.partial(138,36,.146,.501)
    }else if(event==='fold')this.brush(3856,687,.511,.241)
    else if(event==='thermal')this.brush(259,1702,2.439,.153)
    else if(event==='empty')this.partial(274,112,.056,.472)
    else if(event==='bank')this.brush(576,97,.332,.192)
  }
  tick(dt:number,m:Movement,dimming:boolean){
    const c=this.ctx
    if(!c||!this.master||!this.live||this.held)return
    const t=c.currentTime,s=this.config
    const mix=dimming?.39:1
    this.master.gain.setTargetAtTime(s.mute?0:mix*s.sound,t,.091)
    this.score.volume=clamp(damp(this.score.volume,s.mute?0:s.music*(dimming?.481:.811),3.42,dt))
    if(s.mute)return
    this.timer+=dt
    const p=m.p,coast=clamp((13-p.y)/12),river=Math.hypot(p.x,p.z-9)
    const v=clamp(m.speed/12),wing=m.state==='glide'
    this.sea!.gain.setTargetAtTime(coast*(.042+.021*sin(this.timer*1.193)+.015*sin(this.timer*.671)),t,.212)
    this.flow!.gain.setTargetAtTime(.076*clamp((17-river)/14),t,.168)
    this.gust!.frequency.setTargetAtTime(162+321*v+176*m.thermal,t,.165)
    this.breeze!.gain.setTargetAtTime(.035+.094*v+.028*m.thermal+(wing?.074:0),t,.194)
    this.fabric!.gain.setTargetAtTime(.004+.019*v+(wing?.047+.015*sin(this.timer*9.15):0),t,.186)
  }
}
