import * as T from 'three'
import {Light,atmosphere} from './light'
import {DECK} from './island'
import {rng,sin,cos,TAU,V} from './lib'

export function fountainSpray(scene:T.Scene,light:Light){
  const src:number[]=[],enc:number[]=[],indices:number[]=[]
  for(let i=0;i<8;i++){
    const a=TAU*i/8
    for(let o=0;o<4;o++){
      for(let j=0;j<=33;j++)for(let h=0;h<=9;h++){
        const n=src.length/3,f=h*TAU/9
        src.push(sin(a),j/33,cos(a));enc.push(cos(f),sin(f),o)
        if(j&&h)indices.push(n-11,n-1,n,n-11,n,n-10)
      }
    }
  }
  const g=new T.BufferGeometry()
  g.setAttribute('position',new T.Float32BufferAttribute(src,3))
  g.setAttribute('arc',new T.Float32BufferAttribute(enc,3));g.setIndex(indices)
  g.boundingSphere=new T.Sphere(V(0,DECK+1.65,9),2.74)
  const mesh=new T.Mesh(g,new T.ShaderMaterial({
    uniforms:light.uniforms,side:T.DoubleSide,transparent:true,depthWrite:false,
    vertexShader:/*glsl*/`
      uniform float clockT;
      attribute vec3 arc;
      varying vec3 p,n;
      varying vec2 st;
      varying float weight;
      void main(){
        float u=position.y;
        float h=u*.613;
        vec3 tangent=vec3(position.x,0.,position.z),side=vec3(-position.z,0.,position.x);
        vec3 up=vec3(0,1,0);
        float b=arc.z,sz=step(.5,b);
        float phase=h-clockT;
        float seed=dot(tangent,vec3(11.,0.,8.))+b*18.317;
        float wave=sin(phase*26.137+seed)+.471*sin(phase*49.7+seed);
        float width=.061*(1.-.611*u)*(1.-.712*sz)*(.916+.102*wave);
        n=normalize(arc.x*side+arc.y*normalize(up*.69+tangent*9.81*h));
        float speed=.685+.053*wave+.074*sz*cos(seed);
        p=vec3(0.,8.16,9.)+tangent*(1.435+h*speed)-up*4.905*h*h+n*width;
        p+=side*(.032*sz*sin(b*4.19)+(.029+.064*sz)*u*sin(phase*19.9+seed));
        st=vec2(arc.x,phase);weight=1.-sz*.352;
        gl_Position=projectionMatrix*viewMatrix*vec4(p,1.);
      }`,
    fragmentShader:atmosphere+/*glsl*/`
      varying vec3 p,n;
      varying vec2 st;
      varying float weight;
      void main(){
        vec4 bubble=texture2D(pepper,st*vec2(.133,1.836));
        vec3 N=normalize(n+.72*(bubble.rgb-.5));
        vec3 V=normalize(cameraPosition-p);
        float light=sampleShadow(p,vec3(0,1,0));
        vec3 reflectDir=reflect(-V,N);
        vec3 sky=cloudTex(vec3(reflectDir.x,abs(reflectDir.y),reflectDir.z),2.);
        float fresnel=pow(1.-sat(abs(dot(V,N))),3.);
        float gleam=pow(sat(dot(sun,reflectDir)),96.);
        float foam=smoothstep(.472,.861,bubble.b+.107*(8.-p.y));
        vec3 fill=vec3(.361,.513,.593)*(.533*upper()+sunlight()*light*.572);
        vec3 rgb=mix(fill,sky*.931,fresnel*.821)+sunlight()*light*(gleam*4.+foam*.253);
        gl_FragColor=vec4(air(rgb,p),weight*(.279+.354*fresnel+.257*foam));
      }`
  }))
  mesh.name='Eight descending jets';mesh.renderOrder=6;mesh.layers.set(1)
  scene.add(mesh)
  const r=rng(7248),drops:number[]=[],data:number[]=[]
  for(let i=0;i<8;i++)for(let j=0;j<83;j++){
    const a=TAU*i/8,u=r()*TAU,k=.231+1.11*r()
    drops.push(1.837*sin(a)+.126*(r()-.5),6.411,9+1.837*cos(a)+.126*(r()-.5))
    data.push(k*sin(u),.293+1.821*r()**1.4,k*cos(u),r())
  }
  const spray=new T.BufferGeometry()
  spray.setAttribute('position',new T.Float32BufferAttribute(drops,3))
  spray.setAttribute('data',new T.Float32BufferAttribute(data,4))
  spray.boundingSphere=g.boundingSphere
  const flecks=new T.Points(spray,new T.ShaderMaterial({
    uniforms:light.uniforms,transparent:true,depthWrite:false,
    vertexShader:/*glsl*/`
      attribute vec4 data;
      uniform float clockT;
      varying float alpha;
      void main(){
        float period=data.y*.202;
        float u=fract(clockT/period+data.w);
        float age=u*period;
        vec3 p=position+data.xyz*age;
        p.y-=age*age*4.905;
        vec4 view=viewMatrix*vec4(p,1.);
        alpha=(1.-u*.651)*(.392+data.w*.31);
        gl_Position=projectionMatrix*view;
        gl_PointSize=clamp((8.+13.*data.w)/max(.1,-view.z),.96,6.);
      }`,
    fragmentShader:/*glsl*/`
      varying float alpha;
      uniform float night;
      void main(){
        float f=1.-smoothstep(.07,.5,length(gl_PointCoord-.5));
        gl_FragColor=vec4(vec3(.938,1.126,1.147)*(1.-night*.83),f*alpha);
      }`
  }))
  flecks.name='Basin splashes';flecks.layers.set(1);flecks.renderOrder=7;scene.add(flecks)
}
