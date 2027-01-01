import * as THREE from 'three'
import {metal,liveries} from './metal'
import {Uniforms} from './scene'
import {swift,elevon,EX,EY,EZ} from './airframe'

function makePlumes(common:Uniforms){
  const g=new THREE.CylinderGeometry(.106,.501,1,32,49,true)
  g.translate(0,.5,0);g.rotateX(Math.PI/2)
  const m=new THREE.ShaderMaterial({uniforms:common,transparent:true,
    depthWrite:false,side:THREE.DoubleSide,blending:THREE.AdditiveBlending,
    vertexShader:/*glsl*/`
    uniform float uPower,uTime;
    varying vec2 vUv;
    void main(){
      vUv=uv;
      vec3 p=position;
      float curtain=sin(uv.y*33.-uTime*36.)*.043;
      p.xy*=.931+.109*cos(uv.y*21.)+curtain;
      p.z*=1.271+uPower*5.981+.098*sin(37.*uTime);
      gl_Position=projectionMatrix*modelViewMatrix*vec4(p,1.);
    }`,
    fragmentShader:/*glsl*/`
    uniform float uPower,uTime;
    uniform sampler2D uNoise;
    varying vec2 vUv;
    void main(){
      float t=vUv.y;
      float f=pow(clamp(1.-t,0.,1.),1.71);
      float noise=texture2D(uNoise,vec2(vUv.x*2.,vUv.y*1.147-uTime*1.143)).a;
      float tendril=.69+.17*noise+.148*sin(vUv.x*100.531+sin(t*10.-uTime*12.)*.59);
      float shock=pow(.5-.5*cos(t*21.-.13*sin(52.*uTime)),3.1);
      vec3 gold=vec3(1.41,.499,.139);
      vec3 color=mix(gold,vec3(.127,.212,.391),smoothstep(.0,.361,t+uPower*.229));
      color+=vec3(.881,.748,.619)*shock*.569;
      gl_FragColor=vec4(color*f*tendril,.163+.441*uPower);
    }`
  })
  return new THREE.Mesh(g,m)
}
export class Craft {
  root=new THREE.Group()
  body:THREE.Mesh
  mat:THREE.ShaderMaterial
  flaps:THREE.Mesh[]=[]
  private inv=new THREE.Quaternion()
  constructor(uniforms:Uniforms){
    const b=swift()
    this.mat=metal(uniforms,b)
    this.body=b.mesh(this.mat)
    this.root.add(this.body)
    this.root.name='VX-07B · Swift'
    const flap=elevon()
    const exhaust=makePlumes(uniforms)
    for(const sign of [-1,1]){
      const f=new THREE.Mesh(flap,this.mat)
      f.position.set(sign*2.587,.149,2.664);f.scale.x=sign
      this.flaps.push(f);this.root.add(f)
      const plume=exhaust.clone()
      plume.position.set(sign*EX,EY,EZ-.034)
      this.root.add(plume)
    }
  }
  livery(i:number){
    const set=liveries[i]??liveries[0]
    this.mat.uniforms.uPaint.value.set(set.color)
    this.mat.uniforms.uWhite.value.set(set.body)
  }
  move(x:number,y:number,z:number,roll:number,pitch:number,yaw:number,brake:number){
    this.root.position.set(x,y,z)
    this.root.rotation.set(pitch,yaw,roll,'YXZ')
    this.mat.uniforms.localSun.value.copy(this.mat.uniforms.uSun.value).applyQuaternion(this.inv.copy(this.root.quaternion).invert())
    this.flaps[0].rotation.x=-brake*.56-roll*.47-.044
    this.flaps[1].rotation.x=-brake*.56+roll*.47-.044
  }
  ghost(){
    const m=new THREE.ShaderMaterial({transparent:true,depthWrite:false,side:THREE.DoubleSide,
      uniforms:{alpha:{value:.25}},
      vertexShader:/*glsl*/`
        varying float edge;
        varying vec3 p;
        void main(){
          vec4 mv=modelViewMatrix*vec4(position,1.);
          edge=1.-abs(dot(normalize(normalMatrix*normal),normalize(-mv.xyz)));
          p=position;
          gl_Position=projectionMatrix*mv;
        }`,
      fragmentShader:/*glsl*/`
        uniform float alpha;varying float edge;varying vec3 p;
        void main(){
          float stripe=.6+.4*sin(51.*p.y);
          gl_FragColor=vec4(.1,.85,1.,alpha*(.048+edge*edge*stripe*.83));
        }`
    })
    return new THREE.Mesh(this.body.geometry,m)
  }
}
