import * as THREE from 'three'
import {curve,profile} from './course'
import {clamp,mix,noise,fbm,random,T,smooth} from './math'
import {SIZE,LENGTH,OFFSET,sun,glsl,Uniforms} from './scene'
import type {Boundaries} from './race'

// One common elevation atlas provides shoreline foam, light visibility and collisions.
// R = highest solid point, G = height of the projected shadow, B = distance to shore.
export class LandField implements Boundaries {
  readonly width:number
  readonly height:number
  readonly scale:number
  readonly cells:Uint8Array
  constructor(small:boolean){
    this.scale=small?.5:1
    this.width=SIZE*this.scale;this.height=LENGTH*this.scale
    this.cells=new Uint8Array(this.width*this.height*4)
  }
  raster(p:number[],index:number[]){
    const {width:w,height:h,scale:k,cells}=this
    for(let i=0;i<index.length;i+=3){
      const a=index[i]*3,b=index[i+1]*3,c=index[i+2]*3
      const ax=(p[a]+512)*k-.5,ay=(-p[a+2]+OFFSET)*k-.5,
        bx=(p[b]+512)*k-.5,by=(-p[b+2]+OFFSET)*k-.5,
        cx=(p[c]+512)*k-.5,cy=(-p[c+2]+OFFSET)*k-.5
      const minX=Math.max(0,Math.ceil(Math.min(ax,bx,cx))),maxX=Math.min(w-1,Math.floor(Math.max(ax,bx,cx))),
        minY=Math.max(0,Math.ceil(Math.min(ay,by,cy))),maxY=Math.min(h-1,Math.floor(Math.max(ay,by,cy)))
      if(minX>maxX||minY>maxY)continue
      const dx=bx-ax,dy=by-ay,ex=cx-ax,ey=cy-ay
      const inv=1/(dx*ey-ex*dy)
      if(!isFinite(inv))continue
      const h0=p[a+1],dh=p[b+1]-h0,eh=p[c+1]-h0
      for(let y=minY;y<=maxY;y++){
        const off=(y*w+minX)*4
        let u=((minX-ax)*ey-(y-ay)*ex)*inv,v=((y-ay)*dx-(minX-ax)*dy)*inv
        for(let x=minX,t=off;x<=maxX;x++,t+=4,u+=ey*inv,v-=dy*inv){
          if(u>=-.001&&v>=-.001&&u+v<=1.001){
            const z=Math.min(255,Math.round((h0+u*dh+v*eh+8)*(255/280)))
            if(z>cells[t])cells[t]=z
          }
        }
      }
    }
  }
  // Register stationary supports before the shoreline-distance and lighting passes.
  foundation(x:number,s:number,r:number,h:number){
    const k=this.scale,w=this.width
    for(let y=Math.floor((s+OFFSET-r)*k);y<Math.ceil((s+OFFSET+r)*k);y++){
      if(y<0||y>=this.height)continue
      for(let col=Math.floor((x+SIZE*.5-r)*k);col<Math.ceil((x+SIZE*.5+r)*k);col++){
        if(col<0||col>=w)continue
        const dx=(col+.5)/k-SIZE*.5-x,dz=(y+.5)/k-OFFSET-s
        if(dx*dx+dz*dz>r*r)continue
        const idx=(y*w+col)*4
        this.cells[idx]=Math.max(this.cells[idx],Math.min(255,Math.round((h+8)*255/280)))
      }
    }
  }
  shadeTree(x:number,s:number,h:number,width:number){
    const size=this.width,scale=this.scale
    const u=(x+512)*scale,v=(s+OFFSET)*scale
    const reach=h*2.32*scale,r=width*.467*scale
    const cells=this.cells
    for(let j=Math.floor(-reach-r);j<r;j++)for(let i=Math.floor(-r-reach*.15);i<r;i++){
      const d=Math.max(0,-j)/reach
      const root=(i*i+j*j)/(r*r*.56)
      const c=(i-.142*j)/(r*(1.11-.647*d))
      const shadow=Math.max((1-root)*.846,(1-c*c)*.62*(1-d*d)*(j<0?1:0))
      if(shadow<=0)continue
      const k=(Math.floor(u+i)+size*Math.floor(v+j))*4+3
      cells[k]=Math.max(cells[k],Math.min(254,shadow*255))
    }
  }
  bake(){
    const {cells:c,width:w,height:h,scale:k}=this
    const dx=sun.x/-sun.z
    const dy=.19*255/(280*k)
    const scan=new Float32Array(w)
    for(let y=h-1;y>=0;y--){
      for(let x=0;x<w;x++){
        const i=(y*w+x)*4
        const z=mix(scan[x],scan[Math.min(w-1,x+1)],dx)-dy
        scan[x]=Math.max(z,c[i])
        c[i+1]=Math.max(0,Math.min(255,Math.round(z)))
        c[i+2]=c[i]>=8?0:255
        c[i+3]=255-c[i+3]
      }
    }
    const fy=w*4, d=8/k,di=Math.round(d*1.414)
    for(let y=1;y<h;y++){
      for(let x=1,i=y*fy+6;x<w-1;x++,i+=4){
        if(c[i]>0)c[i]=Math.min(255,c[i-4]+d,c[i-fy]+d,c[i-fy-4]+di,c[i-fy+4]+di)
      }
    }
    for(let y=h-2;y>=0;y--){
      for(let x=w-2,i=y*fy+fy-6;x>=1;x--,i-=4){
        if(c[i]>0)c[i]=Math.min(c[i],c[i+4]+d,c[i+fy]+d,c[i+fy-4]+di,c[i+fy+4]+di)
      }
    }
    const tex=new THREE.DataTexture(c as any,w,h)
    tex.minFilter=tex.magFilter=THREE.LinearFilter
    tex.needsUpdate=true
    return tex
  }
  at(x:number,s:number,ch=0){
    const i=(Math.floor((s+OFFSET)*this.scale)*this.width+Math.floor((x+512)*this.scale))*4
    return this.cells[i+ch]*(280/255)-8
  }
  edge(s:number,sign:number,alt:number){
    const origin=curve(s), max=origin+sign*300
    // Look a few metres ahead too. A wing must not slide through a narrow protrusion.
    for(let i=10;i<300;i+=1/this.scale){
      const x=origin+sign*i
      if(this.at(x,s)>alt-1.8 || this.at(x,s+2.1)>alt-1.8 || this.at(x,s+4.2)>alt-1.8)return x
    }
    return max
  }
}

// Uniform cubic B-spline evaluator for the continuous shoreline. Adjacent
// terrain strips share their two control rows outside the rendered interval.
const smoothWeights=Array.from({length:5},(_,rate)=>Array.from({length:rate+1},(_,i)=>{
  const u=i/Math.max(1,rate),v=1-u
  return [v*v*v/6,(4-6*u*u+3*u*u*u)/6,(4-6*v*v+3*v*v*v)/6,u*u*u/6]
}))
class Batch {
  positions:number[]=[]
  indices:number[]=[]
  aux:number[]=[]
  v(x:number,y:number,z:number,ao:number,soil:number){
    // Break up the skyline with a low, open eastern shelf and two long straits.
    const s=-z
    if(y>0){
      const bay=(1-smooth(590,1010,s))*smooth(-20,84,x)
      const opening=smooth(3840,4180,s)*(1-smooth(4490,4830,s))
      const last=smooth(5820,6150,s)
      const notch=1-smooth(0,116,Math.abs(x-(-z+22)*.142))
      const ridge=smooth(380,670,Math.abs(x))
      y*=1-.78*bay
      y*=1-.61*opening
      y*=1-.77*last
      y*=1-.81*notch*(1-smooth(670,1310,s))
      y*=1-.34*ridge
      const ragged=.028*(noise(x*.021,s*.008)-.48)+.023*(noise(x*.065,s*.034)-.5)
      const maxH=5+(s+50)*(.038+ragged+.071*smooth(.17,.54,x/(Math.max(10,s)+30))+.21*noise(s*.006,x*.004)*smooth(.53,.92,x/(Math.max(10,s)+30)))
      const onRoute=smooth(-48,42,x)*(1-smooth(1460,2220,s))*smooth(140,420,s)
      if(s>0&&y>maxH)y=mix(y,maxH+(y-maxH)*.083,onRoute)
      const facing=(1-smooth(.041,.138,Math.abs(x/(Math.max(10,s)+30)-.138)))*smooth(600,1460,s)
      y*=1-.51*facing
    }
    this.positions.push(x,y,z)
    this.aux.push(ao,soil)
  }
  quad(i:number,j:number,k:number,l:number,flip=false){
    if(flip)this.indices.push(i,k,j,j,k,l)
    else this.indices.push(i,j,k,j,l,k)
  }
  constructor(private lite=false){}
  fabric(source:Batch,w:number,h:number,closed:boolean,flip:boolean,quality=2){
    const rate=this.lite?1:quality,points=source.positions,extras=source.aux
    const first=this.positions.length/3
    const cols=rate*(closed?w:w-1)+(closed?0:1)
    const nr=rate*(closed?h-1:h-3)+1
    const x0=closed?0:1
    const weights=smoothWeights[rate]
    const pitch=w*5
    const row=new Float64Array(pitch)
    for(let i=0;i<nr;i++){
      const t=i/rate,base=Math.floor(t)+x0,u=weights[i%rate]
      row.fill(0)
      for(let k=0;k<4;k++){
        if(!u[k])continue
        let j=Math.max(0,Math.min(h-1,base+k-1))*w
        for(let a=0;a<pitch;a+=5,j++){
          row[a]+=points[j*3]*u[k];row[a+1]+=points[j*3+1]*u[k];row[a+2]+=points[j*3+2]*u[k]
          row[a+3]+=extras[j*2]*u[k];row[a+4]+=extras[j*2+1]*u[k]
        }
      }
      for(let j=0;j<cols;j++){
        const shift=Math.floor(j/rate)-1,m=weights[j%rate]
        let x=0,y=0,z=0,ao=0,soil=0
        for(let f=0;f<4;f++){
          const a=5*(closed?(shift+f+w)%w:Math.max(0,Math.min(w-1,shift+f)))
          x+=row[a]*m[f];y+=row[a+1]*m[f];z+=row[a+2]*m[f];ao+=row[a+3]*m[f];soil+=row[a+4]*m[f]
        }
        // Finer erosion than the control cage, with occasional horizontal ledges.
        const hh=Math.min(1,Math.max(.17,(y+1)*.085))
        const r=noise(x*.203-y*.069,z*.142+y*.354)-.5
        const cracks=noise(x*.457+y*.043,z*.586)-.5
        const bed=noise(x*.028+y*.926,z*.037+y*.243)-.5
        const top=hh*(.59*bed+.643*r+.424*cracks)
        const edge=closed?Math.min(1,Math.max(.23,(h-4)*.093)):1
        this.positions.push(x+top*edge,y+(.838*r+.44*cracks)*hh*edge,z+(.433*bed-.664*cracks)*hh*edge)
        this.aux.push(ao*(1+top*.117),soil)
        const a=first+i*cols+j
        if(i>0&&j>0)this.quad(a-cols-1,a-cols,a-1,a,flip)
      }
      if(i>0&&closed){
        const a=first+i*cols
        this.quad(a-1,a-cols,a+cols-1,a,flip)
      }
    }
    if(closed){
      const last=first+(nr-1)*cols
      const center=this.positions.length/3
      let x=0,y=0,z=0
      for(let j=0;j<cols;j++){
        x+=this.positions[(last+j)*3];y+=this.positions[(last+j)*3+1];z+=this.positions[(last+j)*3+2]
        this.indices.push(center,last+(j+1)%cols,last+j)
      }
      this.positions.push(x/cols,y/cols,z/cols);this.aux.push(1,.876)
    }
  }
  mesh(mat:THREE.Material,field:LandField){
    field.raster(this.positions,this.indices)
    const geo=new THREE.BufferGeometry()
    geo.setAttribute('position',new THREE.Float32BufferAttribute(this.positions,3))
    geo.setAttribute('aAux',new THREE.Float32BufferAttribute(this.aux,2))
    geo.setIndex(this.indices)
    geo.computeVertexNormals()
    geo.computeBoundingSphere()
    const mesh=new THREE.Mesh(geo,mat)
    mesh.name='Shoreline'
    return mesh
  }
}
const terrainFrag=glsl+/*glsl*/`
  uniform sampler2D uRock;
  uniform sampler2D uNormal;
  varying vec3 vPos;
  varying vec3 vN;
  varying vec2 vAux;
  void main(){
    vec3 p=vPos;
    if(p.y<-.7)discard;
    vec3 n=normalize(vN);
    if(!gl_FrontFacing)n=-n;
    vec3 w=pow(abs(n),vec3(4.0));
    w/=max(.0001,w.x+w.y+w.z);
    vec3 o=p*vec3(.053,.064,.053);
    o.y+=.063*o.x+.104*o.z;
    vec3 albedo=texture2D(uRock,o.zy).rgb*w.x+texture2D(uRock,o.xz).rgb*w.y+texture2D(uRock,o.xy).rgb*w.z;
    float grain=texture2D(uNoise,p.xz*.014+p.y*.003).a;
    float coarse=texture2D(uNoise,p.zx*.003+p.y*.006).r;
    float lum=dot(albedo,vec3(.25,.62,.13));
    vec2 d1=texture2D(uNormal,o.zy).xy*2.-1.;
    vec2 d2=texture2D(uNormal,o.xz).xy*2.-1.;
    vec2 d3=texture2D(uNormal,o.xy).xy*2.-1.;
    vec3 grad=vec3(0,d1.y,d1.x)*w.x+vec3(d2.x,0,d2.y)*w.y+vec3(d3,0)*w.z;
    float wet=1.-smoothstep(.8,3.7+grain*2.6,p.y);
    float grass=smoothstep(.52,.82,n.y+grain*.66+lum*.39+coarse*.46-.68)*vAux.y*(1.-wet);
    vec3 v=normalize(cameraPosition-p);
    float edge=pow5(1.-sat(dot(n,v)));
    vec3 nn=normalize(n+grad*(.96-grass*.52));
    vec3 c=mix(vec3(lum)*vec3(.83,.90,.96),albedo,.49);
    c=c*c*vec3(.83,.83,.88)*(.51+.74*coarse);
    c=mix(c,c*vec3(1.25,.84,.61),.55*smoothstep(.4,.63,grain));
    vec3 cover=mix(vec3(.058,.064,.017),vec3(.287,.205,.054),grain);
    c=mix(c,cover*(lum+.63)*(.37+1.12*coarse),grass*.93);
    c*=1.-wet*.66;
    float shadeTree=texture2D(uLand,fieldUV(p)).a;
    float shadow=sunLight(p+uSun*1.75+n*.6)*shadeTree;
    float ao=clamp(vAux.x*(.59+.92*lum),.23,1.15);
    float nol=max(dot(nn,uSun),0.);
    float ambient=.36+.66*sat(.53+.47*n.y);
    vec3 sky=vec3(.30,.443,.623)*ambient*ao;
    sky+=vec3(.028,.056,.083)*(1.-abs(nn.y));
    vec3 lit=c*(sky*(.368+.632*shadeTree)+vec3(3.16,1.99,1.016)*shadow*nol);
    float shine=pow(max(0.,dot(nn,normalize(v+uSun))),mix(13.,67.,wet));
    lit+=vec3(1.,.74,.52)*shine*shadow*(.044+.55*wet);
    lit+=vec3(.11,.19,.263)*edge*(.10+.4*wet)*ao;
    float crest=texture2D(uNoise,p.xz*.438+p.y*.174).b;
    float foam=1.-smoothstep(-.124,.484,p.y-.139*sin(uTime*2.+p.z*1.389)+.483*(grain-.5)-.566*(crest-.419));
    lit=mix(lit,vec3(.43,.61,.64)*(.51+.51*shadow),foam*.89);
    gl_FragColor=vec4(atmosphere(lit,p),1.);
  }
`
function geologyMat(common:Uniforms){
  return new THREE.ShaderMaterial({side:THREE.DoubleSide,uniforms:common,
    vertexShader:/*glsl*/`
      attribute vec2 aAux;
      varying vec3 vPos;
      varying vec3 vN;
      varying vec2 vAux;
      void main(){
        vPos=position;vN=normal;vAux=aAux;
        gl_Position=projectionMatrix*viewMatrix*vec4(position,1.);
      }
    `,fragmentShader:terrainFrag})
}

const rows=39
function ridge(batch:Batch,sign:number,s0:number){
  const control=new Batch()
  for(let i=-1;i<=81;i++){
    const s=s0+i*3
    const {radius,peak}=profile(s,sign)
    const axis=curve(s)
    const key=sign*135
    const teeth=fbm(s*.017,key)
    const h=peak*(.61+.73*teeth)
    const lean=12+28*noise(s*.008,78+key)
    const warp=(noise(s*.0055,key)-.5)*30
    for(let j=0;j<rows;j++){
      const t=clamp((j-2)/23)
      const top=clamp((j-25)/13)
      const f=fbm(s*.025+key,t*4.93+top*6.22)
      const r=fbm(s*.091-key,t*10+top*17,4)
      const stratum=Math.sin(t*31+s*.031+warp*.062+f*2.81)*1.7
      const recede=(j===0?-13:j===1?-4:0)+lean*t+Math.sin(t*2.7)*5
      const dx=(f-.5)*20+(r-.5)*6.4+stratum+warp*.44
      const x=axis+sign*(radius+recede+dx+top*top*381+top*23)
      const y=j===0?-11:j===1?-1.2:j===2?.65:
        h*(t*(.63+f*.72)+(r-.5)*.061+top*(f*2.5-.65))+(r-.4)*1.7
      const z=-s+(r-.5)*3.35+3.7*(f-.5)
      control.v(x,y,z,.49+.62*f+.12*noise(s*.04,t*9)+.25*top,.53+teeth*.52)
    }
  }
  batch.fabric(control,rows,83,false,sign<0,3)
}

function crag(batch:Batch,x:number,s:number,radius:number,depth:number,h:number,seed:number,sharp=false){
  const rng=random(seed)
  const count=h>70?24:h>26?18:h>8?12:8
  const levels=h>70?22:h>26?16:h>8?10:5
  const control=new Batch()
  const twist=rng()*T,leanX=(rng()-.5)*radius*.93,leanZ=(rng()-.5)*depth*.9
  const cap=sharp?.18+rng()*.28:rng()*.46+.38
  const shade=seed%53
  const phase=rng()*T
  for(let j=0;j<=levels;j++){
    const t=clamp((j-1)/(levels-2))
    for(let k=0;k<count;k++){
      const a=T*k/count+twist
      const co=Math.cos(a),si=Math.sin(a)
      const f=fbm(2*co+t*2+shade,2*si+t*5,4)
      const f2=noise(2*co+shade,2*si)
      const taper=1.-(1.-cap)*Math.pow(t,sharp?1.:1.64)
      const ledge=Math.sin(t*26.1+phase+co*.98)*.067
      const rough=(f-.5)*.54+(f2-.5)*.39
      const r=j===levels?.017:taper*(1.+rough+ledge+(j===0?.28:0))
      const xx=x+radius*co*r+leanX*t
      const zz=-s+depth*si*r+leanZ*t
      const yy=j===0?-Math.max(3,h*.09):j===levels?h*.985:
        h*(t+(f-.5)*.095+(f2-.55)*.11*t+(co+si)*.055*t)+.24
      control.v(xx,yy,zz,.46+f*.81,f2*.38+.55)
    }
  }
  batch.fabric(control,count,levels+1,true,true,h<19&&radius<14?2:radius>57?2:3)
}
export function buildTerrain(scene:THREE.Scene,common:Uniforms,small:boolean){
  const field=new LandField(small)
  const mat=geologyMat(common)
  const rng=random(92833)
  const extra=[
    // Hero formations seen from the launch, inlet gates, and the last stretch
    [-44,46,12,12,21],[-49,78,18,19,49],[64,102,15,19,22],[72,123,17,21,41],
    [-79,170,31,23,92],[97,211,29,21,92],[131,260,41,52,141],
    [-105,362,45,53,134],[-139,438,38,31,212],[169,508,41,52,99],
    [206,610,48,41,201],[220,678,43,41,160],
    [59,1600,23,37,97],[113,1740,33,28,83],[-100,1780,19,25,66],
    [-36,4240,34,41,87],[-93,4285,30,26,135],[207,4370,48,25,141],
    [-173,4580,47,59,239],[109,4660,43,46,112],
    [-125,6108,48,46,106],[197,6137,31,46,125],[-210,6380,48,81,188],
    [135,6481,32,53,69]
  ]
  let next=0
  for(let s0=-360;s0<6900;s0+=240){
    const b=new Batch(small)
    for(const k of [-1,1]){
      ridge(b,k,s0)
      for(let j=0;j<12;j++){
        const s=s0+rng()*240
        const {radius:r,peak}=profile(s,k)
        const big=j<4
        const radius=big?10+rng()*34:3+rng()*14
        const x=curve(s)+k*(r+radius*(big?.68:.35)-rng()*9+5)
        const h=big?peak*(.42+rng()*.85):radius*(.34+rng()*1.6)
        crag(b,x,s,radius,.73*radius+rng()*radius,h,++next,big&&rng()<.55)
      }
      for(let j=0;j<31;j++){
        const s=s0+rng()*240
        const r=profile(s,k).radius
        const radius=1.5+Math.pow(rng(),1.4)*8.2
        const x=curve(s)+k*(r-17+rng()*22+radius*.55)
        crag(b,x,s,radius,radius*(.68+rng()*.45),radius*(rng()*.9+.28),++next)
      }
      for(let j=0;j<3;j++){
        const s=s0+rng()*240
        crag(b,k*(306+rng()*290),s,75+rng()*129,60+rng()*80,131+rng()*272,++next,true)
      }
    }
    for(const [x,s,r,d,h] of extra){
      if(s<s0||s>=s0+240)continue
      crag(b,x,s,r,d,h,++next,true)
      for(let j=0;j<7;j++){
        const a=rng()*T,rad=r*(.06+rng()*.32)
        crag(b,x+Math.cos(a)*r,s+Math.sin(a)*d,rad,rad*1.34,rad*(.5+rng()*1.45),++next)
      }
    }
    scene.add(b.mesh(mat,field))
  }
  return field
}
