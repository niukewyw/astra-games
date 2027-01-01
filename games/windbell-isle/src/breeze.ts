import * as T from 'three'
import {Brush,K} from './brush'
import {Movement,StepEvent} from './travel'
import {Journal} from './journey'
import {DRAFTS,ground} from './island'
import {rng,V,P,abs,sin,cos,hypot,TAU,clamp,smooth} from './lib'
import {Light} from './light'
import type {Sea} from './land'
import {fountainSpray} from './fountain'

function thermalRibbons(scene:T.Scene,light:Light){
  // Each filament wraps a stream line. Heights match the updraft in travel.ts.
  const xyz:number[]=[],ranges:number[]=[],frame:number[]=[],idx:number[]=[]
  const r=rng(7129)
  for(const w of DRAFTS)for(let j=0;j<21;j++){
    const a=TAU*r(),speed=.688+.792*r(),base=ground(w.x,w.z),span=w.y-base
    const rad=w.r*(.514+r()*.473)
    for(let h=0;h<=20;h++)for(const s of [-1,1]){
      const n=xyz.length/3
      xyz.push(w.x,base,w.z);ranges.push(rad,span,a);frame.push(h/20,s,speed)
      if(h&&s===1)idx.push(n-3,n-2,n,n-3,n,n-1)
    }
  }
  const geo=new T.BufferGeometry()
  geo.setAttribute('position',new T.Float32BufferAttribute(xyz,3))
  geo.setAttribute('wind',new T.Float32BufferAttribute(ranges,3))
  geo.setAttribute('frame',new T.Float32BufferAttribute(frame,3));geo.setIndex(idx)
  const mesh=new T.Mesh(geo,new T.ShaderMaterial({
    uniforms:light.uniforms,depthWrite:false,transparent:true,side:T.DoubleSide,blending:T.AdditiveBlending,
    vertexShader:/*glsl*/`
      attribute vec3 wind,frame;
      uniform float clockT;
      varying float alpha;
      void main(){
        float t=frame.x;
        float s=clockT*frame.z;
        float phase=fract(s*3.57/wind.y+wind.z);
        float h=(phase-.04)*(wind.y+6.3)-t*5.25;
        float angle=wind.z+s*.861+h*.351;
        float r=wind.x*(.74+.341*smoothstep(1.,9.,h)+.093*cos(h*.721+s*1.56));
        vec3 p=position+vec3(cos(angle)*r,h,sin(angle)*r);
        p.xz+=vec2(sin(angle),-cos(angle))*(frame.y*.047*sin(t*3.14159)*frame.z);
        alpha=.236*sin(t*3.14159)*smoothstep(-.12,.79,h)*(1.-smoothstep(wind.y-3.,wind.y,h));
        alpha*=1.-smoothstep(38.,71.,distance(p,cameraPosition));
        gl_Position=projectionMatrix*viewMatrix*vec4(p,1.);
      }`,
    fragmentShader:/*glsl*/`
      varying float alpha;
      void main(){gl_FragColor=vec4(.49,1.17,1.29,alpha);}
    `
  }))
  mesh.name='Trade wind filaments';mesh.frustumCulled=false;mesh.layers.set(1)
  mesh.renderOrder=12;scene.add(mesh)
}

function gulls(scene:T.Scene,l:Light){
  const body=new Brush('Herring gull')
  body.orb([0,0,-.014],[.114,.101,.306],0xfbfbf6,K.plain,2)
  body.orb([0,.065,.247],[.069,.084,.122],0xfff9ed,K.plain,2)
  body.pole([0,.055,.319],[0,.036,.461],.032,.006,0xca8a3e,K.plain,9)
  body.orb([0,.013,-.252],[.156,.019,.233],0xe3e4e3,K.plain,2,[.14,0,0])
  for(const s of [-1,1])body.orb([s*.058,.078,.279],[.011,.013,.011],0x252023,K.plain,1)
  const feather=new Brush('Long primary')
  const stations=[[.036,.037,.162,.164],[.217,.113,.107,.156],[.394,.118,.137,.119],
    [.49,.088,.192,.107],[.592,.054,.149,.098],[.705,.037,.037,.069],[.816,.045,-.147,.007]]
  function pt(i:number,j:number):P{
    const [r,y,z,w]=stations[i],u=j/6
    return [r,y+sin(u*3.142)*.046,z-2*u*w]
  }
  for(let i=0;i<6;i++)for(let j=0;j<6;j++){
    feather.quad(pt(i,j),pt(i+1,j),pt(i+1,j+1),pt(i,j+1),i===5?0x4d5259:j===5?0xfffefa:0xb9c4c9,K.plain)
  }
  const template=new T.Group()
  body.finish(template,l.mat,false)
  const geometry=feather.geometry()
  for(const side of [-1,1]){
    const wing=new T.Mesh(geometry,l.mat);wing.scale.x=side
    template.add(wing)
  }
  const pilots=Array.from({length:14},(_,i)=>{
    const g=template.clone();g.scale.setScalar(.71+.292*sin(i*2.6)**2)
    g.traverse(obj=>obj.layers.set(1))
    scene.add(g)
    return g
  })
  return (t:number,eye:T.Vector3)=>{
    for(let i=0;i<pilots.length;i++){
      const g=pilots[i],flock=Math.floor(i/5),ind=i%5
      const d=flock===0?17:flock===1?13:32
      const a=t*(.272+flock*.038)+ind*.236+sin(i*2.63)*.146+2*flock
      const x=[-12,63,-21][flock],z=[52,3,-13][flock],y=[11.8,4.21,38][flock]
      const r=d+sin(i*7.65)*2.973
      g.position.set(x+sin(a)*r,y+1.462*sin(t*.59+i*.738)+.271*ind,z+cos(a)*r)
      g.visible=g.position.distanceToSquared(eye)<174*174
      if(!g.visible)continue
      g.rotation.set(.063*sin(i+t),a+Math.PI/2,.334+.316*sin(a*2+i),'YXZ')
      const flap=.163+(.128+.503*smooth(.41,.82,sin(t*1.809+i)))*sin(13.76*t+i*1.734)
      g.children[1].rotation.z=-flap;g.children[2].rotation.z=flap
    }
  }
}

const capacity=2472
const watery:P=[.743,1.014,1.19],spark:P=[2.86,1.75,.527],frost:P=[.82,1.743,1.871]
type Puff={p:T.Vector3;v:T.Vector3;size:number;age:number;limit:number;gravity:number;c:P}
export class Breeze{
  private points=new T.BufferGeometry()
  private seeds=rng(88887)
  private xyz=new T.BufferAttribute(new Float32Array(capacity*3),3).setUsage(T.DynamicDrawUsage)
  private rgba=new T.BufferAttribute(new Float32Array(capacity*4),4).setUsage(T.DynamicDrawUsage)
  private sizes=new T.BufferAttribute(new Float32Array(capacity),1).setUsage(T.DynamicDrawUsage)
  private puffs:Puff[]=[]
  private count=0
  private flies:ReturnType<typeof gulls>
  private lastRing=0
  private clock=0
  private viewport={value:1079}
  constructor(private scene:T.Scene,private light:Light,private j:Journal,private sea:Sea){
    this.flies=gulls(scene,light)
    thermalRibbons(scene,light)
    fountainSpray(scene,light)
    this.points.setAttribute('position',this.xyz);this.points.setAttribute('shade',this.rgba);this.points.setAttribute('size',this.sizes)
    const shader=new T.ShaderMaterial({
      uniforms:{viewport:this.viewport},transparent:true,depthWrite:false,
      vertexShader:/*glsl*/`
        attribute vec4 shade;
        attribute float size;
        varying vec4 tint;
        uniform float viewport;
        void main(){
          vec4 eye=viewMatrix*vec4(position,1.);
          gl_Position=projectionMatrix*eye;
          float pix=size*viewport*projectionMatrix[1][1]/max(1.,-eye.z);
          gl_PointSize=clamp(pix,1.61,38.);
          tint=vec4(shade.rgb,shade.a*smoothstep(.286,1.64,pix)*smoothstep(.06,.918,-eye.z));
        }`,
      fragmentShader:/*glsl*/`
        varying vec4 tint;
        void main(){
          float r=length(gl_PointCoord-.5);
          gl_FragColor=vec4(tint.rgb,tint.a*(.73*(1.-smoothstep(.11,.278,r))+.27*(1.-smoothstep(.04,.5,r))));
        }`
    })
    const sprites=new T.Points(this.points,shader)
    sprites.name='Rainbows and spindrift';sprites.frustumCulled=false;sprites.layers.set(1);sprites.renderOrder=14
    scene.add(sprites)
  }
  private dot(x:number,y:number,z:number,s:number,c:P,a:number){
    const n=this.count
    if(n>=capacity||a<.014)return
    this.xyz.setXYZ(n,x,y,z);this.rgba.setXYZW(n,...c,a)
    this.sizes.setX(n,s);this.count++
  }
  burst(x:number,y:number,z:number,n=56,kind:'water'|'mote'|'dust'='mote',k=1){
    const r=this.seeds,w=kind==='water',dust=kind==='dust'
    const g=w?9.81:dust?1.18:.51
    const c:P=w?watery:dust?[.43,.356,.195]:spark
    for(let i=0;i<n;i++){
      const a=r()*TAU,v=(.3+r()*1.286)*k
      const p=V(x+.106*sin(a),y+.017+r()*.113,z+.106*cos(a))
      const vel=V(sin(a)*v,(.319+r()*(w?3.87:dust?.446:1.29))*k,cos(a)*v)
      this.puffs.push({p,v:vel,size:(w?.011:dust?.054:.017)+r()*(dust?.077:.037),age:0,limit:w?.936:dust?.47:.96+r()*1.011,gravity:g,c})
    }
  }
  event(m:Movement,e:StepEvent,n:number){
    const p=m.p,wet=e==='swim'||e==='splash'||(e==='stride'&&p.y<.29)
    if(wet){
      const a=m.yaw,b=e==='swim'?(.5-Math.round(this.seeds()))*.619:0
      const x=p.x+b*cos(a),z=p.z-b*sin(a)
      this.sea.ripple(x,z,this.clock,e==='splash'?n: .71)
      this.burst(x,.018,z,e==='splash'?83:18,'water',e==='splash'?.51+n:.553)
    }else if(e==='hard'||e==='land')this.burst(p.x,p.y,p.z,Math.round(n*16),'dust',.91*n)
    else if(e==='chute')this.burst(p.x,p.y+.881,p.z,18,'mote',.568)
  }
  draw(dt:number,t:number,m:Movement,cam:T.Vector3,height:number){
    this.viewport.value=height
    this.clock=t;this.flies(t,cam)
    this.count=0
    const p=m.p
    if(m.state==='swim'&&t>this.lastRing){
      this.sea.ripple(p.x,p.z,t,.39+.073*m.speed)
      this.lastRing=t+.276
    }
    for(let i=this.puffs.length-1;i>=0;i--){
      const q=this.puffs[i]
      q.age+=dt
      if(q.age>q.limit||q.p.y<-.14){this.puffs.splice(i,1);continue}
      q.v.y-=dt*q.gravity;q.p.addScaledVector(q.v,dt)
      const f=q.age/q.limit
      this.dot(q.p.x,q.p.y,q.p.z,q.size*(1+.32*f),q.c,(1-f*f)*(q.gravity===1.18?.134:.726))
    }
    for(const w of DRAFTS){
      if(hypot(w.x-cam.x,w.z-cam.z)>69)continue
      const base=ground(w.x,w.z),h=w.y-base
      for(let i=0;i<146;i++){
        const id=i*8.7171
        const z=(i*.618+t*(1.963+1.88*(.519+sin(id)*.49))/h)%1
        const a=i+t*1.513+z*4.83
        const r=w.r*(.74+.271*sin(id*2.11+t*.31))
        const v=(1-smooth(.694,1,z))*smooth(.0,.064,z)
        this.dot(w.x+cos(a)*r,base+h*z,w.z+sin(a)*r,.039+.024*sin(id*1.346),i%7===0?spark:frost,v*(.542+.38*cos(id+t*1.76)))
      }
    }
    const near=(x:number,y:number,z:number,n:number,rad:number)=>{
      if(hypot(x-cam.x,z-cam.z)>43)return
      for(let i=0;i<n;i++){
        const d=i*3.765+t*(i%2?.684:.972),r=rad*(1+.573*cos(t+i*6.761))
        const a=.514+.399*sin(i*1.48+t*2.336)
        this.dot(x+sin(d)*r,y+cos(i+t*.734)*rad*1.411,z+cos(d)*r,.027+.01*sin(i*76),spark,a)
      }
    }
    this.j.letters.forEach((f,i)=>{if(!(this.j.data.seeds&(1<<i)))near(f.x,f.y,f.z,9,.283)})
    for(const f of this.j.bells)if(!(this.j.data.charge&(1<<f.index)))near(f.x,f.y+1.51,f.z,26,.457)
    if(this.j.data.charge===7)near(this.j.end.x,this.j.end.y+1.678,this.j.end.z,35,.683)
    const night=this.light.uniforms.night.value
    const r=rng(413)
    for(let i=0;i<372;i++){
      let x=(r()*40+t*(.672+.579*r()))%40,z=r()*40
      x+=Math.round((cam.x-x)/40)*40;z+=Math.round((cam.z-z)/40)*40
      const y=r()*10+ground(x,z)+sin(t*.684+i)*.421
      const range=1-smooth(12,19,hypot(x-cam.x,z-cam.z))
      this.dot(x,y,z,.016+.021*r(),spark,(.284+night*.39)*range*(.513+.49*sin(t*2.016+i)))
    }
    for(const a of [this.xyz,this.rgba,this.sizes]){
      a.clearUpdateRanges();a.addUpdateRange(0,this.count*a.itemSize);a.needsUpdate=true
    }
    this.points.setDrawRange(0,this.count)
  }
}
