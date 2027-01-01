import * as THREE from 'three'
import {sun,Uniforms} from './scene'
export type Quality='auto'|'eco'|'high'|'ultra'
export type Level=0|1|2
const fullVertex=/*glsl*/`
  varying vec2 vUv;
  void main(){ vUv=uv; gl_Position=vec4(position.xy,0.,1.); }
`
const extract=/*glsl*/`
  uniform sampler2D tex;
  uniform vec2 stepUV;
  uniform float threshold;
  varying vec2 vUv;
  void main(){
    vec2 p=stepUV*.68;
    vec3 c=texture2D(tex,vUv+p).rgb+texture2D(tex,vUv-p).rgb;
    c+=texture2D(tex,vUv+vec2(p.x,-p.y)).rgb+texture2D(tex,vUv-vec2(p.x,-p.y)).rgb;
    c*=.25;
    float l=max(c.r,max(c.b,c.g));
    float q=clamp((l-.59)*1.4,.0,1.);
    gl_FragColor=vec4(c*mix(1.,q*q*(.37+.63*l/(l+2.)),threshold),1.);
  }
`
const gauss=/*glsl*/`
  uniform sampler2D tex;
  uniform vec2 dir;
  varying vec2 vUv;
  void main(){
    vec3 rgb=texture2D(tex,vUv).rgb*.227027;
    rgb+=(texture2D(tex,vUv-dir*1.384615).rgb+texture2D(tex,vUv+dir*1.384615).rgb)*.316216;
    rgb+=(texture2D(tex,vUv-dir*3.230769).rgb+texture2D(tex,vUv+dir*3.230769).rgb)*.070270;
    gl_FragColor=vec4(rgb,1.);
  }
`
const lightRays=/*glsl*/`
  uniform sampler2D depthTex,coast,wind;
  uniform mat4 camBasis,projInv;
  uniform vec3 eye;
  uniform float phase;
  uniform vec2 sunUV;
  uniform float aspect;
  varying vec2 vUv;
  float hash(vec2 x){return fract(52.982*fract(dot(x,vec2(.06711056,.00583715))));}
  void main(){
    vec2 v=sunUV-vUv;
    float dist=length(v*vec2(aspect,1.));
    float k=hash(gl_FragCoord.xy);
    float shafts=0.;
    vec2 inc=v*(.91/28.);
    vec2 coord=vUv+inc*k;
    for(int i=0;i<28;i++){
      float depth=texture2D(depthTex,coord).x;
      shafts+=smoothstep(.9989,.999995,depth);
      coord+=inc;
    }
    float f=exp(-5.7*dist);
    vec4 ray=projInv*vec4(vUv*2.-1.,texture2D(depthTex,vUv).r*2.-1.,1.);
    vec3 p=mat3(camBasis)*(ray.xyz/max(ray.w,.00001));
    float far=min(length(p),641.);
    vec3 u=normalize(p)*far;
    float mist=0.,silver=0.;
    for(int i=0;i<27;i++){
      float t=(float(i)+k)/27.;
      vec3 z=eye+u*(t*t);
      vec4 field=textureLod(coast,(vec2(z.x,-z.z)+vec2(512.,416.))/vec2(1024.,7168.),0.);
      float lit=smoothstep(-1.,4.,z.y+8.-field.g*280.);
      float ground=max(0.,z.y);
      vec2 drift=z.xz+.711*z.y+vec2(phase*.867,-.394*phase);
      float deck=textureLod(wind,drift*.00268,.0).a;
      float fleck=textureLod(wind,drift*.0126+vec2(.021*phase,.0),.0).a;
      float density=(.24+deck+.314*fleck)*exp(-ground*.168);
      float coastal=1.-smoothstep(.01,.59,field.b);
      float d1=(.288+.634*deck)*exp(-ground*.019);
      float haze=d1*.00018+density*(.00061+.0059*coastal*smoothstep(.315,.719,fleck*.676+deck*.324));
      float lengthStep=far*2.*t/27.;
      mist+=lengthStep*haze;
      silver+=lengthStep*haze*lit;
    }
    gl_FragColor=vec4(shafts*f*.016,mist,silver,1.);
  }
`
const compose=/*glsl*/`
  varying vec2 vUv;
  uniform sampler2D tex,glow0,glow1,glow2,glow3,rays,depthTex;
  uniform float thrust,impact,aspect,grainTime,quality,exposure,feedback,blur;
  uniform vec4 lens;
  uniform vec2 sunUV,stepUV;
  float defocus(vec2 uv){
    float depth=textureLod(depthTex,uv,0.).x;
    float inverseZ=mix(1./lens.z,1./lens.w,depth);
    // Background circle of confusion. Keep the airframe inside the
    // sharp zone and prevent its high-contrast edges bleeding into the sky.
    return smoothstep(.165,1.,1.-lens.x*inverseZ);
  }
  vec3 bokeh(vec2 uv,vec3 center,float noise){
    float f=defocus(uv),r=.0125*f*lens.y;
    if(r<stepUV.y*.42)return center;
    const mat2 turn=mat2(-.7373689,.6754903,-.6754903,-.7373689);
    vec2 d=vec2(cos(6.283185*noise),sin(6.283185*noise));
    vec3 sum=center;
    float w=1.;
    for(int i=0;i<36;i++){
      d=turn*d;
      float t=(float(i)+.5)/36.;
      vec2 p=uv+d*vec2(1./aspect,1.)*r*sqrt(t);
      float k=smoothstep(.06,.47,defocus(p)/f);
      vec3 c=textureLod(tex,p,0.).rgb;
      k*=1.+.153*min(3.,max(c.r,max(c.g,c.b)));
      sum+=k*c;
      w+=k;
    }
    return mix(center,sum/w,smoothstep(.38,2.18,r/stepUV.y));
  }
  float hash(vec2 p){
    vec3 p3=fract(vec3(p.xyx)*.1031);
    p3+=dot(p3,p3.yzx+33.33);
    return fract((p3.x+p3.y)*p3.z);
  }
  vec3 filmic(vec3 c){
    vec3 x=max(c,vec3(0.));
    vec3 y=(x*(2.51*x+.03))/(x*(2.43*x+.59)+.14);
    return pow(clamp(y,0.,1.),vec3(1./2.2));
  }
  float disk(vec2 p,float r){
    return 1.-smoothstep(r*.69,r,length(p));
  }
  vec3 antialias(vec2 uv,vec3 base){
    vec2 h=stepUV*.75;
    vec3 a=texture2D(tex,uv+vec2(h.x,h.y)).rgb;
    vec3 b=texture2D(tex,uv+vec2(-h.x,h.y)).rgb;
    vec3 c=texture2D(tex,uv+vec2(h.x,-h.y)).rgb;
    vec3 d=texture2D(tex,uv-h).rgb;
    vec3 w=vec3(.299,.587,.114);
    float la=dot(a,w),lb=dot(b,w),lc=dot(c,w),ld=dot(d,w),l0=dot(base,w);
    float lo=min(l0,min(min(la,lb),min(lc,ld)));
    float hi=max(l0,max(max(la,lb),max(lc,ld)));
    if(hi-lo<max(.054,hi*.22))return base;
    vec2 dir=vec2(lc+ld-la-lb,la+lc-lb-ld);
    float m=1./(min(abs(dir.x),abs(dir.y))+max(.012,(la+lb+lc+ld)*.022));
    dir=clamp(dir*m,-5.,5.)*stepUV;
    vec3 aa=.5*(texture2D(tex,uv+dir*.1667).rgb+texture2D(tex,uv-dir*.1667).rgb);
    vec3 bb=.5*aa+.25*(texture2D(tex,uv+dir*.5).rgb+texture2D(tex,uv-dir*.5).rgb);
    float l=dot(bb,w);
    return mix(base, (l<lo||l>hi)?aa:bb, quality<1.?.8:.52);
  }
  void main(){
    vec2 uv=vUv;
    vec2 radial=uv-vec2(.5,.54);
    float rr=dot(radial,radial);
    float noise=hash(gl_FragCoord.xy+grainTime);
    vec2 velo=radial*rr*blur*(thrust*.126+impact*.079);
    vec3 src=texture2D(tex,uv).rgb;
    vec3 rgb=antialias(uv,src);
    if(lens.y>.001)rgb=bokeh(uv,rgb,noise);
    if(length(velo)>.00022){
      vec3 speed=vec3(0.);
      for(int i=0;i<7;i++){
        speed+=texture2D(tex,uv-velo*(float(i)+noise)*.14285).rgb;
      }
      rgb=mix(rgb,speed/7.,smoothstep(.035,.29,rr)*.83);
    }
    vec2 offset=radial*rr*(.0019+thrust*.003+impact*.014)*blur;
    rgb.r=mix(rgb.r,texture2D(tex,uv+offset).r,.42);
    rgb.b=mix(rgb.b,texture2D(tex,uv-offset).b,.42);

    vec3 bloom=texture2D(glow0,uv).rgb*.148+texture2D(glow1,uv).rgb*.161;
    bloom+=texture2D(glow2,uv).rgb*.225+texture2D(glow3,uv).rgb*.22;
    rgb+=bloom;
    vec2 ratio=vec2(aspect,1.);
    vec2 light=(sunUV-.5)*ratio;
    vec2 toSun=(uv-sunUV)*ratio;
    float vis=0.;
    for(int i=0;i<7;i++){
      float a=float(i)*.8975979;
      vec2 sampleUV=sunUV+.013*vec2(cos(a),sin(a))/ratio;
      vis+=smoothstep(.99979,.999998,texture2D(depthTex,sampleUV).x);
    }
    vis*=.142857*smoothstep(.0,.066,.5-max(abs(sunUV.x-.5),abs(sunUV.y-.5)));
    vec2 p=(uv-.5)*ratio;
    float f=length(toSun);
    vec3 gold=vec3(1.,.603,.28);
    if(quality>.5){
      vec3 vapor=texture2D(rays,uv).rgb;
      float angle=exp(-f*3.31);
      vec3 fogLight=mix(vec3(.343,.467,.554),vec3(.722,.562,.398),angle);
      rgb*=exp(-vapor.g*.75);
      rgb+=fogLight*vapor.g*.343+vapor.b*(fogLight*.565+gold*(.267+angle*1.25));
      rgb+=vapor.r*gold*.26;
    }
    rgb+=vis*gold*(.009/(f+.04)+.33*exp(-f*13.));
    rgb+=vis*gold*(.19*exp(-abs(toSun.y)*300.-abs(toSun.x)*3.4));
    rgb+=vis*(vec3(.045,.057,.033)*disk(p+light*.69,.07)+vec3(.017,.064,.08)*disk(p+light*1.38,.159)
        +vec3(.084,.047,.024)*disk(p+light*.93,.023)+vec3(.016,.066,.086)*disk(p+light*1.81,.043));
    rgb*=1.-smoothstep(.105,.58,rr)*(.32+thrust*.12);
    float impactEdge=impact*smoothstep(.054,.54,rr);
    rgb+=impactEdge*vec3(.63,.035,.003);
    rgb+=vec3(.03,.48,.31)*feedback*smoothstep(.08,.61,rr);
    rgb=filmic(max(vec3(0.),rgb*exposure-.006));
    rgb=mix(vec3(dot(rgb,vec3(.21,.72,.07))),rgb,1.002);
    rgb+=vec3(-.007,.003,.009)*(1.-rgb);
    rgb+=.012*(noise-.5);
    gl_FragColor=vec4(rgb,1.);
  }
`
const material=(frag:string,props:Record<string,any>)=>new THREE.ShaderMaterial({
  depthTest:false,depthWrite:false,
  vertexShader:fullVertex,fragmentShader:frag,
  uniforms:Object.fromEntries(Object.entries(props).map(([key,value])=>[key,{value}]))
})
export class Film {
  main:THREE.WebGLRenderTarget
  lights:THREE.WebGLRenderTarget[]=[]
  temp:THREE.WebGLRenderTarget[]=[]
  rays:THREE.WebGLRenderTarget
  screen=new THREE.Scene()
  ortho=new THREE.OrthographicCamera(-1,1,1,-1,0,1)
  filter=material(extract,{tex:null,stepUV:new THREE.Vector2(),threshold:1})
  blur=material(gauss,{tex:null,dir:new THREE.Vector2()})
  scatter=material(lightRays,{depthTex:null,aspect:1,sunUV:new THREE.Vector2(),coast:null,wind:null,
    camBasis:new THREE.Matrix4(),projInv:new THREE.Matrix4(),eye:new THREE.Vector3(),phase:0})
  lens=new THREE.Vector4(10,0,.27,3500)
  final=material(compose,{lens:this.lens,tex:null,glow0:null,glow1:null,glow2:null,glow3:null,rays:null,depthTex:null,
    thrust:0,impact:0,feedback:0,grainTime:0,aspect:1,quality:1,exposure:.87,blur:1,
    sunUV:new THREE.Vector2(),stepUV:new THREE.Vector2()})
  quad=new THREE.Mesh(new THREE.PlaneGeometry(2,2),this.filter)
  tmp=new THREE.Vector3()
  level:Level=1
  float:boolean
  constructor(public renderer:THREE.WebGLRenderer){
    this.float=renderer.extensions.has('EXT_color_buffer_float')
    const type=this.float?THREE.HalfFloatType:THREE.UnsignedByteType
    this.main=new THREE.WebGLRenderTarget(4,4,{type,depthBuffer:true})
    this.main.depthTexture=new THREE.DepthTexture(4,4,THREE.UnsignedIntType)
    for(let i=0;i<4;i++){
      this.lights.push(new THREE.WebGLRenderTarget(4,4,{type,depthBuffer:false}))
      this.temp.push(new THREE.WebGLRenderTarget(4,4,{type,depthBuffer:false}))
    }
    this.rays=new THREE.WebGLRenderTarget(4,4,{depthBuffer:false})
    this.quad.frustumCulled=false
    this.screen.add(this.quad)
  }
  resize(w:number,h:number,level:Level){
    this.level=level
    const samples=level===2?4:0
    if(this.main.samples!==samples)this.main.dispose()
    this.main.samples=samples
    this.main.setSize(w,h)
    this.rays.setSize(Math.round(w/4),Math.round(h/4))
    for(let i=0;i<4;i++){
      const k=Math.pow(2,i+1+(level===0?1:0))
      const rw=Math.max(4,Math.round(w/k)),rh=Math.max(4,Math.round(h/k))
      this.lights[i].setSize(rw,rh)
      this.temp[i].setSize(rw,rh)
    }
  }
  pass(mat:THREE.ShaderMaterial,target:THREE.WebGLRenderTarget|null){
    this.quad.material=mat
    this.renderer.setRenderTarget(target)
    this.renderer.render(this.screen,this.ortho)
  }
  weather(uniforms:Uniforms){
    this.scatter.uniforms.coast=uniforms.uLand
    this.scatter.uniforms.wind=uniforms.uNoise
  }
  render(scene:THREE.Scene,camera:THREE.PerspectiveCamera,t:number,power:number,hit:number,feedback:number,motion:boolean){
    const r=this.renderer
    r.setRenderTarget(this.main)
    r.render(scene,camera)
    const u=this.final.uniforms
    const sunPos=this.tmp.copy(sun).multiplyScalar(1500).add(camera.position).project(camera)
    u.sunUV.value.set(sunPos.x*.5+.5,sunPos.y*.5+.5)
    u.stepUV.value.set(1/this.main.width,1/this.main.height)
    u.aspect.value=camera.aspect
    u.tex.value=this.main.texture
    u.depthTex.value=this.main.depthTexture
    u.quality.value=this.level
    u.grainTime.value=(t*17)%1024
    u.thrust.value=power;u.impact.value=hit;u.feedback.value=feedback
    u.blur.value=motion?1:0
    let src=this.main
    for(let i=0;i<4;i++){
      const l=this.lights[i]
      this.filter.uniforms.tex.value=src.texture
      this.filter.uniforms.threshold.value=i===0?1:0
      this.filter.uniforms.stepUV.value.set(1/src.width,1/src.height)
      this.pass(this.filter,l)
      this.blur.uniforms.tex.value=l.texture
      this.blur.uniforms.dir.value.set(1/l.width,0)
      this.pass(this.blur,this.temp[i])
      this.blur.uniforms.tex.value=this.temp[i].texture
      this.blur.uniforms.dir.value.set(0,1/l.height)
      this.pass(this.blur,l)
      u['glow'+i].value=l.texture
      src=l
    }
    if(this.level>0){
      const s=this.scatter.uniforms
      s.camBasis.value.copy(camera.matrixWorld)
      s.projInv.value.copy(camera.projectionMatrixInverse)
      s.eye.value.copy(camera.position)
      s.phase.value=t
      s.depthTex.value=this.main.depthTexture
      this.scatter.uniforms.aspect.value=camera.aspect
      this.scatter.uniforms.sunUV.value.copy(u.sunUV.value)
      this.pass(this.scatter,this.rays)
    }
    u.rays.value=this.rays.texture
    this.pass(this.final,null)
  }
}
