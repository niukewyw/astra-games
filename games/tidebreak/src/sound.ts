import track from '../assets/wake.mp3'
import type {Race,RaceEvent} from './race'
import type {Settings,Phase} from './profile'
import {clamp,random} from './math'

export class Sound {
  private ctx?:AudioContext
  private mix?:GainNode
  private motor?:GainNode
  private air?:GainNode
  private tone?:OscillatorNode
  private whine?:OscillatorNode
  private wind?:BiquadFilterNode
  private buffer?:AudioBuffer
  private score=new Audio()
  private playing=false
  private raised=false
  private suspended=false
  private vol=0
  constructor(private settings:Settings){
    this.score.preload='auto'
    this.score.src=track
    this.score.loop=true
    this.score.volume=0
  }
  unlock(){
    if(!this.ctx){
      if(!window.AudioContext)return
      const c=this.ctx=new AudioContext()
      const mix=this.mix=c.createGain()
      const limit=c.createDynamicsCompressor()
      limit.threshold.value=-13;limit.ratio.value=5;limit.attack.value=.008;limit.release.value=.24
      mix.gain.value=this.settings.mute?0:this.settings.sfx
      mix.connect(limit).connect(c.destination)
      const buffer=this.buffer=c.createBuffer(1,2*c.sampleRate,c.sampleRate)
      const data=buffer.getChannelData(0)
      const rng=random(9883)
      let v=0
      for(let k=0;k<data.length;k++){
        v=v*.69+.31*(2*rng()-1)
        data[k]=v*1.2
      }
      const noise=c.createBufferSource()
      noise.buffer=buffer;noise.loop=true
      this.wind=c.createBiquadFilter();this.wind.type='bandpass';this.wind.Q.value=.52
      this.wind.frequency.value=1240
      this.air=c.createGain();this.air.gain.value=0
      this.motor=c.createGain();this.motor.gain.value=0
      noise.connect(this.wind).connect(this.air).connect(mix)
      const rumble=c.createBiquadFilter()
      rumble.type='lowpass';rumble.frequency.value=236
      const floor=c.createGain();floor.gain.value=4
      noise.connect(rumble).connect(floor).connect(this.motor).connect(mix)
      this.tone=c.createOscillator();this.tone.type='triangle';this.tone.frequency.value=75
      this.tone.connect(this.motor)
      this.whine=c.createOscillator();this.whine.type='sine';this.whine.frequency.value=303
      const low=c.createGain();low.gain.value=.244
      this.whine.connect(low).connect(this.motor)
      this.tone.start();this.whine.start();noise.start()
    }
    if(this.ctx.state==='suspended')void this.ctx.resume().catch(()=>{})
  }
  private chirp(f0:number,f1:number,duration:number,vol:number,delay=0,type:OscillatorType='sine'){
    const c=this.ctx
    if(!c||!this.mix||this.settings.mute)return
    const start=c.currentTime+delay
    const osc=c.createOscillator(),g=c.createGain()
    osc.type=type;osc.frequency.setValueAtTime(f0,start)
    osc.frequency.exponentialRampToValueAtTime(f1,start+duration)
    g.gain.setValueAtTime(.0001,start)
    g.gain.linearRampToValueAtTime(vol,start+.014)
    g.gain.exponentialRampToValueAtTime(.0001,start+duration)
    osc.connect(g).connect(this.mix);osc.start(start);osc.stop(start+duration+.02)
  }
  private sweep(hz:number,end:number,duration:number,amp:number){
    const c=this.ctx
    if(!c||!this.mix||!this.buffer||this.settings.mute)return
    const n=c.createBufferSource();n.buffer=this.buffer
    const gain=c.createGain(),f=c.createBiquadFilter()
    f.type='bandpass';f.frequency.value=hz;f.Q.value=.69
    const start=c.currentTime
    f.frequency.exponentialRampToValueAtTime(end,start+duration)
    gain.gain.setValueAtTime(.00001,start)
    gain.gain.linearRampToValueAtTime(amp,start+duration*.078)
    gain.gain.exponentialRampToValueAtTime(.0001,start+duration)
    n.connect(f).connect(gain).connect(this.mix)
    n.start(start);n.stop(start+duration+.02)
  }
  press(){this.unlock();this.chirp(759,536,.113,.075)}
  tick(n:number){this.chirp(n?528:997,n?528:1567,n?.212:.492,.161)}
  event(e:RaceEvent){
    switch(e.type){
      case 'perfect':this.chirp(982,1523,.345,.103);this.chirp(1574,2050,.31,.078,.072);this.sweep(3800,379,.488,.55);break
      case 'pass':this.chirp(762,1073,.32,.105);this.sweep(2800,359,.415,.39);break
      case 'miss':this.chirp(291,156,.45,.124,0,'triangle');this.chirp(247,103,.33,.12,.156,'triangle');break
      case 'boost':this.sweep(221,2900,1.56,.76);this.chirp(55,126,.9,.118);break
      case 'splash':this.sweep(3200,710,.919,1.27);break
      case 'wall':this.sweep(1860,92,1.15,2.8);this.chirp(134,35,.67,.32,0,'sawtooth');break
      case 'finish':this.sweep(900,192,.855,1.17);this.chirp(471,1049,1.54,.129);this.raised=true;break
    }
  }
  start(){
    this.unlock()
    this.raised=false;this.playing=true;this.suspended=false
    this.score.currentTime=0
    this.score.volume=0;this.vol=0
    void this.score.play().catch(()=>{})
  }
  stop(){
    this.playing=false
    this.score.pause()
    this.vol=0
  }
  suspend(held:boolean){
    if(this.suspended===held)return
    this.suspended=held
    if(held)this.score.pause()
    else if(this.playing)void this.score.play().catch(()=>{})
  }
  update(dt:number,phase:Phase,race:Race,held:boolean){
    const c=this.ctx
    if(!c||!this.mix)return
    const t=c.currentTime
    const now=(param:AudioParam,v:number,k=.064)=>param.setTargetAtTime(v,t,k)
    this.suspend(held)
    const muted=this.settings.mute
    now(this.mix.gain,muted?0:this.settings.sfx,.023)
    const active=!held&&phase==='play'
    const p=race.thrust
    const r=clamp((race.speed-43)/108)
    const target=muted||held?0:this.settings.music*(this.raised?.42:.66)
    this.vol+=(target-this.vol)*(1-Math.exp(-dt*4.3))
    this.score.volume=muted?0:clamp(this.vol)
    now(this.motor!.gain,active?.047+r*.031:phase==='grid'&&!held?.025:0)
    now(this.air!.gain,active?.061+r*.103+p*.051+(race.gliding?.115:0):0)
    now(this.wind!.frequency,629+1354*r+912*p)
    now(this.tone!.frequency,54+79*r+6.38*Math.sin(t*4)*p)
    now(this.whine!.frequency,231+347*r+145*p)
  }
}
