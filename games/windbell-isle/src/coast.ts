import * as T from 'three'
import {abs,clamp,lerp,min,max,floor,ceil,TAU,cos,sin,fbm,rng,noise,tint,tone,smooth,P} from './lib'
import {Brush,K} from './brush'
import {City,fullHeight,radius,headland} from './island'
import type {Light} from './light'

// Topmost point of exactly the same triangles as the displayed limestone.
// The 12.5 cm samples cover all swimmable water, also under the bridge.
// A height field works for bare rock. Arches and piers use separate volumes
// because they have navigable cavities.
const SCALE=8
const NX=192*SCALE+1,NZ=244*SCALE+1
export class Tidelands{
  static readonly interval=1/SCALE
  grid=new Float32Array(NX*NZ).fill(-8)
  read(x:number,z:number){
    const u=(x+96)*SCALE,v=(z+96)*SCALE
    const i=floor(u),j=floor(v)
    if(i<0||j<0||i>=NX-1||j>=NZ-1)return -8
    const h=this.grid,k=i+j*NX
    return lerp(lerp(h[k],h[k+1],u-i),lerp(h[k+NX],h[k+NX+1],u-i),v-j)
  }
  add(b:Brush){
    raster(this.grid,b.positions,b.indices,NX,NZ,SCALE,96,96)
  }
}
// Use identical barycentric sampling on the larger visual shoreline. This
// field also covers unplayable capes where foam is visible from the spires.
function raster(h:Float32Array,p:ArrayLike<number>,idx:ArrayLike<number>,width:number,height:number,scale:number,west:number,north:number){
    for(let i=0;i<idx.length;i+=3){
      const a=idx[i]*3,b=idx[i+1]*3,c=idx[i+2]*3
      const x=(p[a]+west)*scale,z=(p[a+2]+north)*scale
      const u=(p[b]-p[a])*scale,v=(p[b+2]-p[a+2])*scale
      const r=(p[c]-p[a])*scale,s=(p[c+2]-p[a+2])*scale
      const det=u*s-r*v
      if(abs(det)<.000001)continue
      const x0=max(0,ceil(x+min(0,u,r))),x1=min(width-1,floor(x+max(0,u,r)))
      const z0=max(0,ceil(z+min(0,v,s))),z1=min(height-1,floor(z+max(0,v,s)))
      const y=p[a+1],dy=p[b+1]-y,ey=p[c+1]-y
      for(let j=z0;j<=z1;j++)for(let k=x0;k<=x1;k++){
        const m=((k-x)*s-(j-z)*r)/det,n=((j-z)*u-(k-x)*v)/det
        if(m>=-.000001&&n>=-.000001&&m+n<=1.000001){
          const l=k+j*width
          h[l]=max(h[l],y+m*dy+n*ey)
        }
      }
    }
}

export function soundings(scene:T.Scene){
  // RG gives the local height and distance to the closest dry triangle.
  // A distance field lets us taper shoals even at a vertical cliff.
  const n=2048
  const h=new Float32Array(n*n).fill(-8)
  const surfaces=new Set(['Windbell Isle','Limestone benches','Headland','Reefs','Outer headlands','Shore rock'])
  scene.traverse(m=>{
    if(!(m instanceof T.Mesh)||!surfaces.has(m.name))return
    const g=m.geometry as T.BufferGeometry
    const p=g.getAttribute('position').array
    if(g.index)raster(h,p,g.index.array,n,n,4,255.875,255.875)
  })
  const mask=new Uint8Array(n*n*2),d=new Uint16Array(n*n)
  for(let k=0;k<h.length;k++){
    mask[2*k]=Math.round(255*clamp((h[k]+8)/32))
    d[k]=h[k]>-.137?0:192
  }
  for(let k=n+1;k<d.length-1;k++){
    if(!d[k])continue
    d[k]=min(d[k],3+d[k-n],3+d[k-1],4+d[k-n-1],4+d[k-n+1])
  }
  for(let k=d.length-n-2;k>=1;k--){
    if(d[k])d[k]=min(d[k],3+d[k+n],3+d[k+1],4+d[k+n+1],4+d[k+n-1])
    mask[k*2+1]=192-d[k]
  }
  const map=new T.DataTexture(mask,n,n,T.RGFormat)
  map.minFilter=map.magFilter=T.LinearFilter
  map.needsUpdate=true
  return map
}
export function reef(b:Brush,rand:()=>number,x:number,z:number,r:number,h:number,col:number,coastal=true){
  const n=r>8?51:r>4?32:r>2?22:13,rows=r>8?21:r>4?13:r>2?9:6
  const seed=rand()*129,tilt=(rand()-.5)*.434
  const yaw=.561+2.26*noise(x*.071,z*.087)+.431*(rand()-.5)
  const c=cos(yaw),s=sin(yaw)
  const width=.614+rand()*.357
  const taper=.419+rand()*.424
  const sides=.61+rand()*.273
  const signed=(v:number)=>Math.sign(v)*Math.pow(abs(v),sides)
  const off=b.positions.length/3
  const exposed=Math.hypot(x,z)<184
  const broad=rand()*.231
  for(let j=0;j<=rows;j++){
    // The buried base flares outward. The upper cap breaks along inclined
    // bedding planes, leaving steps, cracks and undercut dark wet seams.
    const t=j/rows,a=(1.-t)*1.571
    const e=t<.1?-.28+.7*t:Math.pow(max(0,cos(a)),taper)
    const w=j===rows?.001:Math.pow(max(0,sin(a)),.636+broad)
    for(let i=0;i<n;i++){
      const theta=TAU*i/n
      const u=signed(cos(theta)),v=signed(sin(theta))
      const noise0=fbm(seed+u*1.278+t*.44,v*1.89+e*.19,4)-.482
      const seam=.5+.5*sin(t*16.5+.731*u+.41*v+seed)
      const rough=1.+.497*noise0-.083*seam**4
      const dx=w*r*u*rough,dz=w*r*v*rough*width
      const px=x+dx*c-dz*s+t*h*tilt,pz=z+dz*c+dx*s
      const bed=fbm(px*.337,pz*.391,4)-.526
      const crack=abs(noise(.097*px+pz*.662,px*.29-pz*.155)-.486)
      const cut=(.328*bed-.153*(1.-smooth(.0,.093,crack)))*min(1,6.12/r)
      const yy=e*h-.264+(tilt+.036)*dz+.121*dx+cut*r-(1-t)**8*r*.711
      const step=.149+h*.099
      const plane=yy/step
      const flats=.082*step*sin(plane*TAU)
      let height=yy-flats
      if(coastal&&exposed&&pz<68){
        const limit=fullHeight(px,pz)-.153
        const edge=smooth(.939,1.026,radius(px,pz))
        height=lerp(min(height,limit),height,edge)
      }
      if(j===0)height=min(-2.37,height)
      const paint=tone(col,.854+.163*(bed+.5)+.144*seam)
      const i0=b.vertex([px,height,pz],[u*w,e,v*w],paint,K.cliff,.728+.262*t+.081*bed,i/n,t)
      if(j){
        const i1=i+1===n?off+j*n:i0+1
        b.indices.push(i0-n,i0,i1,i1,i1-n,i0-n)
      }
    }
  }
}

export function coast(scene:T.Scene,l:Light,city:City){
  const rand=rng(71219)
  const field=new Tidelands()
  city.rock=field
  function install(b:Brush,shade=true){
    field.add(b)
    b.finish(scene,l.mat,shade,true)
  }
  for(let k=0;k<8;k++){
    const rocks=new Brush('Limestone benches')
    for(let i=0;i<29;i++){
      const t=(k+rand())*TAU/8,c=cos(t),s=sin(t)
      const q=1/Math.pow(abs(c)**3+abs(s)**3,1/3)
      const x=c*59*q*(.956+.122*rand()),fringe=rand(),south=-15+s*49*q*(.969+.133*fringe)
      const z=lerp(south,headland(x)+fringe*3.012-1.121,smooth(18.,28.,south))
      if((abs(x)<9.4&&z>0)||(x>40&&z>-17.7&&z<25))continue
      const size=1.141+rand()**1.44*5.28
      const color=tint(0x75695e,0x879299,.277+.619*noise(x*.084,z*.19))
      const h=size*(.41+.384*rand())
      reef(rocks,rand,x,z,size,h,color)
      for(let j=0;j<3;j++){
        const d=rand()*size*1.016
        reef(rocks,rand,x+c*d+rand()*2,z+s*d+rand()*2,(.16+rand()*.296)*size,.22+h*(.112+rand()*.506),tone(color,.867+rand()*.188))
      }
    }
    install(rocks)
  }
  const bluff=new Brush('Headland')
  for(let i=0;i<53;i++){
    const x=rand()*94-56
    if(abs(x)<9)continue
    const z=76.39+rand()*4.561
    const size=1.41+rand()*4.1
    reef(bluff,rand,x,z,size,size*(.5+rand()*.531),0x7a776f,false)
  }
  install(bluff)
  for(let k=0;k<8;k++){
    const far=new Brush('Reefs')
    for(let i=0;i<9;i++){
      const t=(k+rand())*TAU/8,d=104+rand()*142,x=cos(t)*d,z=sin(t)*d
      if(z>54&&abs(x)<68)continue
      const h=1.521+rand()**2*11.372,r=4.9+rand()*13
      reef(far,rand,x,z,r,h,0x687b73,false)
      for(let j=0;j<5;j++){
        const a=j*TAU/5
        reef(far,rand,x+sin(a)*r*.77,z+cos(a)*r*.78,r*(.24+.374*rand()),h*rand()*.576,0x667372,false)
      }
    }
    if(far.positions.length)install(far,false)
  }
}
