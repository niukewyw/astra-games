import * as THREE from 'three'
import {clamp, mix, random,T} from './math'
import {glsl,Uniforms} from './scene'

// Periodic wind waves. RG holds the slope, B short waves, A low frequencies.
// Reuse the same power-of-two texture for erosion, spray, and material variation.
export function makeWind(){
  const n=512
  const out=new Uint8Array(n*n*4)
  const raw=new Float32Array(n*n)
  const long=new Float32Array(n*n)
  const detail=new Float32Array(n*n)
  const rng=random(1726)
  for(let level=0;level<7;level++){
    const freq=4<<level, mask=freq-1
    const amp=.65*Math.pow(.54,level)
    const seeds=Float32Array.from({length:freq*freq},rng)
    for(let j=0;j<n;j++){
      let y=j*freq/n
      const yy=Math.floor(y)
      y-=yy;y=y*y*(3-2*y)
      for(let i=0;i<n;i++){
        const id=i+j*n
        let x=i*freq/n
        const xx=Math.floor(x)
        x-=xx;x=x*x*(3-2*x)
        const v=mix(mix(seeds[xx+yy*freq],seeds[((xx+1)&mask)+yy*freq],x),
          mix(seeds[xx+((yy+1)&mask)*freq],seeds[((xx+1)&mask)+((yy+1)&mask)*freq],x),y)-.5
        long[id]+=v*amp
        if(level>1)detail[id]+=v*amp*3.55
        raw[id]+=v*amp
      }
    }
  }
  const args=Array.from({length:34},()=>{
    const size=3+Math.pow(rng(),2)*102
    const a=.51+(rng()-.5)*1.92
    return [Math.round(Math.sin(a)*size),Math.round(Math.cos(a)*size),.45/Math.pow(size,1.23),rng()*T]
  })
  const sin=Float32Array.from({length:2048},(_,i)=>Math.sin(i*T/2048))
  for(let y=0;y<n;y++)for(let x=0;x<n;x++){
    const p=x+y*n
    for(const [dx,dz,k,phase] of args){
      raw[p]+=k*sin[(4*(dx*x+dz*y)+326*phase+60*long[p])&2047]
    }
  }
  const encode=(f:number)=>Math.round(clamp(.5+f)*255)
  for(let y=0;y<n;y++)for(let x=0;x<n;x++){
    const p=x+y*n
    const dx=raw[((x+1)&511)+y*512]-raw[((x-1)&511)+y*512]
    const dz=raw[x+((y+1)&511)*512]-raw[x+((y-1)&511)*512]
    out[p*4]=encode(dx*3.7)
    out[p*4+1]=encode(dz*3.7)
    out[p*4+2]=encode(detail[p]*1.28)
    out[p*4+3]=encode(long[p]*1.28)
  }
  const tex=new THREE.DataTexture(out,n,n,THREE.RGBAFormat)
  tex.wrapS=tex.wrapT=THREE.RepeatWrapping
  tex.generateMipmaps=true
  tex.minFilter=THREE.LinearMipmapLinearFilter
  tex.magFilter=THREE.LinearFilter
  tex.anisotropy=4
  tex.needsUpdate=true
  return tex
}
const oceanVert=/*glsl*/`
  uniform float uSeaTime;
  varying vec3 vP;
  varying vec2 vSlope;
  void main(){
    vec2 p=position.xz+floor(cameraPosition.xz);
    float t=uSeaTime;
    vec4 a=p.x*vec4(.27, .46, -.53, .94) + p.y*vec4(.14,-.54, .36, 1.01) - t*vec4(1.75,2.5,2.38,3.37);
    vec4 amp=vec4(.211,.115,.081,.042);
    float wave=dot(sin(a),amp);
    vec4 dw=cos(a)*amp;
    vSlope=vec2(dot(dw,vec4(.27,.46,-.53,.94)),dot(dw,vec4(.14,-.54,.36,1.01)));
    vP=vec3(p.x,wave,p.y);
    gl_Position=projectionMatrix*viewMatrix*vec4(vP,1.);
  }
`
const oceanFrag=glsl+/*glsl*/`
  uniform mat4 uReflectMatrix;
  uniform sampler2D uReflection;
  uniform float uMirrorOn;
  uniform vec4 uSpray;
  uniform vec3 uDrift;
  varying vec3 vP;
  varying vec2 vSlope;
  const mat2 rot=mat2(.8,.6,-.6,.8);
  void main(){
    vec3 p=vP;
    vec2 x=p.xz;
    float t=uTime;
    vec3 view=cameraPosition-p;
    float d=length(view);
    view/=d;
    vec4 f0=texture2D(uNoise,x*.033+vec2(t*.008,-t*.017));
    vec4 f1=texture2D(uNoise,(rot*x)*.085+vec2(-t*.023,t*.012)+.022*f0.rg);
    vec4 f2=texture2D(uNoise,(x*rot)*.232+vec2(t*.032,t*.054)+.014*f1.rg);
    vec2 slopes=(f0.rg-.5)*.32 + ((f1.rg-.5)*rot)*.254 + (rot*(f2.rg-.5))*.188;
    vec2 shift=vSlope+slopes*(1.05+f0.a*.57);
    vec3 n=normalize(vec3(-shift.x,1.,-shift.y));
    vec3 r=reflect(-view,n);
    float nv=sat(dot(n,view));
    float vY=abs(view.y);
    float fr=.047+.935*pow5(1.-nv*.62-vY*.38);
    vec2 uv=fieldUV(p);
    vec4 land=texture2D(uLand,uv);
    float shore=mix(33.,land.b*31.875,inField(uv));
    float shadow=mix(1.,1.-smoothstep(4.5,11.,land.g*280.),inField(uv));
    float shoal=exp(-max(0.,shore)*.087);
    float shallow=.23+.74*shoal+(f0.a-.5)*.49;
    vec3 water=mix(vec3(.003,.016,.026),vec3(.014,.115,.132),sat(shallow));
    water*=.43+.59*shadow;
    water+=vec3(.008,.039,.048)*max(0.,shift.y+.12+p.y*1.37)*(f1.a+.31);
    vec3 litSky=skySample(normalize(vec3(r.x,max(.018,r.y),r.z)),1.7);
    vec3 reflection=litSky;
    if(uMirrorOn>.5){
      vec4 q=uReflectMatrix*vec4(x.x,0.,x.y,1.);
      vec2 b=.5+.5*q.xy/q.w;
      vec2 st=b+vec2(1.,-1.)*vec2(shift.x+shift.y*.29,shift.y)*mix(.094,.019,smoothstep(15.,240.,d));
      st=clamp(st,.001,.999);
      vec3 refl=texture2D(uReflection,st).rgb;
      float edge=smoothstep(0.,.045,min(min(st.x,1.-st.x),min(st.y,1.-st.y)));
      reflection=mix(litSky,refl,edge*.965);
    }
    water=mix(water,reflection,clamp(fr+.036,0.,.938));
    float spec=clamp(dot(normalize(uSun+view),n),0.,1.);
    float flatSpec=clamp(dot(uSun,reflect(-view,vec3(0,1,0))),0.,1.);
    float spark=pow(spec,840.)*6.7+pow(spec,127.)*.59+pow(flatSpec,89.)*.173;
    water+=shadow*vec3(1.65,1.14,.58)*spark;
    vec4 eddy=texture2D(uNoise,x*.079+vec2(.016*t,-.017*t)+.081*f0.rg);
    float surge=sin(t*1.17+shore*1.286+f0.a*3.19);
    float line=shore+1.05*surge-2.6*f0.a-1.93*eddy.a;
    float strands=1.-smoothstep(.035,.47,abs((f1.b-.48)*2.));
    float breaking=smoothstep(.343,.936,.43*eddy.b+.69*f2.b+.44*eddy.a-.088);
    float foam=(1.-smoothstep(.01,2.19+2.17*eddy.b,line))*(.122+.786*breaking)*strands;
    foam+=.387*(1.-smoothstep(.06,.561,abs(line-2.721-eddy.a*1.839)))*breaking;
    float whitener=smoothstep(.696,.892,vP.y*.788+(f1.a*.324+f0.a*.323)+.123*eddy.b+.167*f2.b);
    foam+=.361*whitener*breaking*strands;
    vec2 local=x-uCraft.xz;
    float down=exp(-max(0.,uCraft.y-1.5)*.244);
    float veil=smoothstep(0.,3.,local.y)*(1.-smoothstep(4.,50.,local.y));
    float trailX=local.x+uDrift.x*local.y/max(35.,uSpeed);
    float tracks=abs(abs(trailX)-1.778-max(local.y,0.)*.218);
    float wake=down*veil*exp(-tracks*.53)*(1.1+f2.b-f0.a)*smoothstep(15.,70.,uSpeed);
    float shockDist=abs(trailX-uSpray.x-uSpray.z*max(local.y-uSpray.y,0.)*.182);
    float splash=exp(-shockDist*.893)*veil*uSpray.w;
    foam+=wake*1.21+splash*.741*(.657+f1.b);
    water+=vec3(.024,.064,.079)*exp(-abs(trailX)*.257)*down*veil;
    water=mix(water,vec3(.45,.71,.75)*(.48+.55*shadow)+reflection*.17,sat(foam));
    float hull=exp(-dot(local*vec2(.24,.175),local*vec2(.24,.175)))*down;
    vec2 shadeUV=local+uSun.xz*min(48.,uCraft.y/uSun.y);
    float castShade=exp(-dot(shadeUV*vec2(.258,.219),shadeUV*vec2(.258,.219)));
    water*=1.-.617*hull-.274*castShade*shadow;
    float emp=exp(-abs(abs(local.x)-1.613)*.88)*exp(-abs(local.y-4.6)*.29)*down;
    water+=vec3(1.65,.65,.151)*emp*(.184+.683*uPower);
    gl_FragColor=vec4(atmosphere(water,p),1.);
  }
`
export class Ocean {
  mesh:THREE.Mesh
  private mirror=new THREE.PerspectiveCamera()
  private rt=new THREE.WebGLRenderTarget(32,32,{type:THREE.HalfFloatType,depthBuffer:true})
  private uniforms:Uniforms
  private forward=new THREE.Vector3()
  private up=new THREE.Vector3()
  enabled=true
  constructor(scene:THREE.Scene,common:Uniforms,float=true){
    if(!float)this.rt.texture.type=THREE.UnsignedByteType
    const n=242,m=293
    const geometry=new THREE.PlaneGeometry(2,2,n,m)
    const pos=geometry.getAttribute('position')
    // Concentrate vertices immediately below the camera. The outer rows extend to the horizon.
    for(let i=0;i<pos.count;i++){
      const u=pos.getX(i),v=pos.getY(i)
      const z=-v*157-v**11*2880
      const x=u*108+u**11*2800
      pos.setXYZ(i,x,0,z)
    }
    this.uniforms={...common,uReflectMatrix:{value:new THREE.Matrix4()},uReflection:{value:this.rt.texture},uMirrorOn:{value:1}}
    const material=new THREE.ShaderMaterial({uniforms:this.uniforms,vertexShader:oceanVert,fragmentShader:oceanFrag,side:THREE.DoubleSide})
    this.mesh=new THREE.Mesh(geometry,material)
    this.mesh.name='Ocean'
    this.mesh.frustumCulled=false
    this.mesh.renderOrder=2
    scene.add(this.mesh)
  }
  resize(width:number,height:number,scale:number){
    this.enabled=scale>0
    this.uniforms.uMirrorOn.value=this.enabled?1:0
    this.rt.setSize(Math.max(8,Math.round(width*scale)),Math.max(8,Math.round(height*scale)))
  }
  reflect(renderer:THREE.WebGLRenderer,scene:THREE.Scene,camera:THREE.PerspectiveCamera){
    if(!this.enabled)return
    const m=this.mirror
    m.position.copy(camera.position)
    m.position.y*=-1
    this.forward.set(0,0,-1).applyQuaternion(camera.quaternion)
    this.forward.y*=-1
    this.up.set(0,1,0).applyQuaternion(camera.quaternion)
    this.up.y*=-1
    m.up.copy(this.up)
    m.lookAt(this.forward.add(m.position))
    m.projectionMatrix.copy(camera.projectionMatrix)
    m.projectionMatrixInverse.copy(camera.projectionMatrixInverse)
    m.updateMatrixWorld()
    this.uniforms.uReflectMatrix.value.multiplyMatrices(m.projectionMatrix,m.matrixWorldInverse)
    this.mesh.visible=false
    this.uniforms.uMirror.value=1
    renderer.setRenderTarget(this.rt)
    renderer.render(scene,m)
    this.uniforms.uMirror.value=0
    this.mesh.visible=true
  }
}
