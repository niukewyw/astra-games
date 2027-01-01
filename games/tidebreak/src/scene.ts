import * as THREE from 'three'
import skyUrl from '../assets/horizon.png'
import albedoUrl from '../assets/rock_Diffuse.jpg'
import rockNormalUrl from '../assets/rock_nor_gl.jpg'

export const SIZE=1024, LENGTH=7168, OFFSET=416
export const skyYaw=.14
export const skyPitch=.135
export const sun=new THREE.Vector3(Math.sin(skyYaw)*Math.cos(skyPitch),Math.sin(skyPitch),-Math.cos(skyYaw)*Math.cos(skyPitch)).normalize()
export type Uniforms=Record<string,THREE.IUniform>
export async function loadMaps(){
  const loader=new THREE.TextureLoader()
  const [sky,rock,normal]=await Promise.all([skyUrl,albedoUrl,rockNormalUrl].map(url=>loader.loadAsync(url)))
  for(const t of [rock,normal]){
    t.wrapS=t.wrapT=THREE.RepeatWrapping
    t.anisotropy=4
  }
  return {sky,rock,normal}
}
export type Maps=Awaited<ReturnType<typeof loadMaps>>
export function commonUniforms(maps:Maps):Uniforms{
  return {
    uSky:{value:maps.sky},uRock:{value:maps.rock},uNormal:{value:maps.normal},
    uTime:{value:0}, uSun:{value:sun},uLand:{value:null},uNoise:{value:null},
    uMirror:{value:0},uCraft:{value:new THREE.Vector3()},uPower:{value:0},uSpeed:{value:0},
    uSeaTime:{value:0},uSpray:{value:new THREE.Vector4()},uDrift:{value:new THREE.Vector3()}
  }
}
export const glsl=/*glsl*/`
  uniform sampler2D uSky;
  uniform sampler2D uLand;
  uniform sampler2D uNoise;
  uniform float uTime;
  uniform vec3 uSun;
  uniform float uMirror;
  uniform vec3 uCraft;
  uniform float uPower;
  uniform float uSpeed;
  const float PI=3.14159265;
  float sat(float x){return clamp(x,0.,1.);}
  float pow5(float x){float q=x*x;return q*q*x;}
  vec2 fieldUV(vec3 p){
    return (vec2(p.x,-p.z)+vec2(512.0,416.0))/vec2(1024.0,7168.0);
  }
  float inField(vec2 st){
    return float(max(abs(st.x-0.5),abs(st.y-0.5))<.499);
  }
  float sunLight(vec3 p){
    vec2 uv=fieldUV(p);
    float shadow=texture2D(uLand,uv).g*280.-8.;
    return mix(1.,smoothstep(-2.,2.6,p.y-shadow),inField(uv));
  }
  vec3 skySample(vec3 d, float lod){
    float yaw=atan(d.x,-d.z);
    float alt=asin(clamp(d.y,-1.,1.));
    float u=(yaw-.14)/2.76+.5845;
    u=1.-abs(1.-mod(u,2.));
    // Continue into the back hemisphere for the orbit camera, keeping a single sun.
    u=mix(u,yaw>0.?.79:.22,smoothstep(1.42,2.19,abs(yaw)));
    u=mix(u,.114,smoothstep(2.67,PI,abs(yaw)));
    float v=(alt-.135)/.79+.138;
    vec3 c=texture2DLodEXT(uSky,clamp(vec2(u,v),.002,.998),lod).rgb;
    c=pow(c,vec3(2.2))*1.37;
    c*=mix(vec3(.85,.95,1.06),vec3(1.045,1.0,.98),smoothstep(.1,.86,c.r));
    c=mix(c,vec3(.054,.18,.288),smoothstep(.64,1.39,alt));
    c=mix(c,vec3(.23,.394,.50),smoothstep(1.88,2.86,abs(yaw))*.59);
    float mu=clamp(dot(d,uSun),0.,1.);
    c+=vec3(1.5,1.17,.67)*pow(mu,680.)+vec3(11.,8.5,4.6)*smoothstep(.99967,.99986,mu);
    return mix(c,vec3(.13,.23,.29),1.-smoothstep(-.18,.0,alt));
  }
  vec3 atmosphere(vec3 c, vec3 p){
    vec3 v=p-cameraPosition;
    float l=length(v);
    v/=max(.01,l);
    float mu=max(dot(v,uSun),0.);
    float k=pow(mu,18.);
    float h=exp(-max(p.y,0.)*.008);
    vec3 air=mix(vec3(.17,.31,.451),vec3(.92,.59,.343),k*.82);
    air+=vec3(.445,.207,.08)*pow(mu,119.);
    air=mix(air,vec3(.405,.606,.75),smoothstep(60.,330.,p.y)*.38);
    float f=1.-exp(-max(0.,l-29.)*(.00082+.00049*h+.00036*k));
    float mist=exp(-max(0.,p.y)*.082)*smoothstep(38.,360.,l)*.135;
    return mix(c,air,min(.997,f+mist*(1.-f)));
  }
`.replace('texture2DLodEXT(', 'textureLod(')
export function makeSky(common:Uniforms){
  const mat=new THREE.ShaderMaterial({uniforms:common,side:THREE.BackSide,depthWrite:false,depthTest:false,
    vertexShader:/*glsl*/`
      varying vec3 vDir;
      void main(){
        vDir=position;
        vec4 p=projectionMatrix*vec4(mat3(viewMatrix)*position,1.);
        gl_Position=p.xyww;
      }`,
    fragmentShader:glsl+/*glsl*/`
      varying vec3 vDir;
      void main(){
        vec3 ray=normalize(vDir);
        vec3 rgb=skySample(ray,0.);
        gl_FragColor=vec4(rgb,1.);
      }`
  })
  const sky=new THREE.Mesh(new THREE.BoxGeometry(4,4,4),mat)
  sky.frustumCulled=false
  sky.renderOrder=-200
  return sky
}
