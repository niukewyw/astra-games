import * as THREE from 'three'
import {abs,TAU,floor,sin,cos,max,min,lerp,smooth,clamp,tint,tone,rng,fbm,noise,P,V,arr} from './lib'
import {City,land,ground,paved,trail,radius,DECK,PIER} from './island'
import {Brush,K} from './brush'
import {Light} from './light'
import {woodland} from './woodland'
import {soundings,reef as reefShape} from './coast'
import {waveGLSL} from './tide'
import {atmosphere,materialLight} from './sun'

const landFrag=atmosphere+materialLight+/*glsl*/`
  varying vec3 vP,vN;
  varying vec3 terrain;
  void main(){
    vec3 p=vP;
    if(p.y<-.67)discard;
    vec3 n=normalize(vN);
    if(n.y<0.)n=-n;
    vec3 faceN=n;
    vec2 uv=p.xz;
    vec4 f=texture2D(pepper,uv/13.7);
    vec4 detail=texture2D(pepper,uv/3.7);
    vec4 big=texture2D(pepper,uv/59.);
    float bloom=smoothstep(.341,.749,big.r*.53+big.g*.32+f.r*.15);
    float road=smoothstep(.13,.83,terrain.x+.49*(f.g-.5)+.36*(detail.g-.5));
    float shade=sampleShadow(p,n);
    float ao=skyVisibility(p,n);
    float rough=.784;
    float flatness=smoothstep(.51,.864,n.y+.184*(f.r-.5));
    vec2 soil=uv/3.017;
    vec3 grass=texel(soil,7.)*mix(vec3(.646,1.031,.514),vec3(1.13,1.417,.664),bloom);
    grass=mix(grass,mix(vec3(.234,.514,.169),vec3(.512,.637,.224),bloom),.498);
    grass*=.893+.18*detail.g;
    vec2 groundUV=uv/3.21;
    float footway=smoothstep(75.6,84.,p.z);
    float layer=mix(2.,8.,step(.5,footway));
    vec3 paving=texel(groundUV,layer);
    float dust=smoothstep(.47,.784,big.g*.46+detail.r*.226+f.g*.314);
    paving*=.872+.172*big.r+.109*f.g;
    paving=mix(paving,paving*vec3(.627,.583,.54),dust*.541);
    rough-=road*(.15+.33*dust);
    vec3 base=mix(grass,paving,road);
    n=normalize(mix(perturb(soil,7.,p,n,.671),perturb(groundUV,layer,p,n,.879),road));
    vec2 cliffUV=vec2(p.x+.821*p.z,p.y-.361*p.z)/6.39;
    vec3 rock=texel(cliffUV,6.)*vec3(.837,.916,.961);
    base=mix(rock,base,flatness);
    base*=.817+.214*big.a+.17*detail.g;
    base=mix(base*vec3(.51,.608,.621),base,smoothstep(-.12,1.129,p.y));
    n=normalize(mix(perturb(cliffUV,6.,p,faceN,.863),n,flatness));
    vec3 v=normalize(cameraPosition-p);
    vec3 c=radiance(p,n,faceN,v,linear(base),rough,.0,.947,ao,shade,13);
    float blob=exp(-dot(p.xz-hero.xz,p.xz-hero.xz)*5.61)*sat(1.-max(0.,hero.y-p.y)*.46);
    c*=1.-.184*blob;
    gl_FragColor=vec4(air(c,p),1.);
  }
`
const seaFrag=atmosphere+waveGLSL+/*glsl*/`
  uniform sampler2D groundMap;
  varying vec3 vP;
  varying vec4 mirrorUV;
  uniform sampler2D mirror;
  uniform float reflectOn;
  uniform vec4 wake[10];
  void main(){
    vec3 p=vP;
    vec2 coord=p.xz/512.+.5;
    vec2 bottom=texture2D(groundMap,coord).rg;
    float boundary=1.-smoothstep(.456,.497,max(abs(coord.x-.5),abs(coord.y-.5)));
    float coast=mix(-7.,bottom.r*32.-8.,boundary);
    float beach=16.-bottom.g*21.25*boundary;
    float t=clockT;
    vec2 uv=p.xz;
    vec4 f=texture2D(pepper,uv*.017+vec2(t*.006,t*.013));
    vec4 g=texture2D(pepper,uv*.051+vec2(t*.012,-t*.022)+f.rg*.023);
    vec4 h=texture2D(pepper,vec2(uv.x*.114,uv.y*.271)+vec2(-t*.029,t*.035)+g.rg*.043);
    vec4 i=texture2D(pepper,vec2(-uv.y*.183,uv.x*.531)+vec2(.012,-.035)*t+h.gb*.024);
    float d=length(cameraPosition-p);
    vec3 v=normalize(cameraPosition-p);
    vec2 slopes=waves(p.xz,t).yz;
    slopes+=.168*(f.gb-.5)+.114*(g.gb-.5)+.21*(h.rb-.5)+.128*(i.rb-.5);
    vec4 wind=texture2D(pepper,vec2(-uv.y*.81,uv.x*1.674)+vec2(-t*.036,t*.091)+h.ba*.053);
    slopes+=(wind.bg-.5)*.136*(1.-smoothstep(3.8,46.,d));
    float white=0.;
    if(distance(p.xz,hero.xz)<18.&&hero.y<8.){
      for(int j=0;j<10;j++){
        vec4 q=wake[j];
        float age=clockT-q.z;
        if(age<.0||age>2.07||q.w<.001)continue;
        vec2 off=p.xz-q.xy;
        float dist=length(off);
        float cycle=dist-.126-age*1.162;
        float ring=exp(-abs(cycle)*6.4)*q.w*(1.-smoothstep(.016,2.07,age));
        slopes+=off/max(.03,dist)*ring*sin(cycle*23.2)*.51;
        white+=ring*(.47+.52*h.g)+.42*exp(-dist*3.7-age*2.4)*q.w;
      }
    }
    vec3 n=normalize(vec3(-slopes.x,1.,-slopes.y));
    float fr=.037+.963*f5(1.-sat(dot(v,n)));
    float margin=beach+.478*(f.a-.5)+.372*(g.b-.5);
    float shoal=1.-smoothstep(.12,7.34+4.8*f.g,margin);
    float shallow=mix(shoal,smoothstep(-4.3,.37,coast+.31*(f.r-.5)),.41);
    shallow*=.911+.112*f.b+.066*h.g;
    vec3 base=mix(vec3(.0046,.063,.111),vec3(.044,.311,.211),shallow);
    base*=1.+noon()*vec3(.077,.227,.034);
    float light=sampleShadow(p,vec3(0,1,0));
    float scatter=pow(sat(dot(-v,sun)),4.)*(.057+.064*f.g+.075*h.r);
    vec3 radiance=upper()*.539+sunlight()*light*(.533+.38*g.g);
    vec3 water=(base+vec3(.031,.41,.33)*scatter)*radiance;
    vec3 r=reflect(-v,n);
    vec3 ref=cloudTex(normalize(vec3(r.x,abs(r.y),r.z)),2.93);
    if(reflectOn>.5){
      vec2 pr=.5+mirrorUV.xy/mirrorUV.w*.5;
      vec2 st=clamp(pr+(.119+.56*min(.1,1./max(d,1.)))*n.xz+vec2(0.,(g.b-.5)*.0095),.0,1.);
      float inside=smoothstep(.0,.062,min(min(pr.x,1.-pr.x),min(pr.y,1.-pr.y)));
      ref=mix(ref,texture2D(mirror,st).rgb,inside*.978);
    }
    ref=mix(ref,ref*vec3(.518,.779,.694),noon()*.704);
    water=mix(water,ref,.028+(.911-.314*noon())*fr);
    vec3 hv=normalize(v+sun);
    float lobe=pow(sat(dot(n,hv)),988.);
    water+=sunlight()*lobe*light*2.72;
    float coastPhase=.115*sin(2.341*t+uv.x*.916+g.r*1.37);
    float crest=coast+coastPhase+f.g*.45+g.b*.628+h.r*.17;
    float foam=smoothstep(-.421,.32,crest)*smoothstep(.347,.78,i.b*.42+h.a*.34+g.g*.24);
    float swash=smoothstep(.33,.676,f.b*.41+i.r*.317+h.a*.273);
    float line=abs(margin-1.17-.311*sin(t*.945+f.b*6.)-.417*(g.b-.491));
    foam=max(foam,(1.-smoothstep(.17,.916,margin))*(.146+.464*swash));
    foam+=.669*swash*(1.-smoothstep(.007,.483,line));
    float cap=smoothstep(.764,.957,i.b*.412+h.b*.472+g.a*.116);
    water=mix(water,radiance*.812,sat(foam+cap*.63+white*smoothstep(.25,.82,h.g+i.a*.217)));
    gl_FragColor=vec4(air(water,p),1.);
  }
`

export class Sea {
  mesh:THREE.Mesh
  cam=new THREE.PerspectiveCamera()
  target=new THREE.WebGLRenderTarget(16,16,{depthBuffer:true,type:THREE.HalfFloatType})
  tex=new THREE.Matrix4()
  eye=V()
  wakes=Array.from({length:10},()=>new THREE.Vector4(0,0,-5,0))
  cursor=0
  ripple(x:number,z:number,t:number,n:number){
    this.wakes[this.cursor].set(x,z,t,n)
    this.cursor=(this.cursor+1)%this.wakes.length
  }
  mat:THREE.ShaderMaterial
  active=true
  constructor(scene:THREE.Scene,light:Light,city:City){
    const map=soundings(scene)
    this.mat=new THREE.ShaderMaterial({
      side:THREE.DoubleSide,
      uniforms:{...light.uniforms,wake:{value:this.wakes},mirror:{value:this.target.texture},mirrorMatrix:{value:this.tex},reflectOn:{value:1},groundMap:{value:map}},
      vertexShader:waveGLSL+/*glsl*/`
        uniform float clockT;
        uniform mat4 mirrorMatrix;
        varying vec3 vP;
        varying vec4 mirrorUV;
        void main(){
          vP=position;
          mirrorUV=mirrorMatrix*vec4(vP,1.);
          vP.y=waves(vP.xz,clockT).x;
          gl_Position=projectionMatrix*viewMatrix*vec4(vP,1.);
        }
      `,fragmentShader:seaFrag
    })
    const grid=new THREE.PlaneGeometry(2,2,254,254)
    const pos=grid.getAttribute('position')
    for(let i=0;i<pos.count;i++){
      const x=pos.getX(i),z=pos.getY(i)
      pos.setXYZ(i,x*107+x**13*593,0,30-z*139-z**13*560)
    }
    this.mesh=new THREE.Mesh(grid,this.mat);this.mesh.name='Sapphire sound';scene.add(this.mesh)
    this.mesh.renderOrder=4
  }
  size(w:number,h:number,quality:number){
    this.active=quality!==0
    this.mat.uniforms.reflectOn.value=this.active?1:0
    const k=quality===2?.5:.34
    this.target.setSize(Math.round(w*k),Math.round(h*k))
  }
  draw(scene:THREE.Scene,r:THREE.WebGLRenderer,cam:THREE.PerspectiveCamera){
    if(!this.active)return
    if(!r.extensions.has('EXT_color_buffer_float'))this.target.texture.type=THREE.UnsignedByteType
    const m=this.cam
    m.position.copy(cam.position)
    m.position.y*=-1
    m.up.set(0,1,0).applyQuaternion(cam.quaternion);m.up.y*=-1
    this.eye.set(0,0,-1).applyQuaternion(cam.quaternion);this.eye.y*=-1
    m.lookAt(this.eye.add(m.position))
    m.projectionMatrix.copy(cam.projectionMatrix)
    m.projectionMatrixInverse.copy(cam.projectionMatrixInverse)
    m.updateMatrixWorld()
    this.tex.multiplyMatrices(m.projectionMatrix,m.matrixWorldInverse)
    // Move the reflected camera's near plane onto the water to exclude
    // foundations, keel undersides and deposits below the waterline.
    const plane=new THREE.Plane(V(0,1,0),.186).applyMatrix4(m.matrixWorldInverse)
    const k=new THREE.Vector4(...plane.normal.toArray(),plane.constant)
    const q=new THREE.Vector4(Math.sign(k.x),Math.sign(k.y),1,1).applyMatrix4(m.projectionMatrixInverse)
    k.multiplyScalar(2/k.dot(q))
    const e=m.projectionMatrix.elements
    e[2]=k.x;e[6]=k.y;e[10]=k.z+1;e[14]=k.w
    m.projectionMatrixInverse.copy(m.projectionMatrix).invert()
    this.mesh.visible=false
    r.setRenderTarget(this.target);r.render(scene,m);r.setRenderTarget(null)
    this.mesh.visible=true
  }
}
export function makeLand(scene:THREE.Scene,light:Light){
  const G=new THREE.PlaneGeometry(166,236,336,470)
  const a=G.getAttribute('position'),region=[]
  for(let i=0;i<a.count;i++){
    const x=a.getX(i),z=35-a.getY(i),y=land(x,z)
    a.setXYZ(i,x,y,z)
    region.push(paved(x,z),0,0)
  }
  G.setAttribute('terrainData',new THREE.Float32BufferAttribute(region,3))
  G.computeVertexNormals()
  const m=new THREE.ShaderMaterial({side:THREE.DoubleSide,uniforms:light.uniforms,
    vertexShader:/*glsl*/`
      attribute vec3 terrainData;
      varying vec3 vP,vN;
      varying vec3 terrain;
      void main(){
        vP=position;vN=normal;terrain=terrainData;
        gl_Position=projectionMatrix*viewMatrix*vec4(vP,1.);
      }`,fragmentShader:landFrag})
  const mesh=new THREE.Mesh(G,m);mesh.castShadow=true;mesh.name='Windbell Isle';scene.add(mesh)
}

// The three headlands overlap asymmetrically. Sample the elevation at the
// same angle on either side of a sector boundary to keep the silhouette intact.
export function horizon(scene:THREE.Scene,light:Light){
  for(let layer=0;layer<3;layer++){
    const facets=14,along=layer===0?135:88,rows=layer===0?86:42
    const rand=rng(219+layer*221)
    for(let sector=0;sector<facets;sector++){
      const b=new Brush('Outer headlands')
      const escarpment=new Brush('Shore rock')
      for(let i=0;i<=along;i++){
        const a=(i/along+sector)*TAU/facets,c=cos(a),s=sin(a)
        const cut=noise(3.24*c+14*layer+97.1,s*2.49)
        const ridges=fbm(4.473*c+86.3*layer,5.17*s,5)
        const coves=fbm(7.44*c+73.717,s*6.82+12.8,4)
        const erosion=fbm(c*38.971+41,s*34.32+146,4)
        const aroundHill=52*smooth(.796,.993,s)
        const radius=layer===0?95.3+aroundHill+noise(c*3.86+47,s*3.713)*32+coves*15.34:
          111+layer*123+noise(c*3.86+47+layer*197,s*3.713)*87
        const exposure=layer===0?smooth(.226,.638,cut):.57+.43*cut
        const valley=smooth(.07,.68,ridges)
        const height=[34.7,54,79][layer]*(.727+.507*valley)*(.463+.607*exposure)
        const broad=smooth(.178,.76,coves*.47+cut*.53)
        const skew=layer===0?.841+.413*noise(c*4.47+layer*74.138,s*4.97):.961+.117*noise(c*4.17+layer*37.,s*3.09)
        const saddle=fbm(c*9.1+layer*18.56,s*8.131,5)
        for(let j=0;j<=rows;j++){
          const t=j/rows
          const wave=fbm(c*16+.74*t+layer*52.61,s*17+t*1.43,5)
          const edge=fbm(2.38+t*2.52+c*6.1+layer*44,s*7.4+2.316*t,4)
          const advance=(1-smooth(.023,.263,t))
          const f=t+wave*.028+(layer===0?.026*(erosion-.481)*advance:0)
          const r=radius+f*(layer===0?119:129+layer*15)*skew
          const x=r*c,z=r*s
          const rock=fbm(x*.049,z*.037,4)
          const plate=Math.pow(max(0,sin(t*Math.PI)),.783)
          let y=-6.6+plate*(height*(.267+edge*.656+.373*saddle+.216*wave)+(.5-rock)*13.7)+min(1.,t*4)*(wave-.5)*6.41
          const lawn=layer===0||layer===1&&rock>.16
          const g=fbm(x*.0121+118.,z*.0154+43.,4)
          let track=0,weathering=0
          if(layer===0){
            // Slumped banks at the inner ends of coves, ledges at points
            // and eroded gullies following the same rock grain across tiers.
            const gully=.067*(wave-.5)+.106*(g-.46)+.04*(saddle-.49)
            const road=t+gully+.01*(rock-.5)
            const toe=smooth(.017,.086,t+.018*(rock-.5))
            const fault=fbm(x*.017+9,z*.027+24,4)-.483
            const slope=smooth(.035,.881,t)
            const weathered=fbm(x*.084,z*.103,5)-.475
            const cleft=abs(noise(x*.081+58.94,z*.059)-.411)
            const groove=1-smooth(.01,.079,cleft)
            const scarp=smooth(.314,.892,.583*broad+.616*g+.412*fault)
            const delay=.119*(1.-scarp)
            const foreshore=6.684*toe+smooth(.058,.096+delay,t+.018*weathered+.067*fault)*scarp*(4.737+6.321*cut)
            const ledge=smooth(.293,.331+delay,road+.022*(rock-.411)+.124*fault)
            const bluff=smooth(.561,.626+delay,road+.076*(edge-.43)-.091*(saddle-.5))
            const head=1.-smooth(.717,1.,t)
            const rise=(6.9+7.21*coves)*ledge+(4.8+13.64*saddle)*bluff
            const crag=1.013*(erosion-.5)*advance+1.731*weathered-.543*groove
            const upland=10.13*(g-.331)+6.192*(edge-.411)+(wave-.443)*7.413
            const rugged=foreshore+rise*scarp+12.338*slope
            const low=6.395*toe+9.035*smooth(.06,.581,t)+15.211*slope
            const mix=smooth(.287,.689,broad*.436+.426*cut+.29*g)
            const elevation=lerp(low,rugged,mix)+upland*.817*toe+crag*(.39+.616*scarp)+7.442*fault*toe
            y=-6.217+head*(elevation+1.146*toe)
            const path=.216+.033*sin(a*13.512)+.051*(coves-.48)+.033*(saddle-.519)
            track=(1-smooth(.006,.024,abs(t-path)))*smooth(.21,.66,ridges)
            weathering=weathered
            if(i%4===0&&j===8&&rand()<.596){
              const size=1.17+rand()**1.87*5.77
              const height=size*(.481+rand()*.628)*(.614+scarp*.652)
              const d=r-1.47-.427*size-rand()*1.47
              const col=tint(0x8d8981,0x7f878b,rand())
              reefShape(escarpment,rand,c*d,s*d,size,height,col,false)
              if(size>2.741)reefShape(escarpment,rand,c*(d-3.11)-s*2.347,s*(d-3.11)+c*2.347,size*.417,height*.572,col,false)
            }
          }else if(layer===1){
            const main=fbm(x*.0095+99.,z*.011,5)
            const cirque=1.-abs(fbm(x*.0163+16.,z*.0133+56.,5)-.508)*2
            y=lerp(y,plate*(18.+43*main+31*cirque**4+14.*rock)-7.42,.667)
          }else{
            y*=.523+.668*smooth(.301,.691,cut)
          }
          const color=lawn?tint(0x5aaf45,0xd3d76b,clamp(.866*g+.61*edge-.26)):tint(0x314134,0x998571,.54*edge+.318*rock+.134*wave)
          const idx=b.vertex([x,y,z],[0,1,0],color,lawn?K.hills:K.mountain,.935+weathering*.083,track,g)
          if(i&&j)b.indices.push(idx-rows-2,idx-1,idx,idx-rows-2,idx,idx-rows-1)
        }
      }
      const mesh=b.finish(scene,light.mat,false,true)
      woodland(scene,light,mesh.geometry,layer,sector,along,rows)
      if(escarpment.positions.length)escarpment.finish(scene,light.mat,false,true)
    }
  }
}
