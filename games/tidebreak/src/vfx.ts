import * as THREE from 'three'
import type {Uniforms} from './scene'
import {clamp,random,smooth,T} from './math'
import type {Race} from './race'

const temp=new THREE.Vector3()
const jetPath=/*glsl*/`
  uniform float uPower;
  varying vec2 vUv;
  void main(){
    vUv=uv;
    gl_Position=projectionMatrix*viewMatrix*vec4(position,1.);
  }
`
const jetLight=/*glsl*/`
  uniform vec3 tint;
  uniform float luminous;
  varying vec2 vUv;
  void main(){
    float segment=abs(vUv.x*2.-1.);
    float intensity=(1.-smoothstep(0.,1.,segment))*(1.-smoothstep(.0,.99,vUv.y));
    intensity*=.9+.12*sin(vUv.y*27.3);
    gl_FragColor=vec4(tint,intensity*luminous);
  }
`
class Ribbon {
  mesh:THREE.Mesh<THREE.BufferGeometry,THREE.ShaderMaterial>
  pos:THREE.BufferAttribute
  pts:THREE.Vector3[]=[]
  private past=new THREE.Vector3()
  constructor(readonly dx:number,readonly y:number,readonly z:number,readonly width:number,readonly core:boolean){
    const geom=new THREE.BufferGeometry()
    const n=30,uv:number[]=[],index:number[]=[]
    this.pos=new THREE.BufferAttribute(new Float32Array((n+1)*6),3)
    this.pos.setUsage(THREE.DynamicDrawUsage)
    for(let i=0;i<=n;i++){
      const a=i*2
      uv.push(0,i/n,1,i/n)
      if(i)index.push(a-2,a-1,a,a-1,a,a+1)
      this.pts.push(new THREE.Vector3())
    }
    geom.setAttribute('uv',new THREE.Float32BufferAttribute(uv,2))
    geom.setAttribute('position',this.pos);geom.setIndex(index)
    const mat=new THREE.ShaderMaterial({uniforms:{tint:{value:core?new THREE.Vector3(.481,.533,.618):new THREE.Vector3(.81,1.13,1.3)},luminous:{value:.5}},
      transparent:true,depthWrite:false,side:THREE.DoubleSide,blending:THREE.AdditiveBlending,
      vertexShader:jetPath,fragmentShader:jetLight})
    this.mesh=new THREE.Mesh(geom,mat)
    this.mesh.renderOrder=4;this.mesh.frustumCulled=false
    this.mesh.layers.set(1)
  }
  draw(root:THREE.Object3D,dt:number,race:Race,camera:THREE.Camera,active:boolean){
    this.mesh.visible=active
    if(!active)return
    const pt=this.pts[0]
    pt.set(this.dx,this.y,this.z).applyMatrix4(root.matrixWorld)
    const reset=this.past.distanceToSquared(pt)>169
    this.past.copy(pt)
    const power=race.thrust
    const len=this.core?1.9+power*6.99:5.4+power*10.89
    const size=len/(this.pts.length-1)
    const response=1-Math.exp(-dt*103)
    this.mesh.material.uniforms.luminous.value=this.core?.063+.238*power:.046+power*.081+Math.abs(race.roll)*.307
    for(let i=0;i<this.pts.length;i++){
      const p=this.pts[i]
      const u=i/(this.pts.length-1)
      if(i>0){
        const q=this.pts[i-1]
        if(reset)p.copy(q)
        if(dt>0||reset){
          p.x+=(q.x-p.x)*response
          p.y+=(q.y-p.y)*response
          p.z=pt.z+size*i
        }
      }
      const w=this.width*(this.core?1.19-.86*u+.37*power:.93+.55*u)
      temp.subVectors(camera.position,p)
      temp.z=0
      if(temp.lengthSq()<.001)temp.set(0,1,0)
      temp.normalize()
      const nx=temp.y*w,ny=-temp.x*w
      this.pos.setXYZ(i*2,p.x-nx,p.y-ny,p.z)
      this.pos.setXYZ(i*2+1,p.x+nx,p.y+ny,p.z)
    }
    this.pos.needsUpdate=true
  }
}
function spawnSpray(common:Uniforms){
  const count=2520
  const geometry=new THREE.BufferGeometry()
  const rng=random(49)
  const seeds=new Float32Array(count*3)
  for(let i=0;i<count*3;i++)seeds[i]=rng()
  geometry.setAttribute('position',new THREE.BufferAttribute(seeds,3))
  const mat=new THREE.ShaderMaterial({uniforms:{...common,uWidth:{value:1},uSlide:{value:0}},
    transparent:true,depthWrite:false,blending:THREE.AdditiveBlending,
    vertexShader:/*glsl*/`
      uniform float uTime,uWidth,uSpeed,uSlide,uPower;
      uniform vec3 uCraft;
      uniform vec4 uSpray;
      uniform vec3 uDrift;
      varying float vOpacity;
      void main(){
        float u=fract(position.x+uTime*(1.521+position.y*1.037));
        float signX=position.z>.5?1.:-1.;
        float tip=step(.664,fract(position.z*187.361));
        float contact=uSpray.w;
        float width=1.-smoothstep(1.5,7.9,uCraft.y);
        float age=u*.49;
        vec3 p=uCraft;
        float steep=step(.858,position.y);
        float origin=mix(signX*2.013,uSpray.x,tip);
        float speedSide=mix(signX*(5.45+7.*position.y),(uSpray.z+(position.z-.5)*.934)*(7.328+contact*9.081),tip);
        p.x+=origin+speedSide*age+fract(position.z*47.)*.96-uSlide*age*.847;
        p.z+=mix(1.,uSpray.y,tip)+age*uSpeed+position.y*1.44;
        float launch=mix(1.71+position.y*6.258,3.28+position.y*13.132,tip);
        launch*=mix(width,contact,tip);
        p.y=.091+launch*age-6.612*age*age+fract(position.z*7.)*.274;
        vec4 mv=viewMatrix*vec4(p,1.);
        gl_Position=projectionMatrix*mv;
        vOpacity=mix(width,contact,tip)*smoothstep(.0,.089,u)*(1.-smoothstep(.26,.986,u))*(.15+.198*position.z);
        gl_PointSize=clamp((2.7+fract(position.x*91.)*9.)*uWidth/max(2.6,-mv.z),1.,39.);
      }`,
    fragmentShader:/*glsl*/`
      varying float vOpacity;
      void main(){
        vec2 uv=gl_PointCoord-.5;
        float f=1.-smoothstep(.024,.24,dot(uv,uv));
        gl_FragColor=vec4(.59,.85,1.,vOpacity*f);
      }`})
  const fx=new THREE.Points(geometry,mat);fx.frustumCulled=false;fx.layers.set(1)
  return fx
}
function speedLines(common:Uniforms){
  const geo=new THREE.BufferGeometry()
  const seeds:number[]=[],alpha:number[]=[]
  const rng=random(89)
  for(let i=0;i<87;i++){
    const a=rng()*T,r=4.2+rng()*11.73,z=rng()
    seeds.push(Math.cos(a)*r,Math.sin(a)*r,z,Math.cos(a)*r,Math.sin(a)*r,z)
    alpha.push(0,1)
  }
  geo.setAttribute('position',new THREE.Float32BufferAttribute(seeds,3))
  geo.setAttribute('tip',new THREE.Float32BufferAttribute(alpha,1))
  const mat=new THREE.ShaderMaterial({uniforms:{...common,uProgress:{value:0}},depthWrite:false,transparent:true,
    blending:THREE.AdditiveBlending,vertexShader:/*glsl*/`
      uniform float uProgress,uPower;
      attribute float tip;
      varying float alpha;
      void main(){
        float f=fract(position.z+uProgress*.0133);
        float d=64.-f*66.;
        vec3 p=vec3(position.xy,-d-tip*(1.3+uPower*6.1));
        gl_Position=projectionMatrix*vec4(p,1.);
        alpha=smoothstep(.38,.93,f)*(1.-tip)*(.022+uPower*.127);
      }`,fragmentShader:/*glsl*/`
      varying float alpha;
      void main(){gl_FragColor=vec4(.8,.91,1.,alpha);}
    `})
  const mesh=new THREE.LineSegments(geo,mat)
  mesh.frustumCulled=false;mesh.layers.set(1)
  return mesh
}

function sparks(){
  const geo=new THREE.BufferGeometry()
  const n=160,rng=random(77)
  const seeds=Float32Array.from({length:n*3},rng)
  geo.setAttribute('position',new THREE.Float32BufferAttribute(seeds,3))
  const mat=new THREE.ShaderMaterial({uniforms:{elapsed:{value:2},dir:{value:1}},
    transparent:true,depthWrite:false,blending:THREE.AdditiveBlending,vertexShader:/*glsl*/`
    uniform float elapsed,dir;
    varying float strength;
    void main(){
      vec3 p=vec3((position.x-.07)*dir*27.,position.y*36.-9.,position.z*80.-25.)*elapsed;
      p.y-=19.62*elapsed*elapsed;
      vec4 mv=modelViewMatrix*vec4(p,1.);
      strength=1.-smoothstep(0.,.67,elapsed);
      gl_Position=projectionMatrix*mv;
      gl_PointSize=clamp(45.*position.z/max(.7,-mv.z),1.,7.);
    }`,
    fragmentShader:/*glsl*/`
    varying float strength;
    void main(){gl_FragColor=vec4(4.6,1.,.12,strength);}
    `})
  const mesh=new THREE.Points(geo,mat);mesh.frustumCulled=false;mesh.layers.set(1)
  return mesh
}

export class FX {
  private contrails:Ribbon[]=[]
  private spray:ReturnType<typeof spawnSpray>
  private wind:ReturnType<typeof speedLines>
  private debris= sparks()
  constructor(scene:THREE.Scene,uniforms:Uniforms){
    this.spray=spawnSpray(uniforms)
    this.wind=speedLines(uniforms)
    scene.add(this.spray,this.wind,this.debris)
    for(const k of [-1,1]){
      for(const ribbon of [new Ribbon(k*5.929,.175,3.514,.053,false),new Ribbon(k*1.605,-.074,4.061,.406,true)]){
        this.contrails.push(ribbon)
        scene.add(ribbon.mesh)
      }
    }
  }
  hit(race:Race){
    this.debris.position.set(race.x+race.direction*4.1,race.y,-race.s-2.4)
    this.debris.material.uniforms.elapsed.value=0
    this.debris.material.uniforms.dir.value=-race.direction
  }
  move(root:THREE.Object3D,dt:number,race:Race,cam:THREE.Camera,active:boolean,motion:boolean,height:number){
    root.updateMatrixWorld()
    for(const trail of this.contrails)trail.draw(root,dt,race,cam,active&&root.visible)
    this.spray.visible=active&&(race.y<9||race.wash>.007)
    this.spray.material.uniforms.uWidth.value=height*.014
    this.spray.material.uniforms.uSlide.value=race.vx
    this.wind.visible=active&&motion
    this.wind.material.uniforms.uProgress.value=race.s
    const timer=this.debris.material.uniforms.elapsed
    timer.value+=dt
    this.debris.visible=active&&timer.value<.66
  }
}
