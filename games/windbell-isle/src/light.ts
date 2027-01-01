import * as THREE from 'three'
import {Footprints,contacts} from './contact'
import type {Actor} from './actor'
import {V,clamp} from './lib'
import {pepper} from './paint'
import {atmosphere} from './sun'
import {solid,pasture} from './solid'
import {strandTexture} from './groom'
import type {Surfaces} from './surfaces'
export {loadSky} from './surfaces'
export {atmosphere} from './sun'
export type U=Record<string,THREE.IUniform>
export const sun=V(-.732,1.012,.528).normalize()
const wingMotion=/*glsl*/`
  uniform vec4 loading;
  uniform float clockT;
  vec3 bend(vec3 p,float kind){
    if(kind<64.)return p;
    float wing=abs(p.x)/3.183;
    float load=loading.x;
    float flow=loading.y;
    float bank=loading.z*sign(p.x);
    float stow=loading.w;
    float a=stow*1.03*(.649+wing*.351);
    float c=cos(a),s=sin(a);
    float f=1.-smoothstep(-2.041,-1.076,p.z);
    vec3 t=vec3(p.x*c+p.z*s*sign(p.x)*.167,p.y,p.z-abs(p.x)*s*.492);
    float ripple=sin(clockT*6.763-abs(t.x)*2.14+p.z*1.946);
    t.y+=wing*wing*(.229*load+.165*bank+.049*ripple);
    t.z-=wing*wing*(.196*flow+.027*ripple);
    float tail=f*(.934-.271*stow);
    t.y+=tail*(.413*flow+.084*sin(7.514*clockT+p.z*3.741));
    t.x+=tail*(.157*cos(5.94*clockT+p.z*4.721)+.413*loading.z);
    return t;
  }
`
const vertex=wingMotion+/*glsl*/`
  attribute vec3 paint,ink;
  varying vec3 vPaint,vInk,vN,vP,vLocal;
  varying vec2 vUV;
  uniform float night;
  uniform vec3 hero;
  void main(){
    vec3 p=bend(position,ink.x);
    vec3 nm=normal;
    vLocal=p;vInk=ink;vPaint=paint;vUV=uv;
    if(ink.x>64.)vInk.x-=64.;
    #ifdef USE_INSTANCING
      float range=distance(instanceMatrix[3].xyz,cameraPosition);
      float shrink=1.-smoothstep(29.,52.,range);
      p=(instanceMatrix*vec4(p*shrink,1.)).xyz;
      nm=mat3(instanceMatrix)*nm;
      #ifdef USE_INSTANCING_COLOR
        vPaint*=instanceColor;
      #endif
    #endif
    vec4 world=modelMatrix*vec4(p,1.);
    vN=normalize(mat3(modelMatrix)*nm);
    float swing=ink.z;
    if(abs(swing)>.000001){
      float phase=clockT*1.74+world.z*.46-world.x*.785;
      if(ink.x>21.5&&ink.x<22.5){
        float gust=.881+.378*sin(clockT*.765-world.z*.091);
        swing*=gust;
        phase+=.461*sin(clockT*2.97+world.y*1.81-world.x*1.726);
      }
      float f=sin(phase)+.39*cos(phase*1.64+world.z*1.7+world.x*.769);
      world.x+=swing*(.33+.65*f);
      world.y+=swing*.18*sin(phase*.76);
      world.z+=.316*swing*cos(phase+world.x*.14);
      if(ink.x>20.5&&ink.x<21.5||abs(ink.x-35.)<.2){
        float f=-position.y*2.226+clockT*3.4-position.x*2.91+uv.x*.46;
        float flag=sin(f)+.412*cos(f*1.747+2.34*uv.y);
        world.z+=swing*flag*.812;
        world.y+=swing*.264*cos(clockT*4.61+world.x*2.57);
        vN=normalize(vN+swing*vec3(cos(f)*1.75,.718*sin(1.26*f),0.));
      }
      if(abs(ink.x-38.)<.2||abs(ink.x-47.)<.2){
        float wt=3.741*clockT+position.y*3.281-world.z*1.33+world.x*.37;
        world.xyz+=vN*swing*(sin(wt)*.58+.161*cos(wt*1.61));
      }
      if(ink.x>11.5&&ink.x<12.5){
        float l=distance(world.xz,hero.xz);
        vec2 fire=normalize(world.xz-hero.xz+vec2(.0001));
        world.xz+=fire*(1.-smoothstep(.06,.78,l))*swing*2.92;
      }
    }
    vP=world.xyz;
    gl_Position=projectionMatrix*viewMatrix*world;
  }
`
const depthV=wingMotion+/*glsl*/`
attribute vec3 ink;
varying vec3 vLeaf;
void main(){
  vLeaf=vec3(uv,ink.x);
  gl_Position=projectionMatrix*modelViewMatrix*vec4(bend(position,ink.x),1.);
}
`
const depthF=/*glsl*/`
varying vec3 vLeaf;
uniform sampler2D sprays,hairSheet;
void main(){
  if(abs(vLeaf.z-22.)<.3&&texture2D(sprays,vLeaf.xy).a<.384)discard;
  if(abs(vLeaf.z-31.)<.3){
    float count=floor(vLeaf.x*.25+.5);
    vec2 at=vLeaf.xy-vec2(count*4.,0.);
    float rim=.76+.193*cos(atan(at.x,at.y)*count);
    if(length(at)>rim)discard;
  }
  if(abs(vLeaf.z-29.)<.3&&texture2D(hairSheet,vLeaf.xy).a<.43)discard;
  gl_FragColor=vec4(1.);
}
`
function depthMap(n:number){
  const t=new THREE.WebGLRenderTarget(n,n,{format:THREE.RedFormat,minFilter:THREE.NearestFilter,magFilter:THREE.NearestFilter,depthBuffer:true})
  t.depthTexture=new THREE.DepthTexture(n,n,THREE.UnsignedIntType)
  return t
}
function lampGrid(scene:THREE.Scene){
  const spots:THREE.Vector3[]=[],a=V()
  scene.updateMatrixWorld()
  scene.traverse(obj=>{
    const mesh=obj as THREE.Mesh
    if(!mesh.isMesh||mesh.userData.portable)return
    const g=mesh.geometry,kind=g.getAttribute('ink'),p=g.getAttribute('position')
    if(!kind)return
    for(let i=0;i<p.count;i++)if(kind.getX(i)===8||kind.getX(i)===30){
      a.set(p.getX(i),p.getY(i),p.getZ(i)).applyMatrix4(mesh.matrixWorld)
      if(a.y>22||spots.some(s=>s.distanceToSquared(a)<1.91))continue
      spots.push(a.clone())
    }
  })
  const n=256,data=new Float32Array(n*n*4)
  for(let z=0;z<n;z++)for(let x=0;x<n;x++){
    const u=(x+.5)*208/n-80,v=(z+.5)*208/n-72
    let dd=59
    const o=(z*n+x)*4
    for(const s of spots){
      const d=(s.x-u)**2+(s.z-v)**2
      if(d<dd){
        dd=d;data[o]=s.x;data[o+1]=s.y+.234;data[o+2]=s.z
        data[o+3]=1-Math.min(1,d/59)
      }
    }
  }
  const t=new THREE.DataTexture(data,n,n,THREE.RGBAFormat,THREE.FloatType)
  t.needsUpdate=true;return t
}
export class Light {
  uniforms:U
  map:THREE.WebGLRenderTarget
  overhead:THREE.WebGLRenderTarget
  moving:THREE.WebGLRenderTarget
  camera=new THREE.OrthographicCamera(-112,112,112,-112,.5,474)
  nearCam=new THREE.OrthographicCamera(-8,8,8,-8,.5,72)
  mat:THREE.ShaderMaterial
  meadow:THREE.ShaderMaterial
  shadowMat:THREE.ShaderMaterial
  constructor(maps:Surfaces,small:boolean){
    const n=small?2048:4096
    this.map=depthMap(n)
    this.overhead=depthMap(small?1024:2048)
    this.moving=depthMap(small?768:1536)
    this.nearCam.layers.set(2)
    this.uniforms={
      sightline:{value:new THREE.Vector4()},weather:{value:maps.weather},pepper:{value:pepper()},boards:{value:maps.maps},relief:{value:maps.bump},
      rooms:{value:maps.rooms},sprays:{value:maps.sprays},woodland:{value:maps.woodland},hairSheet:{value:strandTexture()},clockT:{value:0},loading:{value:new THREE.Vector4()},soaked:{value:0},ringing:{value:0},carried:{value:V()},chimes:{value:Array.from({length:3},()=>new THREE.Vector4())},sunset:{value:0},night:{value:0},lamps:{value:null},
      portraitMap:{value:maps.cast},residents:{value:maps.residents},neighbours:{value:maps.neighbours},sun:{value:sun.clone()},shadows:{value:this.map.depthTexture},lightMatrix:{value:new THREE.Matrix4()},
      shadowPix:{value:new THREE.Vector2(1/n,1/n)},hero:{value:V(0,-200,0)},
      coverMap:{value:this.overhead.depthTexture},nearShadow:{value:this.moving.depthTexture},nearMatrix:{value:new THREE.Matrix4()},withNear:{value:0}
    }
    this.shadowMat=new THREE.ShaderMaterial({uniforms:{loading:this.uniforms.loading,clockT:this.uniforms.clockT,sprays:this.uniforms.sprays,hairSheet:this.uniforms.hairSheet},side:THREE.DoubleSide,vertexShader:depthV,fragmentShader:depthF,colorWrite:false})
    Object.assign(this.shadowMat.defaultAttributeValues,{ink:[0,0,0]})
    this.mat=new THREE.ShaderMaterial({uniforms:this.uniforms,vertexShader:vertex,fragmentShader:solid,side:THREE.DoubleSide})
    this.meadow=new THREE.ShaderMaterial({uniforms:this.uniforms,vertexShader:vertex,fragmentShader:pasture,side:THREE.DoubleSide})
  }
  async prepare(renderer:THREE.WebGLRenderer,cam:THREE.Camera){
    // Force compilation of the two large variants before the CPU builds the town.
    const warm=new THREE.Scene(),g=new THREE.BufferGeometry()
    warm.add(new THREE.Mesh(g,this.mat))
    const sprig=new THREE.InstancedMesh(g,this.meadow,1)
    sprig.setColorAt(0,new THREE.Color(1,1,1))
    warm.add(sprig)
    await renderer.compileAsync(warm,cam)
    g.dispose();sprig.dispose()
  }
  setHour(hour:number){
    const u=this.uniforms
    u.sunset.value=hour===1?1:0;u.night.value=hour===2?1:0
    u.sun.value.copy(hour===1?V(-.659,.327,-.83).normalize():hour===2?V(-.572,.343,-.949).normalize():sun)
  }
  addSky(scene:THREE.Scene){
    const sky=new THREE.Mesh(new THREE.BoxGeometry(3,3,3),new THREE.ShaderMaterial({
      uniforms:this.uniforms,depthTest:false,depthWrite:false,side:THREE.BackSide,
      vertexShader:/*glsl*/`
        varying vec3 dir;
        void main(){
          dir=position;
          vec4 p=projectionMatrix*vec4(mat3(viewMatrix)*position,1.);
          gl_Position=p.xyww;
        }`,
      fragmentShader:atmosphere+/*glsl*/`
        varying vec3 dir;
        void main(){gl_FragColor=vec4(clouds(dir),1.);}
      `
    }))
    sky.frustumCulled=false;sky.renderOrder=-20;sky.name='Summer trade winds'
    scene.add(sky)
  }
  bake(scene:THREE.Scene,renderer:THREE.WebGLRenderer,indirect=true){
    const cam=this.camera
    cam.position.copy(this.uniforms.sun.value).multiplyScalar(226).add(V(0,6,19))
    cam.lookAt(0,6,19);cam.updateMatrixWorld()
    this.uniforms.lightMatrix.value.multiplyMatrices(cam.projectionMatrix,cam.matrixWorldInverse)
    const old:THREE.Object3D[]=[]
    scene.traverseVisible(obj=>{
      if((obj as THREE.Mesh).isMesh&&!obj.castShadow){old.push(obj);obj.visible=false}
    })
    scene.overrideMaterial=this.shadowMat
    renderer.setRenderTarget(this.map);renderer.render(scene,cam)
    if(indirect){
      const top=new THREE.OrthographicCamera(-112,112,112,-112,.5,190.5)
      top.position.set(0,135,24);top.up.set(0,0,-1)
      top.lookAt(0,0,24);top.updateMatrixWorld()
      renderer.setRenderTarget(this.overhead);renderer.render(scene,top)
      if(!this.uniforms.lamps.value)this.uniforms.lamps.value=lampGrid(scene)
    }
    renderer.setRenderTarget(null)
    scene.overrideMaterial=null
    for(const obj of old)obj.visible=true
  }
  track(scene:THREE.Scene,renderer:THREE.WebGLRenderer,focus:THREE.Vector3,active:boolean){
    this.uniforms.withNear.value=+active
    if(!active)return
    const camera=this.nearCam
    camera.position.copy(this.uniforms.sun.value).multiplyScalar(36).add(focus)
    camera.lookAt(focus);camera.updateMatrixWorld()
    this.uniforms.nearMatrix.value.multiplyMatrices(camera.projectionMatrix,camera.matrixWorldInverse)
    scene.overrideMaterial=this.shadowMat
    renderer.setRenderTarget(this.moving);renderer.render(scene,camera)
    renderer.setRenderTarget(null)
    scene.overrideMaterial=null
  }
}

const postFragment=contacts+/*glsl*/`
  varying vec2 uv0;
  uniform sampler2D src;
  uniform sampler2D zMap;
  uniform vec2 pixel;
  uniform float night,focus,aperture,quality;
  uniform float sunset;
  float hash(vec2 p){return fract(52.982*fract(dot(p,vec2(.06711056,.00583715))));}
  float depth(vec2 uv){
    float f=texture2D(zMap,uv).x;
    return .12/(1.-f*(1.-.12/1150.));
  }
  vec3 neighbour(vec2 st){
    return eyePosition(st,depth(st));
  }
  // Reconstruct the receiving plane from the nearer side of each depth
  // discontinuity. Sample a shallow hemisphere around the surface normal,
  // so a steep street does not darken just because it slopes toward the lens.
  float ambient(vec2 uv,vec3 centre){
    vec2 x=vec2(pixel.x,0.),y=vec2(0.,pixel.y);
    vec3 a=neighbour(uv+x)-centre;
    vec3 b=centre-neighbour(uv-x);
    vec3 c=neighbour(uv+y)-centre;
    vec3 d=centre-neighbour(uv-y);
    vec3 du=abs(a.z)<abs(b.z)?a:b;
    vec3 dv=abs(c.z)<abs(d.z)?c:d;
    vec3 n=normalize(cross(du,dv)+vec3(0.,0.,1e-11));
    float z=-centre.z;
    float reach=min(.94,.111+.081*z);
    float pixels=clamp(reach/(pixel.y*slope.y*z),3.6,41.);
    vec2 span=pixel*pixels;
    float phase=.611*hash(gl_FragCoord.xy);
    vec2 ray=vec2(cos(phase),sin(phase));
    const mat2 turn=mat2(-.73737,.67549,-.67549,-.73737);
    float occ=0.;
    for(int i=0;i<16;i++){
      float f=(float(i)+.639)/16.;
      vec2 st=uv+ray*span*(.061+.939*f*f);
      st=(floor(st/pixel)+.5)*pixel;
      vec3 delta=neighbour(st)-centre;
      float d2=max(.000004,dot(delta,delta));
      float angle=dot(n,delta)*inversesqrt(d2);
      float face=max(.0,angle-.07);
      float falloff=1.-smoothstep(.008,1.768,d2/(reach*reach));
      occ+=falloff*face;
      ray=turn*ray;
    }
    float ink=clamp(max(max(a.z,-b.z),max(c.z,-d.z))/z*19.,0.,1.);
    return 1.-(min(.472,.122*occ)+.049*ink)*(1.-smoothstep(48.,139.,z));
  }
  void main(){
    vec2 uv=uv0;
    vec3 rgb=texture2D(src,uv).rgb;
    vec2 off=uv-.5;
    float z=depth(uv);
    vec3 view=eyePosition(uv,z);
    rgb*=footVisibility(view);
    if(quality>.5&&z<139.)rgb*=ambient(uv,view);
    if(aperture>.025&&focus>.12){
      float coc=abs(1.-focus/max(z,.012));
      float radius=clamp(coc*aperture*11.3,0.,14.);
      if(radius>.23){
        vec3 sum=rgb*.731;
        float total=.731;
        float start=hash(floor(uv/pixel))*.873;
        for(int j=0;j<23;j++){
          float a=float(j)*2.399963+start;
          float f=sqrt((float(j)+.612)/23.);
          vec2 st=uv+pixel*vec2(cos(a),sin(a))*f*radius;
          float d=depth(st);
          vec3 c=texture2D(src,st).rgb;
          float w=(1.-smoothstep(.06,.29,(z-d)/max(z,.1)))*(.893+.23*clamp(dot(c,vec3(.21,.72,.07)),0.,3.));
          sum+=c*w;
          total+=w;
        }
        rgb=mix(rgb,sum/total,smoothstep(.18,1.532,radius));
      }
    }
    vec3 bloom=vec3(0.);
    if(quality>.5)for(int i=0;i<14;i++){
      float a=float(i)*2.4;
      vec2 coord=uv+pixel*vec2(cos(a),sin(a))*(float(i)+.54)*1.897;
      vec3 c=texture2D(src,coord).rgb;
      float b=smoothstep(.82,2.68,dot(c,vec3(.266,.659,.075)));
      bloom+=min(c,vec3(5.))*b;
    }
    rgb+=bloom*.00411;
    rgb*=1.-(.145+.13*(night+sunset))*smoothstep(.026,.558,dot(off,off));
    rgb*=mix(vec3(.938,.937,.926),vec3(1.096,1.237,1.456),night);
    rgb=max(rgb,vec3(0.));
    // Soft highlight shoulder with a little hue preservation in highlights.
    vec3 mapped=(rgb*(rgb*2.51+.03))/(rgb*(rgb*2.43+.59)+.14);
    float l=dot(mapped,vec3(.234,.651,.115));
    mapped=mix(vec3(l),mapped,.935);
    rgb=pow(clamp(mapped,0.,1.),vec3(.454545));
    rgb+=mix(vec3(.044,.054,.083),vec3(.017,.018,.024),night+sunset)*(1.-rgb)*(1.-rgb);
    rgb+=vec3(.007,.022,.034)*(1.-rgb)*(1.-night-sunset);
    rgb+=(hash(gl_FragCoord.xy)-.5)*.0055;
    gl_FragColor=vec4(rgb,1.);
  }
`
export class Screen {
  boots=new Footprints()
  main:THREE.WebGLRenderTarget
  show=new THREE.Scene()
  cam=new THREE.OrthographicCamera(-1,1,1,-1,.1,2)
  uniforms:U
  quality=1
  constructor(public r:THREE.WebGLRenderer,light:Light){
    this.main=new THREE.WebGLRenderTarget(4,4,{depthBuffer:true,type:r.extensions.has('EXT_color_buffer_float')?THREE.HalfFloatType:THREE.UnsignedByteType})
    this.main.depthTexture=new THREE.DepthTexture(4,4,THREE.UnsignedIntType)
    this.uniforms={...this.boots.uniforms,src:{value:this.main.texture},zMap:{value:this.main.depthTexture},pixel:{value:new THREE.Vector2()},
      focus:{value:0},aperture:{value:0},quality:{value:1},night:light.uniforms.night,sunset:light.uniforms.sunset}
    const quad=new THREE.Mesh(new THREE.PlaneGeometry(2,2),new THREE.ShaderMaterial({
      uniforms:this.uniforms,depthTest:false,depthWrite:false,fragmentShader:postFragment,
      vertexShader:'varying vec2 uv0;void main(){uv0=uv;gl_Position=vec4(position.xy,0.,1.);}'
    }))
    quad.frustumCulled=false
    this.show.add(quad)
  }
  size(w:number,h:number,tier:number,native=false){
    const budget=[1152000,2400000,4800000][tier]
    const k=native?1:Math.min(tier===0?1.05:1.75,devicePixelRatio||1,Math.sqrt(budget/(w*h)))
    const width=Math.max(16,Math.round(w*k)),height=Math.max(16,Math.round(h*k))
    this.quality=tier
    this.r.setSize(width,height,false)
    this.main.dispose()
    this.main.samples=tier===0?0:tier===2?4:2
    this.main.setSize(width,height)
    this.uniforms.quality.value=tier
    this.uniforms.pixel.value.set(1/width,1/height)
  }
  draw(scene:THREE.Scene,cam:THREE.Camera,hero?:Actor,actors?:Actor[]){
    this.r.info.reset()
    this.r.setRenderTarget(this.main)
    this.r.render(scene,cam)
    this.r.setRenderTarget(null)
    this.boots.measure(cam,hero,actors)
    this.r.render(this.show,this.cam)
  }
}
