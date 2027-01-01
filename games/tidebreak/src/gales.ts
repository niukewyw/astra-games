import * as THREE from 'three'
import {T,noise,random,fbm,clamp,smooth,mix} from './math'
import {glsl,Uniforms} from './scene'
import {LandField} from './terrain'
import {curve} from './course'

// A needle canopy in the round. Individual boughs follow the taper of a tree,
// their forked ends and smaller needles are stored in a mipmapped cutout.
export function firBranch(){
  const c=document.createElement('canvas');c.width=c.height=512
  const g=c.getContext('2d')!,rnd=random(92)
  g.lineCap='round'
  const line=(x:number,y:number,r:number,h:number,w:number,v:number)=>{
    const l=Math.floor(v)
    g.strokeStyle='rgb('+l+','+l+','+l+')'
    g.beginPath();g.moveTo(x,y);g.lineTo(r,h);g.lineWidth=w;g.stroke()
  }
  function sprig(x:number,y:number,length:number,a:number,tier:number,shade:number){
    const endX=x+length*Math.sin(a),endY=y-length*Math.cos(a)
    line(x,y,endX,endY,Math.max(1,length*.025),shade*.5)
    if(tier===3){
      for(let j=0;j<14;j++){
        const u=j/14,t=a+(j%2?1:-1)*(.45+rnd()*.74)
        const l=(.19+rnd()*.81)*Math.min(18,(1-u)*length+3.2)
        const xx=mix(x,endX,u),yy=mix(y,endY,u)
        line(xx,yy,xx+Math.sin(t)*l,yy-Math.cos(t)*l,.92+rnd()*2.91,shade*(.71+.49*rnd()))
      }
      return
    }
    const n=[28,14,8][tier]
    for(let i=0;i<n;i++){
      const u=(i+.49*rnd())/n
      const t=a+(i%2?1:-1)*(.29+.693*rnd()+.24*(1-u))
      const l=length*(.389+rnd()*.216)*Math.pow(1-u,.566)
      sprig(mix(x,endX,u),mix(y,endY,u),l,t,tier+1,shade*.796+31+rnd()*36)
    }
  }
  sprig(252,515,475,.029,0,111)
  const tex=new THREE.CanvasTexture(c)
  tex.anisotropy=4
  return tex
}

export function conifer(seed=108){
  const rand=random(seed),p:number[]=[],n:number[]=[],uv:number[]=[],idx:number[]=[],tint:number[]=[]
  for(let i=0;i<51;i++){
    const t=(i+rand()*.5)/51
    const a=i*2.4+rand()*.46
    const c=Math.cos(a),s=Math.sin(a)
    const reach=(.138+.144*rand())*Math.pow(1-t,.583)
    const b=.151+.755*t
    const width=reach*(.349+.238*rand())
    const angle=-.352+rand()*.64+t*.884
    const hue=.52+rand()*.389+.269*t
    const o=p.length/3
    for(let row=0;row<3;row++)for(let j=0;j<3;j++){
      const f=row*.5,x=(j-1)*width
      const z=reach*f
      const y=b+angle*z-.21*width*Math.abs(j-1)+.041*f*f
      p.push((c*z-s*x)+.0081*t,smooth(-.11,1.11,y),s*z+c*x)
      n.push(c*(.831+.1*t)-s*(j-1)*.376,.68+t*.179,s*(.831+.1*t)+c*(j-1)*.376)
      uv.push(j*.5,f)
      tint.push(hue*(.47+.54*f))
      const off=o+row*3+j
      if(j&&row)idx.push(off-4,off-3,off,off-4,off,off-1)
    }
  }
  const o=p.length/3
  for(let i=0;i<=6;i++){
    const u=Math.cos(i*T/6),v=Math.sin(i*T/6)
    p.push(.013*u,-.319,.013*v,.002*u+.005,.987,.002*v)
    n.push(u,0,v,u,0,v)
    uv.push(-1,0,-1,1);tint.push(.53,.739)
    const q=o+2*i
    if(i)idx.push(q-2,q-1,q+1,q-2,q+1,q)
  }
  const g=new THREE.BufferGeometry()
  g.setAttribute('position',new THREE.Float32BufferAttribute(p,3))
  g.setAttribute('normal',new THREE.Float32BufferAttribute(n,3))
  g.setAttribute('uv',new THREE.Float32BufferAttribute(uv,2))
  g.setAttribute('hue',new THREE.Float32BufferAttribute(tint,1))
  g.setIndex(idx)
  return g
}
export class Taiga{
  groups:THREE.InstancedMesh[]=[]
  constructor(scene:THREE.Scene,common:Uniforms,field:LandField){
    const needle=firBranch(),geometry=conifer()
    const mat=new THREE.ShaderMaterial({
      uniforms:{...common,uBranch:{value:needle}},side:THREE.DoubleSide,
      vertexShader:/*glsl*/`
        uniform float uTime;
        attribute float hue;
        varying vec2 tex;
        varying vec3 p,N;
        varying vec3 tree;
        varying float c;
        void main(){
          tex=uv;N=normalize(mat3(instanceMatrix)*normal);
          tree=instanceMatrix[3].xyz;
          c=hue*(.8+fract(tree.z*.132)*.36);
          p=(instanceMatrix*vec4(position,1.)).xyz;
          p.x+=sin(uTime*1.803+tree.x*.53+tree.y*1.14)*.146*position.y*position.y;
          gl_Position=projectionMatrix*viewMatrix*vec4(p,1.);
        }`,
      fragmentShader:glsl+/*glsl*/`
        uniform sampler2D uBranch;
        varying vec2 tex;
        varying vec3 p,N,tree;
        varying float c;
        void main(){
          vec4 sampleLeaf=texture2D(uBranch,tex);
          float distanceEye=distance(cameraPosition,p);
          bool logWood=tex.x<0.;
          if(!logWood&&sampleLeaf.a<.294-.161*smoothstep(53.,287.,distanceEye))discard;
          float v=smoothstep(.0,.7,sampleLeaf.r);
          vec3 hue=mix(vec3(.019,.036,.016),vec3(.091,.137,.039),fract(tree.x*.713+tree.z*.13));
          if(logWood)hue=vec3(.047,.039,.033);
          float lighting=sunLight(p+uSun*2.4);
          float rim=pow(max(0.,dot(normalize(p-cameraPosition),uSun)),8.);
          vec3 irradiance=vec3(.363,.491,.647)+vec3(1.879,1.094,.531)*lighting*(.113+max(0.,dot(normalize(N),uSun))+.187*rim);
          vec3 col=hue*irradiance*c*(.38+v*.947);
          gl_FragColor=vec4(atmosphere(col,p),1.);
        }`
    })
    const r=random(8135),m=new THREE.Matrix4(),q=new THREE.Quaternion(),eul=new THREE.Euler(),scale=new THREE.Vector3(),pos=new THREE.Vector3()
    for(let start=-144;start<6620;start+=224){
      const stems:THREE.Matrix4[]=[]
      for(let j=0;j<2184;j++){
        const s=start+r()*224
        const x=curve(s)+(j%2?1:-1)*(33+r()**1.274*189)
        const y=field.at(x,s)
        if(y<3.786||y>183||Math.abs(x)>403)continue
        const cover=noise(x*.021,s*.017)+noise(x*.058,s*.063)*.39
        if(cover<.418||Math.abs(s-326)<29&&x>186)continue
        const slope=Math.max(
          Math.abs(field.at(x-1.43,s)-y),Math.abs(field.at(x+1.43,s)-y),
          Math.abs(field.at(x,s-1.47)-y),Math.abs(field.at(x,s+1.47)-y))
        if(slope>2.7)continue
        const h=(3.68+6.91*r())*(1.217-slope*.192)*(.7+.411*cover)
        const width=h*(.951+r()*.783)
        eul.set(r()*.112-.03,r()*T,.041-r()*.126)
        q.setFromEuler(eul)
        scale.set(width,h,width)
        field.shadeTree(x,s,h,width)
        pos.set(x,y-.437,s*-1)
        stems.push(m.compose(pos,q,scale).clone())
      }
      if(!stems.length)continue
      const trees=new THREE.InstancedMesh(geometry,mat,stems.length)
      stems.forEach((q,i)=>trees.setMatrixAt(i,q))
      trees.name='Sea pines'
      trees.userData.route=start
      trees.computeBoundingSphere()
      trees.layers.set(0)
      this.groups.push(trees);scene.add(trees)
    }
  }
  update(s:number,level:number,photo=false){
    for(const mesh of this.groups){
      const dz=mesh.userData.route-s
      mesh.visible=dz> (photo?-1630:-344)&&dz<1540
      if(!mesh.visible)continue
      mesh.count=Math.ceil(mesh.instanceMatrix.count*[.42,.827,1][level])
    }
  }
}
