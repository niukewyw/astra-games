import * as T from 'three'
import {V,TAU,sin,cos,atan2,abs,smooth,clamp,damp,max,min,normAngle} from './lib'
import {City,ground,POI,START} from './island'
import {Light,Screen,loadSky} from './light'
import {Sea,horizon,makeLand} from './land'
import {fleetAtAnchor} from './fleet'
import {coast} from './coast'
import {Actor} from './actor'
import {market} from './market'
import {meadows} from './meadow'
import {grove} from './grove'
import {landmarks} from './landmarks'
import {houses} from './houses'
import {roads} from './roads'
import {Movement,wind} from './travel'
import {Setting,Journal,Focus,cast,initialHeading} from './journey'
import {Objects} from './objects'
import {Breeze} from './breeze'
import {Rig,facing} from './camera'

export type Mode='menu'|'play'|'talk'|'ending'|'photo'
export type Progress=(p:number,label:string)=>Promise<void>
export class World {
  city=new City()
  scene=new T.Scene()
  rig:Rig
  light!:Light
  sea!:Sea
  post!:Screen
  hero!:Actor
  objects!:Objects
  fx!:Breeze
  journal!:Journal
  movement!:Movement
  private boats!:()=>void
  private towers!:(t:number,r:number)=>void
  private meadow!:(eye:T.Vector3,tier:number)=>void
  private actorGround=0
  private tickY=true
  private firstFrame=false
  private ranges:Array<{geometry:T.BufferGeometry;origin:T.Vector3;radius:number;counts:number[]}>=[]
  t=1.286
  mode:Mode='menu'
  conversation=-1
  beat=0
  gesturing=0
  speech=0
  tier=2
  private small=false
  private autoTier=2
  private debt=0
  private age=0
  private cooldown=0
  constructor(public r:T.WebGLRenderer,public setting:Setting){
    this.rig=new Rig(this.city,this.setting)
    r.info.autoReset=false
    const gl=r.getContext(),ext=gl.getExtension('WEBGL_debug_renderer_info')
    const detail=ext?gl.getParameter(ext.UNMASKED_RENDERER_WEBGL):''
    this.small=/Mali|Adreno|PowerVR|SwiftShader/i.test(detail)||(/Android|iPhone|iPad/i.test(navigator.userAgent))
    this.autoTier=this.small?0:/Intel.*UHD|Iris|Intel.*HD /i.test(detail)?1:2
  }
  async load(progress:Progress){
    const {r,scene,city,setting}=this
    await progress(.06,'读取天空与石材')
    const maps=await loadSky(this.small)
    const l=this.light=new Light(maps,this.small)
    l.setHour(setting.hour)
    this.post=new Screen(r,l)
    // The scene draws into a linear framebuffer. Precompiling a canvas
    // variant would compile every large shader again at the first reflection.
    const effects=r.compileAsync(this.post.show,this.post.cam)
    r.setRenderTarget(this.post.main)
    const ready=l.prepare(r,this.cam)
    r.setRenderTarget(null)
    for(const map of Object.values(maps))r.initTexture(map)

    await progress(.29,'绘制海岸')
    l.addSky(scene);horizon(scene,l);makeLand(scene,l)
    if(__QA__)performance.mark('岸线')
    coast(scene,l,city)
    if(__QA__)performance.mark('波浪')
    this.sea=new Sea(scene,l,city)
    this.resize()
    r.setRenderTarget(this.post.main)
    const coastReady=r.compileAsync(scene,this.cam)
    r.setRenderTarget(null)
    await progress(.41,'铺设石桥和屋瓦')
    roads(scene,l,city);houses(scene,l,city)
    this.towers=landmarks(scene,l,city)
    this.boats=fleetAtAnchor(scene,l,city)
    market(scene,l,city)
    await progress(.54,'种下山坡的树')
    grove(scene,l,city)
    this.journal=new Journal(city)
    this.movement=new Movement(city)
    await progress(.66,'装配旅装')
    this.objects=new Objects(scene,l,this.journal)
    this.hero=new Actor(scene,l,0)
    // Prepare the remaining wing geometry while loading so the G key
    // never has to generate every vane in a single frame mid-flight.
    if(!this.small){this.hero.wing(1);this.hero.wing(2)}
    this.wing(setting.wing)
    this.fx=new Breeze(scene,l,this.journal,this.sea)
    await progress(.77,'烘焙日照')
    l.bake(scene,r)
    scene.traverse(obj=>{
      if(!(obj instanceof T.Mesh))return
      const g=obj.geometry as T.BufferGeometry,counts=g.userData.ranges
      if(counts){
        const {center,radius}=g.boundingSphere!
        this.ranges.push({geometry:g,counts,origin:center.clone().applyMatrix4(obj.matrixWorld),radius})
      }
    })
    if(__QA__)performance.mark('草叶')
    this.meadow=meadows(scene,l,city)
    await progress(.88,'让风穿过草甸')
    this.play()
    await Promise.all([ready,effects,coastReady])
    if(__QA__)performance.mark('首帧')
    this.draw(.0167)
    // Visit the actual play camera once under the loader. Foliage and
    // the close-up character use GPU paths absent from the distant title.
    await progress(.952,'点亮航灯')
    this.menu()
    this.draw(.0167)
    await progress(.982,'等待海风')
  }
  get cam(){return this.rig.cam}
  get m(){return this.movement}
  get j(){return this.journal}
  menu(){
    this.mode='menu';this.conversation=-1
    if(this.rig.photo)this.rig.closePhoto()
    this.m.warp(...START,Math.PI-initialHeading)
    this.rig.reset(initialHeading,.127,true)
    this.tickY=true
  }
  play(){
    const {at,heading}=this.j.data.checkpoint
    this.m.warp(at[0],at[2],facing(heading),at[1])
    this.view(heading);this.m.stamina=100;this.m.exhaustion=false;this.m.wet=0
  }
  view(heading:number){
    this.mode='play';this.conversation=-1
    this.rig.reset(heading,.134,true);this.tickY=true
    this.m.clock=this.t
  }
  jumpTo(i:number){
    const f=POI[i]
    const a=[0,1.477,-2.667,-.104,.076,initialHeading,0][i]
    this.m.warp(f.x,f.z,facing(a))
    this.m.stamina=100;this.m.exhaustion=false
    this.view(a)
  }
  get wide(){return this.r.domElement.width}
  get tall(){return this.r.domElement.height}
  resize(w=innerWidth,h=innerHeight){
    const s=this.setting.quality
    this.tier=s==='cinema'?2:s==='high'?1:s==='low'?0:this.autoTier
    this.post.size(w,h,this.tier)
    this.rig.resize(w,h)
    this.sea.size(this.wide,this.tall,this.tier)
  }
  get largeStill(){
    return !this.small&&this.r.capabilities.maxTextureSize>=4096&&this.r.capabilities.maxSamples>=4
  }
  // Preserve the lens, aspect, camera, animation and live quality preset.
  // A large still is rendered afresh, never upsampled from the live canvas.
  still(capture:(canvas:HTMLCanvasElement)=>void){
    const width=this.wide,height=this.tall,tier=this.tier
    const k=min(3840/max(width,height),Math.sqrt(8294400/(width*height)))
    const render=(w:number,h:number,q:number)=>{
      this.post.size(w,h,q,true)
      this.sea.size(this.wide,this.tall,q)
      this.tier=q
      this.draw(0)
    }
    try{
      render(Math.round(width*k),Math.round(height*k),2)
      capture(this.r.domElement)
    }finally{render(width,height,tier)}
  }
  adapt(dt:number){
    if(this.setting.quality!=='auto'||this.mode==='photo'||dt>.38)return
    this.cooldown-=dt
    if(this.cooldown>0)return
    this.age+=dt
    this.debt+=clamp((dt-.0199)/.0115,-.328,1)*dt
    if(this.age>2.38){
      if(this.debt>.614&&this.autoTier>0){
        this.autoTier--
        this.resize()
        this.cooldown=4.3
      }
      this.debt=this.age=0
    }
  }
  wing(i:number){
    this.setting.wing=i
    this.hero.wing(i)
  }
  hour(h:number){
    this.setting.hour=h
    for(const a of this.ranges)a.geometry.setDrawRange(0,a.counts[2])
    this.light.setHour(h)
    this.light.bake(this.scene,this.r,false)
  }
  draw(dt:number){
    const {m,j,rig,cam,hero,objects,scene,r,light:l,post}=this
    const menu=this.mode==='menu',talk=this.mode==='talk',ending=this.mode==='ending'
    const portrait=talk&&this.conversation>=0
    const hold=this.mode==='photo'
    const animation=hold?0:dt
    this.t+=animation
    const t=this.t
    const intensity=ending?1.-smooth(2.7,9.37,this.beat):0.
    l.uniforms.soaked.value=m.wet;l.uniforms.clockT.value=t;l.uniforms.hero.value.copy(m.p)
    if(this.mode!=='play')m.clock=t
    this.city.tide(t);this.boats()
    this.towers(t,intensity)
    if(menu)rig.menu(t)
    else if(portrait)rig.dialogue(j.person(this.conversation),m,objects.actors[this.conversation].height,t)
    else if(ending)rig.finale(this.beat)
    else rig.follow(m,dt,t)
    // Trim only the foreground branches and moving cloth that pass
    // between this lens and its subject. Preserve all distant silhouettes.
    const sight=l.uniforms.sightline.value
    if(portrait)sight.set(rig.aim.x,rig.aim.y,rig.aim.z,.627)
    else if(menu||ending||rig.vista||rig.hidden)sight.w=0
    else sight.set(m.p.x,m.p.y+(m.state==='swim'?1.49:1.149),m.p.z,.729+hero.glide*1.552)
    this.meadow(cam.position,this.tier)
    for(const a of this.ranges){
      const d=cam.position.distanceTo(a.origin)-Math.min(8,a.radius*.67)
      const q=[.68,.94,1.23][this.tier]
      a.geometry.setDrawRange(0,a.counts[d<=18*q?2:d<=47*q?1:0])
    }
    objects.talk=portrait?this.conversation:-1
    objects.tick(animation,t,m,cam.position,this.gesturing,this.speech)
    const actor=hero.root
    actor.visible=!rig.hidden
    actor.rotation.y=m.yaw
    const y=m.p.y
    const step=m.state==='ground'&&!this.tickY&&abs(y-this.actorGround)<.431&&m.speed>1.1
    this.actorGround=step?damp(this.actorGround,y,24.913,animation):y
    this.tickY=false
    actor.position.copy(m.p);actor.position.y=this.actorGround
    const w=wind(m.p.x,m.p.y,m.p.z,t)
    if(!hold)hero.pose(animation,t,{
      state:m.state,speed:talk?0:m.speed,vertical:m.v.y,bank:m.bank,land:m.landing,deflection:m.deflection,
      city:this.city,wet:m.wet,wind:w.x,look:menu?sin(t*.319)*.201:0,gesture:talk?this.gesturing*.548:0
    })
    hero.lamp?.centre(l.uniforms.carried.value)
    for(const q of j.bells){
      const on=(j.data.charge&(1<<q.index))===0
      l.uniforms.chimes.value[q.index].set(q.x,q.y+1.621,q.z,on?1:0)
    }
    l.uniforms.loading.value.set(clamp((m.lift-9.81)*.038,-.81,1.32),clamp(m.airspeed/13),m.bank,1.-hero.glide)
    this.fx.draw(animation,t,m,cam.position,this.tall)
    post.uniforms.focus.value=rig.focus;post.uniforms.aperture.value=rig.focusWeight
    if(__QA__&&!this.firstFrame)performance.mark('近影')
    l.track(scene,r,portrait?objects.actors[this.conversation].root.position:m.p,!ending)
    if(__QA__&&!this.firstFrame)performance.mark('倒影')
    this.sea.draw(scene,r,cam)
    if(__QA__&&!this.firstFrame)performance.mark('主画面')
    this.post.draw(scene,cam,hero,objects.actors)
    if(__QA__&&!this.firstFrame){this.firstFrame=true;performance.mark('呈现')}
  }
}
