import * as THREE from 'three'
import {glsl,Uniforms} from './scene'
import {Model,Paint} from './model'
import {plates} from './plates'
import {clamp} from './math'

export const liveries=[
  {name:'日珥',color:0xcd4721,body:0xbab9ad},
  {name:'深潜',color:0x40a99b,body:0x475662},
  {name:'极昼',color:0xd6a23b,body:0xdbdcd2},
]
export const numberBlack:Paint=[0x131924,.5,.2,6]
export const numberWhite:Paint=[0xffffff,.35,.2,6]
export const numberAccent:Paint=[0xff4d0d,.35,.2,7]
export const badge=(i:number):[number,number,number,number]=>[0,1-(i+1)/4,1,1-i/4]

// Lettering and flight identification are drawn directly onto the hull.
function graphicTexture(){
  const c=document.createElement('canvas');c.width=1024;c.height=1024
  const ctx=c.getContext('2d')!
  ctx.fillStyle='white'
  ctx.save()
  ctx.translate(265,6);ctx.transform(1,0,-.22,1,0,0)
  function shape(...p:number[]){
    ctx.beginPath();ctx.moveTo(p[0],p[1])
    for(let i=2;i<p.length;i+=2)ctx.lineTo(p[i],p[i+1])
    ctx.closePath();ctx.fill()
  }
  shape(0,42,42,0,239,0,273,36,273,198,238,236,33,236,0,202)
  ctx.globalCompositeOperation='destination-out'
  shape(68,60,203,60,203,176,68,176)
  ctx.globalCompositeOperation='source-over'
  shape(297,0,553,0,553,55,409,236,319,236,463,59,297,59)
  ctx.restore()
  ctx.fillRect(22,96,115,12);ctx.fillRect(855,96,145,12)
  ctx.translate(0,256)
  shape(28,209,129,38,325,38,299,76,157,76,76,209)
  shape(103,209,170,104,283,104,262,137,188,137,148,209)
  shape(192,209,226,157,257,157,228,209)
  ctx.font='italic 900 119px Arial';ctx.fillText('T I D E',349,133)
  ctx.font='bold 52px Arial';ctx.fillText('F L I G H T    /    0 7',357,202)
  ctx.translate(0,256)
  for(let i=0;i<10;i++)shape(i*96+10,220,i*96+80,25,i*96+119,25,i*96+49,220)
  ctx.translate(0,256)
  shape(20,230,137,19,256,230)
  ctx.globalCompositeOperation='destination-out'
  ctx.fillRect(126,85,23,76);ctx.fillRect(126,175,23,22)
  ctx.globalCompositeOperation='source-over'
  ctx.font='900 96px Arial';ctx.fillText('CAUTION',310,118)
  ctx.font='bold 34px Arial';ctx.fillText('ENGINE INTAKE    /    KEEP CLEAR',312,174)
  ctx.fillRect(310,203,654,22)
  const tex=new THREE.CanvasTexture(c)
  tex.anisotropy=8
  return tex
}

// Conservative depth from two projections of the vehicle, baked once.
// Used for local ambient occlusion at wing roots and under the engine collars.
export function hullAtlas(model:Model){
  const w=768,h=896,p=model.pos,ix=model.index
  const c=new Uint8Array(w*h*4)
  for(let layer=0;layer<2;layer++){
    const x=new Float32Array(p.length/3),y=new Float32Array(p.length/3),z=new Float32Array(p.length/3)
    for(let i=0,k=0;i<p.length;i+=3,k++){
      x[k]=(p[i]/14+.5)*w
      y[k]=((layer===0?p[i+2]/18:p[i+1]/6)+.5)*h
      z[k]=((layer===0?p[i+1]/6:p[i+2]/18)+.5)*255
    }
    for(let i=0;i<ix.length;i+=3){
      const a=ix[i],b=ix[i+1],d=ix[i+2]
      const dx=x[b]-x[a],dy=y[b]-y[a],ex=x[d]-x[a],ey=y[d]-y[a]
      const det=dx*ey-dy*ex
      if(Math.abs(det)<.02)continue
      const minX=Math.max(0,Math.floor(Math.min(x[a],x[b],x[d]))),
        maxX=Math.min(w-1,Math.ceil(Math.max(x[a],x[b],x[d])))
      const minY=Math.max(0,Math.floor(Math.min(y[a],y[b],y[d]))),
        maxY=Math.min(h-1,Math.ceil(Math.max(y[a],y[b],y[d])))
      for(let yy=minY;yy<=maxY;yy++)for(let xx=minX;xx<=maxX;xx++){
        const u=((xx+.5-x[a])*ey-(yy+.5-y[a])*ex)/det
        const v=((yy+.5-y[a])*dx-(xx+.5-x[a])*dy)/det
        if(u<0||v<0||u+v>1)continue
        const k=(yy*w+xx)*4+layer
        c[k]=Math.max(c[k],Math.round(z[a]+u*(z[b]-z[a])+v*(z[d]-z[a])))
      }
    }
  }
  const tex=new THREE.DataTexture(c,w,h)
  tex.minFilter=tex.magFilter=THREE.LinearFilter
  tex.needsUpdate=true
  return tex
}

const vertex=/*glsl*/`
  attribute vec3 aColor;
  attribute vec3 aSurface;
  varying vec3 vColor;
  varying vec3 vSurface;
  varying vec3 vP;
  varying vec3 vN;
  varying vec3 vLocal;
  varying vec2 vUv;
  void main(){
    vColor=aColor;vSurface=aSurface;vUv=uv;
    vLocal=position;
    vec4 world=modelMatrix*vec4(position,1.);
    vP=world.xyz;
    vN=mat3(modelMatrix)*normal;
    gl_Position=projectionMatrix*viewMatrix*world;
  }
`
const fragment=glsl+/*glsl*/`
  uniform vec3 uPaint;
  uniform vec3 uWhite;
  uniform vec3 uGate;
  uniform float uPulse;
  uniform sampler2D uBadge;
  uniform sampler2D uPanels;
  uniform vec3 localSun;
  uniform sampler2D uAtlas;
  varying vec3 vColor;
  varying vec3 vSurface;
  varying vec3 vP;
  varying vec3 vN;
  varying vec3 vLocal;
  varying vec2 vUv;
  float contact(vec3 p,vec3 n){
    float tot=0.;
    vec2 top=p.xz/vec2(14.,18.)+.5;
    vec2 rear=vec2(p.x/14.,p.y/6.)+.5;
    for(int i=0;i<9;i++){
      float a=float(i)*2.4;
      float r=.021+float(i)*.037;
      vec2 off=vec2(cos(a),sin(a))*r;
      float y=(textureLod(uAtlas,top+off/vec2(14.,18.),0.).r-.5)*6.-p.y;
      float z=(textureLod(uAtlas,rear+off/vec2(14.,6.),0.).g-.5)*18.-p.z;
      float a1=smoothstep(.028+r*.32,.098+r*.87,y);
      float a2=smoothstep(.043+r*.38,.107+r*.83,z);
      tot+=a1*(.12+abs(n.y)*.66)+a2*(.12+abs(n.z)*.63);
    }
    return clamp(1.-tot*.094,.29,1.);
  }
  float selfShadow(vec3 p,vec3 L){
    float sh=1.;
    for(int j=1;j<21;j++){
      float t=.038*float(j)+.012*float(j*j);
      vec3 samplePos=p+L*t;
      vec2 uv=samplePos.xz/vec2(14.,18.)+.5;
      float above=(textureLod(uAtlas,uv,0.).r-.5)*6.-samplePos.y;
      sh=min(sh,1.-smoothstep(.062+t*.007,.155+t*.046,above));
    }
    return .084+.916*sh;
  }
  #ifdef VEHICLE
    // Trace the route height and shadow atlas in world space. Blend
    // intersected cliffs into the prefiltered sky over a roughness cone.
    vec3 localEnv(vec3 origin,vec3 r,vec3 bg,float rough){
      float cover=0.;
      vec3 rock=vec3(0.);
      float range=3.8;
      for(int i=0;i<15;i++){
        vec3 q=origin+r*range;
        vec2 st=fieldUV(q);
        vec4 terrain=textureLod(uLand,st,0.);
        vec2 h=terrain.rg*280.-8.;
        float halfWidth=.69+range*(.018+rough*rough*.315);
        float inCone=smoothstep(-halfWidth,halfWidth,h.x-q.y)*inField(st)
          *smoothstep(-.47,2.76,h.x)*smoothstep(-2.3,.9,q.y);
        float light=smoothstep(-6.,4.,h.x-h.y);
        vec3 color=mix(vec3(.037,.053,.063),vec3(.316,.206,.123),light);
        color*=.55+.45*terrain.a;
        color=mix(color,vec3(.223,.299,.369),1.-exp(-range*.0018));
        rock+=color*max(inCone-cover,0.);
        cover=max(inCone,cover);
        range=range*1.348+2.73;
      }
      return mix(bg,bg*(1.-cover)+rock,1.-smoothstep(.44,.77,rough));
    }
  #endif
  void main(){
    vec3 p=vP;
    int mode=int(vSurface.z+.5);
    if(p.y<-.3)discard;
    vec3 base=vColor;
    vec3 v=normalize(cameraPosition-p);
    vec3 n=normalize(vN+vec3(0.,.000003,.000001));
    if(dot(v,n)<0.)n=-n;
    float rough=vSurface.x;
    float metal=vSurface.y;
    float ao=1.;
    if(mode==1||mode==7)base=uPaint;
    if(mode==6||mode==7){
      if(texture2D(uBadge,vUv).a<.45)discard;
    }
    if(mode==4||mode==5||mode==8||mode==9||mode==10||mode==11){
      vec3 color=base*4.0;
      if(mode==5)color=uGate*(2.4+uPulse*1.7);
      if(mode==8)color*=.296+uPower*.911;
      if(mode==10)color=base*1.89;
      if(mode==11){
        float r=length(vec2(abs(vLocal.x)-1.605,vLocal.y+.074));
        float noise=texture2D(uNoise,vLocal.xy*.944+uTime*.42).a;
        color=mix(vec3(1.86,.492,.081),vec3(2.923,2.115,1.631),uPower);
        color*=.621+.493*noise+.35*smoothstep(.29,.49,r);
      }
      if(mode==9)color*=.1+1.73*pow(max(0.,cos(uTime*4.1+p.x*.27)),25.);
      gl_FragColor=vec4(atmosphere(color,p),1.);
      return;
    }
    vec3 r=reflect(-v,n);
    float nl=max(dot(n,uSun),0.);
    float nv=clamp(dot(n,v),.001,1.);
    vec3 h=normalize(v+uSun);
    float nh=max(dot(n,h),0.);
    float spec=pow5(1.-nv);
    float bias=sunLight(p+uSun*1.48);
    vec3 sunCol=vec3(3.6,2.305,1.12)*bias;
    #ifdef VEHICLE
      if(mode==0&&base.r>.73&&base.g>.73&&base.b>.57)base=uWhite;
      ao=contact(vLocal,n);
      sunCol*=selfShadow(vLocal,localSun);
      // Dominant-axis projection in body space stays attached during banking.
      vec3 q=vec3(abs(vLocal.x),vLocal.yz);
      vec2 sheet=vec2(q.x+.126*q.z+.25*q.y,q.z-.247*q.x+.579*q.y);
      vec2 yz=vec2(q.y-.3*q.x,q.z+q.x*.05);
      float axis=smoothstep(.713,1.16,q.y)*smoothstep(1.98,2.99,q.x);
      vec3 panel=texture2D(uPanels,mix(sheet,yz,axis)/vec2(5.422,5.106)).rgb;
      if(mode!=3&&mode!=6&&mode!=7){
        float wear=1.-smoothstep(1.89,3.927,q.z);
        float mark=clamp(.051+.47*wear,.12,.49);
        base*=1.+(panel.r-.519)*2.57*mark+(panel.g-.53)*.476;
        base+=vec3(.097,.09,.078)*smoothstep(.711,.926,panel.r);
        rough=clamp(rough+.396*(.579-panel.g)+.457*(.461-panel.b),.098,.79);
      }
      vec2 world=vec2(vLocal.x+abs(vLocal.y)*.42,vLocal.z+vLocal.y*.75);
      vec4 tex=texture2D(uNoise,world*vec2(.86,.24));
      vec4 paint=texture2D(uNoise,world*vec2(4.6,.25));
      float scratch=smoothstep(.79,.97,paint.b);
      base*=.942+.093*tex.b+.055*paint.a;
      base=mix(base,vec3(.47,.45,.42),.22*scratch);
      rough=clamp(rough+.086*(tex.b-.5)+scratch*.14,.04,1.);
      if(mode==3)ao=max(.82,ao);
    #else
      vec2 st=p.xz*.019+vec2(.006,.021)*p.y;
      vec4 stain=texture2D(uNoise,st);
      vec4 runs=texture2D(uNoise,p.xz*.17+p.y*.0029);
      float grime=smoothstep(.374,.872,stain.a*.72+runs.b*.391);
      float ox=smoothstep(.028,.239,stain.b*stain.a*runs.a);
      base*=.691+.251*stain.a+.181*runs.a-.332*grime;
      base=mix(base,vec3(.118,.062,.042),ox*.289);
      rough=clamp(rough+.316*grime+.191*ox,.071,.946);
    #endif
    vec3 env=skySample(normalize(vec3(r.x,abs(r.y),r.z)),1.+rough*5.);
    vec3 sea=mix(vec3(.015,.083,.105),vec3(.19,.26,.31),pow5(1.-abs(r.y)));
    env=mix(sea,env,smoothstep(-.18,.21,r.y));
    #ifdef VEHICLE
      env=localEnv(p,r,env,rough);
    #endif
    env=mix(env,vec3(.218,.269,.335),rough*.55);
    vec3 hemi=mix(vec3(.109,.195,.213),vec3(.786,.891,1.),n.y*.5+.5);
    vec3 albedo=base*(1.-metal);
    vec3 f0=mix(vec3(.042),base,metal);
    vec3 fr=f0+(1.-f0)*spec;
    float a=max(.015,rough*rough);
    float a2=a*a;
    float D=a2/(PI*pow(max(.001,nh*nh*(a2-1.)+1.),2.));
    float k=(rough+1.)*(rough+1.)*.125;
    float vis=1./(4.*(nv*(1.-k)+k)*(nl*(1.-k)+k)+.0001);
    vec3 fresnel=f0+(1.-f0)*pow5(1.-max(dot(h,v),0.));
    vec3 direct=sunCol*nl*(albedo+min(vec3(15.),D*vis*fresnel));
    vec3 rgb=albedo*hemi*.608+env*fr*(1.-rough*.47)+direct;
    if(mode==3){
      rgb=vec3(.011,.013,.015)+env*(.253+.743*spec)*vec3(.87,.799,.733)+direct;
      rgb+=vec3(.043,.027,.012)*pow(1.-nv,1.71);
    }
    #ifdef VEHICLE
      if(mode==1||mode==0&&metal>.19&&metal<.41&&rough<.61){
        float coatR=.115+.19*rough;
        float coatA=coatR*coatR*coatR*coatR;
        float den=1.-nh*nh*(1.-coatA);
        float coatD=coatA/(PI*den*den+.00002);
        float response=(.034+.966*spec)*(.87-.37*rough);
        rgb=rgb*(1.-response)+env*response+sunCol*nl*.038*min(53.,coatD)*vis;
      }
      rgb+=vec3(.34,.138,.037)*pow5(1.-nv)*max(0.,dot(n,uSun)+.31)*1.8;
      float motor=exp(-abs(abs(vLocal.x)-1.605)*2.37-abs(vLocal.y)*1.82-abs(vLocal.z-3.948)*2.15);
      rgb+=vec3(.413,.107,.037)*motor*(.455+uPower);
    #endif
    rgb*=ao;
    gl_FragColor=vec4(atmosphere(clamp(rgb,0.,31.),p),1.);
  }
`

let marks:THREE.CanvasTexture|undefined
export function metal(common:Uniforms,vehicle?:Model){
  if(!marks)marks=graphicTexture()
  return new THREE.ShaderMaterial({
    defines:vehicle?{VEHICLE:1}:{},side:THREE.DoubleSide,
    uniforms:{...common,uPaint:{value:new THREE.Color(liveries[0].color)},uWhite:{value:new THREE.Color(liveries[0].body)},
      uGate:{value:new THREE.Color(0x63ffe8)},uPulse:{value:1},
      uPanels:{value:vehicle?plates():null},localSun:{value:new THREE.Vector3()},uBadge:{value:marks},uAtlas:{value:vehicle?hullAtlas(vehicle):null}},
    vertexShader:vertex,fragmentShader:fragment
  })
}
