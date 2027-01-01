import * as THREE from 'three'
import {makeSky,commonUniforms,Uniforms,Maps} from './scene'
import {Film,Level,Quality} from './post'
import {buildTerrain,LandField} from './terrain'
import {Ocean,makeWind} from './ocean'
import {Craft} from './ship'
import {Circuit} from './gates'
import {Landmarks} from './landmarks'
import {Taiga} from './gales'
import {FX} from './vfx'
import {Frame,ghostAt,Race,RecordRun} from './race'
import {clamp,mix,damp,smooth,T} from './math'
import {curve,slope} from './course'
import {Settings,Phase} from './profile'

export class World {
  scene=new THREE.Scene()
  renderer:THREE.WebGLRenderer
  cam=new THREE.PerspectiveCamera(58,1,.27,3500)
  film:Film
  craft:Craft
  ghost:ReturnType<Craft['ghost']>
  sea:Ocean
  field:LandField
  circuit:Circuit
  world:Landmarks
  forest:Taiga
  fx:FX
  u:Uniforms
  level:Level=1
  actualWidth=1;actualHeight=1
  displayWidth=1;displayHeight=1
  clock=0;feedback=0
  viewYaw=0;viewPitch=0;roll=0;lean=0
  finishClock=0;flyout=0
  yaw=0;pitch=.3;radius=16
  photo=false
  lens={angle:46,aperture:0,tilt:0,x:0,y:0,gates:true}
  orbit=new THREE.Vector3()
  focus=new THREE.Vector3()
  private mouse=new THREE.Vector2()
  private pan=new THREE.Vector2()
  private frame:Frame=[0,0,0,0,0,0]
  private tmp=new THREE.Vector3()
  private mobile=false
  private choice:Quality='auto'
  private slow=0;private stable=0;private adjustAfter=3
  private stamp=-1
  private preset=-1
  private minSpec=false
  constructor(canvas:HTMLCanvasElement,maps:Maps){
    this.renderer=new THREE.WebGLRenderer({canvas,alpha:false,antialias:false,powerPreference:'high-performance'})
    this.renderer.info.autoReset=false
    this.renderer.setPixelRatio(1)
    this.cam.layers.enable(1)
    this.cam.rotation.order='YXZ'
    this.mobile=matchMedia('(pointer: coarse)').matches && Math.min(screen.width,screen.height)<1024
    const gl=this.renderer.getContext()
    const debug=gl.getExtension('WEBGL_debug_renderer_info')
    const gpu=debug?String(gl.getParameter(debug.UNMASKED_RENDERER_WEBGL)):''
    this.minSpec=this.mobile||/SwiftShader|llvmpipe|WARP|Microsoft Basic Render/i.test(gpu)
    this.film=new Film(this.renderer)
    const u=this.u=commonUniforms(maps)
    this.scene.add(makeSky(u))
    u.uNoise.value=makeWind()
    const small=this.renderer.capabilities.maxTextureSize<7168||this.mobile
    this.field=buildTerrain(this.scene,u,small)
    this.sea=new Ocean(this.scene,u,this.film.float)
    this.forest=new Taiga(this.scene,u,this.field)
    this.craft=new Craft(u)
    this.ghost=this.craft.ghost()
    this.scene.add(this.craft.root,this.ghost)
    this.world=new Landmarks(this.scene,u,this.field)
    u.uLand.value=this.field.bake()
    this.film.weather(u)
    this.circuit=new Circuit(this.scene,u,this.field)
    this.fx=new FX(this.scene,u)
  }
  resize(quality:Quality,level?:Level){
    const height=Math.max(1,innerHeight),width=Math.max(1,innerWidth)
    this.displayHeight=height;this.displayWidth=width
    this.choice=quality
    const area=width*height
    const autoLevel:Level=this.minSpec?0:area<=3100000&&this.film.float?2:1
    this.level=level??(quality==='auto'?autoLevel:quality==='ultra'?2:quality==='high'?1:0)
    const maxArea=[this.minSpec?890000:1250000,2450000,5200000][this.level]
    let k=Math.min(devicePixelRatio||1,1.8,Math.sqrt(maxArea/area))
    if(this.level===0)k=Math.min(k,this.mobile?1.32:.82)
    if(this.choice==='auto'&&this.level===2)k=Math.min(k,Math.sqrt(2950000/area))
    const w=this.actualWidth=Math.max(64,Math.round(width*k))
    const h=this.actualHeight=Math.max(64,Math.round(height*k))
    this.renderer.setSize(w,h,false)
    this.cam.aspect=width/height;this.cam.updateProjectionMatrix()
    this.film.resize(w,h,this.level)
    this.sea.resize(w,h,[this.minSpec?0:.275,.438,.58][this.level])
    this.slow=0;this.stable=0;this.adjustAfter=this.clock+3
  }
  get largeStill(){
    const c=this.renderer.capabilities
    return !this.minSpec&&c.maxTextureSize>=4096&&c.maxSamples>=4
  }
  // Temporarily enlarge the whole render pipeline. No race tick, input,
  // weather, adaptive resolution or settings changes during the still.
  still(draw:()=>void,save:(canvas:HTMLCanvasElement)=>void){
    const w0=this.actualWidth,h0=this.actualHeight,l0=this.level
    const k=Math.min(3840/Math.max(w0,h0),Math.sqrt(8294400/(w0*h0)))
    const set=(w:number,h:number,l:Level)=>{
      this.actualWidth=w;this.actualHeight=h;this.level=l
      this.renderer.setSize(w,h,false)
      this.film.resize(w,h,l)
      this.sea.resize(w,h,[this.minSpec?0:.275,.438,.58][l])
      draw()
    }
    try{
      set(Math.round(w0*k),Math.round(h0*k),2)
      save(this.renderer.domElement)
    }finally{set(w0,h0,l0)}
  }
  offsets(x:number,y:number){
    this.lens.x=clamp(this.lens.x+x,-.84,.84)
    this.lens.y=clamp(this.lens.y+y,-.84,.84)
  }
  adapt(dt:number){
    if(this.choice!=='auto'||this.minSpec||this.clock<this.adjustAfter||dt>.15||dt<.002)return
    this.slow=clamp(this.slow+(dt>.025?1.25:-.6)*dt,0,4)
    this.stable=clamp(this.stable+(dt<.0179?1:-2.2)*dt,0,24)
    if(this.slow>2.1&&this.level>0){
      this.resize('auto',(this.level-1) as Level);this.stamp=this.clock
    }else if(this.level<2&&this.stable>18&&this.clock-this.stamp>45&&this.displayWidth*this.displayHeight<3000000){
      this.resize('auto',(this.level+1) as Level)
    }
  }
  cursor(x:number,y:number){
    this.mouse.set(clamp(x/this.displayWidth-.5,-.5,.5),clamp(y/this.displayHeight-.5,-.5,.5))
  }
  reset(){
    this.clock=this.clock||.01
    this.viewYaw=this.viewPitch=this.roll=this.lean=this.finishClock=this.flyout=this.feedback=0
    this.photo=false
  }
  startPhoto(){
    this.photo=true
    this.lens.x=this.lens.y=0
    const p=this.tmp.copy(this.cam.position).sub(this.craft.root.position)
    this.radius=clamp(p.length(),8,38)
    this.pitch=clamp(Math.asin(clamp(p.y/this.radius,-1,1)),-.23,1.41)
    this.yaw=Math.atan2(p.x,p.z)
    if(p.length()<6){this.radius=16;this.pitch=.279;this.yaw=-.61}
  }
  orbitBy(x:number,y:number,z=0){
    this.yaw+=x
    this.pitch=clamp(this.pitch+y,-.5,1.45)
    this.radius=clamp(this.radius+z,7,46)
  }
  private portraitFov(fov:number,minimum=1.32){
    return 360/Math.PI*Math.atan(Math.tan(fov*Math.PI/360)*Math.max(1,minimum/Math.max(.67,this.cam.aspect)))
  }
  render(race:Race,phase:Phase,count:number,dt:number,config:Settings,record:RecordRun|null){
    const cam=this.cam,hero=this.craft
    const t=this.clock+=dt
    const menu=phase==='home',start=phase==='grid',done=phase==='finish'
    const raceView=phase==='play'||(start&&count<1.32)
    const cinematic=config.motion?1:0
    const portrait=cam.aspect<1.01
    if(config.livery!==this.preset){this.preset=config.livery;hero.livery(this.preset)}
    this.pan.lerp(this.mouse,1-Math.exp(-dt*3.9))
    this.feedback*=Math.exp(-dt*5.3)
    const intro=menu?1:start?smooth(.67,3.05,count):0
    if(done){
      this.finishClock+=dt
      this.flyout=111*(1-Math.exp(-this.finishClock*.53))
    }
    const s=race.s+this.flyout,x=race.x,y=race.y
    let ox=x,oy=y+.035*Math.sin(t*5.26),oz=-s
    const shipRoll=menu||start?mix(0,-.128+Math.sin(t*.68)*.025,intro):race.roll
    const power=race.thrust*(done?Math.exp(-this.finishClock*2):1)
    let yaw=race.yaw,pitch=race.pitch
    if(menu||start){
      yaw=intro*(.651+.033*Math.cos(.14*t))
      pitch=intro*(.093+.023*Math.sin(.47*t))
      oy=mix(y,6+.127*Math.sin(1.317*t),intro)
    }
    if(done){oy+=this.flyout*.039}
    hero.move(ox,oy,oz,shipRoll,pitch,yaw,race.braking)
    cam.near=.27
    const rate=done?Math.exp(-this.finishClock*1.6):1
    const road=Math.atan((curve(s+145)-curve(s))/145)
    const buffeting=smooth(2.3,8.31,race.gForce)
    const shake=cinematic*(race.impact*.033+power*.00091+buffeting*.00189+race.wash*.0034)
    this.viewYaw=damp(this.viewYaw,-road*.42+yaw*.25*(1-intro),7.6,dt)
    this.viewPitch=damp(this.viewPitch,(race.pitch-race.attack*.87)*.29,5.71,dt)
    this.roll=damp(this.roll,race.roll*(cinematic?.117:.04),4.88,dt)
    const wide=config.camera===1
    const distance=(wide?25.41:19.87)+race.braking*1.046+power*.72
    const height=(wide?7.573:5.946)-distance*this.viewPitch
    const az=this.viewYaw*rate
    this.lean=damp(this.lean,-race.vx*.023+race.roll*.21,4.83,dt)
    const cx=ox+Math.sin(az)*distance*.943+this.lean*cinematic
    const cz=oz+Math.cos(az)*distance
    const cy=oy+height+.035*Math.cos(t*5.26)
    cam.position.set(cx,cy,cz)
    cam.rotation.set(-.088+this.viewPitch+Math.sin(91*t)*shake,az+Math.sin(59*t)*shake,
      this.roll+shake*Math.sin(t*33.37),'YXZ')
    let fov=this.portraitFov((wide?60.6:55.9)+power*(cinematic?8.76:4)-race.braking*4,1.38)
    const nose=raceView&&config.camera===2&&!this.photo
    hero.root.visible=!nose
    if(nose){
      cam.position.set(ox,oy+.713,oz-2.7)
      cam.rotation.set(-.042+this.viewPitch*1.48+shake*Math.sin(t*41),az*1.21,this.roll*1.66,'YXZ')
      fov=this.portraitFov(72+power*(cinematic?12:5),1.05)
    }
    if(intro>0){
      const X=(this.pan.x*.017+.011*Math.cos(t*.163))*cinematic
      const Y=(this.pan.y*.016+.013*Math.sin(t*.18))*cinematic
      const dx=portrait?-.25:-5.41
      const dy=portrait?5.976:4.416
      const dz=portrait?17.68:13.204
      const aspect=cam.aspect
      const hRatio=clamp((aspect-1.13)/.55)
      const fmenu=portrait?this.portraitFov(58.2,.81):this.portraitFov(51.4,1.64)
      const angle=portrait?-.022:mix(-.158,-.094,hRatio)+.013*Math.max(0,aspect-1.78)
      cam.position.lerp(this.tmp.set(dx+X*12,oy+dy+Y*7,dz+X*3),intro)
      cam.rotation.set(mix(cam.rotation.x,portrait?-.256:-.139+Y,intro),
        mix(cam.rotation.y,angle-X,intro),mix(cam.rotation.z,0,intro),'YXZ')
      fov=mix(fov,fmenu,intro)
    }
    if(done){
      const f=smooth(0,2.6,this.finishClock)
      const a=.96+.128*Math.sin(t*.248)
      cam.position.lerp(this.tmp.set(ox-Math.sin(a)*16.32,oy+5.41,oz+Math.cos(a)*16.32),f)
      cam.rotation.set(mix(cam.rotation.x,-.218,f),mix(cam.rotation.y,-a+(portrait?0:.267),f),
        mix(cam.rotation.z,-.044,f),'YXZ')
      fov=mix(fov,this.portraitFov(49,1.47),f)
    }
    if(this.photo){
      this.focus.copy(hero.root.position)
      const r=this.radius*Math.cos(this.pitch)
      this.orbit.set(Math.sin(this.yaw)*r,this.radius*Math.sin(this.pitch),Math.cos(this.yaw)*r)
      // Constrain the crane arm if it would put a cliff between lens and craft.
      const o=this.focus,m=this.orbit
      let distance=this.radius
      for(let d=2.5;d<=this.radius;d+=.7){
        const k=d/this.radius
        if(this.field.at(o.x+k*m.x,-o.z-k*m.z)>Math.max(.65,o.y+k*m.y)-.46){
          distance=Math.max(4.87,d-1.3);break
        }
      }
      cam.position.copy(o).addScaledVector(m,distance/this.radius)
      cam.position.y=Math.max(.639,cam.position.y)
      cam.lookAt(this.focus)
      fov=this.portraitFov(this.lens.angle,1.05)
      const rad=Math.tan(fov*Math.PI/360.)
      cam.rotateZ(this.lens.tilt*Math.PI/180.)
      cam.rotateY(Math.atan(this.lens.x*rad*cam.aspect))
      cam.rotateX(Math.atan(this.lens.y*rad))
    }
    cam.fov=fov;cam.updateProjectionMatrix();cam.updateMatrixWorld()
    this.u.uPower.value=power;this.u.uTime.value=t
    this.u.uSeaTime.value=menu?t:start?-count:race.raw
    this.u.uSpray.value.set(race.splashX,race.splashZ,race.splashSide,race.wash)
    this.u.uDrift.value.set(race.vx,race.vy,race.roll)
    this.u.uCraft.value.copy(hero.root.position);this.u.uSpeed.value=menu?0:race.speed
    this.ghost.visible=false
    if(config.ghost&&record&&phase==='play'&&race.raw<=record.raw&&!this.photo){
      const [ss,gx,gy,roll,pit,ay]=ghostAt(record.frames,race.raw,this.frame)
      this.ghost.position.set(gx,gy,-ss)
      this.ghost.rotation.set(pit,ay,roll,'YXZ')
      const gap=this.ghost.position.distanceTo(hero.root.position)
      this.ghost.material.uniforms.alpha.value=.48*smooth(4,14,gap)*(1-smooth(194,280,gap))
      this.ghost.visible=gap>4&&gap<280&&ss>s-10
    }
    this.circuit.update(s,race.index,t,menu||this.photo&&!this.lens.gates)
    this.world.move(s,t)
    this.forest.update(s,this.level,this.photo)
    this.fx.move(hero.root,dt,race,cam,raceView&&!start,!!cinematic&&!this.photo,this.actualHeight)
    this.renderer.info.reset()
    this.sea.reflect(this.renderer,this.scene,cam)
    if(this.photo&&this.lens.aperture>0){
      const dist=-this.tmp.copy(this.focus).applyMatrix4(cam.matrixWorldInverse).z
      this.film.lens.set(dist,this.lens.aperture*.01,cam.near,cam.far)
    }else this.film.lens.y=0
    this.film.render(this.scene,cam,t,this.photo?0:power,this.photo?0:race.impact,this.photo?0:this.feedback,!!cinematic&&!this.photo)
  }
}
