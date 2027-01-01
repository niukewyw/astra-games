import * as THREE from 'three'
import {RoundedBoxGeometry} from 'three/addons/geometries/RoundedBoxGeometry.js'
import {T} from './math'

export type P=[number,number,number]
export type Point=[number,number]
export type Paint=readonly [number,number?,number?,number?]  // sRGB, roughness, metalness, shader mode
export type Station=readonly [number,number,number,number,number] // z, centre x, y, half width, half depth
export const skin:Paint=[0xe5e6db,.32,.27]
export const accent:Paint=[0xff4911,.29,.34,1]
export const titanium:Paint=[0x83878b,.28,.83]
export const carbon:Paint=[0x212733,.56,.4]
export const iron:Paint=[0x404957,.39,.67]
export const recess:Paint=[0x10151d,.79,.15]
export const cyan:Paint=[0x38deff,.2,.4,4]
export const amber:Paint=[0xff4e14,.2,.4,4]
export const white:Paint=[0xe6ffff,.2,.1,4]
export const glass:Paint=[0x082539,.078,.86,3]
export const plateShape:Point[]=[
  [.59,1],[-.59,1],[-.91,.58],[-1,.29],[-1,-.49],[-.78,-.82],[-.39,-1],
  [.39,-1],[.78,-.82],[1,-.49],[1,.29],[.91,.58]
]
export const oval=(n:number):Point[]=>Array.from({length:n},(_,i)=>[Math.cos(T*i/n),Math.sin(T*i/n)])
type Vec=THREE.Vector3
const vec=(p:P)=>new THREE.Vector3(...p)
const up=new THREE.Vector3(0,1,0)
const colors=new Map<number,THREE.Color>()
const boxes=new Map<string,THREE.BufferGeometry>()
function tint(c:number){
  let col=colors.get(c)
  if(!col){col=new THREE.Color(c);colors.set(c,col)}
  return col
}
const normalize=(x:number[],n:number)=>x[n]||0

// One vertex stream per moving subassembly keeps the cost independent of the
// number of plating details. The part builder works in metres in craft space.
export class Model {
  pos:number[]=[];norm:number[]=[];rgb:number[]=[];surface:number[]=[];uv:number[]=[]
  index:number[]=[]
  sign=1
  private matrix=new THREE.Matrix4()
  private nm=new THREE.Matrix3()
  vertex(p:P,n:P,m:Paint,u=0,v=0){
    this.pos.push(p[0]*this.sign,p[1],p[2])
    this.norm.push(n[0]*this.sign,n[1],n[2])
    const c=tint(m[0])
    this.rgb.push(c.r,c.g,c.b)
    this.surface.push(m[1]??.55,m[2]??.19,m[3]??0)
    this.uv.push(u,v)
  }
  tri(a:number,b:number,c:number){
    if(this.sign>0)this.index.push(a,b,c)
    else this.index.push(a,c,b)
  }
  quad(a:P,b:P,c:P,d:P,m:Paint,uv?:[number,number,number,number]){
    const k=this.pos.length/3
    const ab=vec(b).sub(vec(a)),ac=vec(d).sub(vec(a))
    const n=ab.cross(ac).normalize().toArray() as P
    const [x,y,z,w]=uv??[0,0,1,1]
    this.vertex(a,n,m,x,y);this.vertex(b,n,m,z,y);this.vertex(c,n,m,z,w);this.vertex(d,n,m,x,w)
    this.tri(k,k+1,k+2);this.tri(k,k+2,k+3)
  }
  face(a:P,b:P,c:P,m:Paint){
    const k=this.pos.length/3
    const n=vec(b).sub(vec(a)).cross(vec(c).sub(vec(a))).normalize().toArray() as P
    this.vertex(a,n,m);this.vertex(b,n,m);this.vertex(c,n,m)
    this.tri(k,k+1,k+2)
  }
  add(g:THREE.BufferGeometry,m:Paint,at:P=[0,0,0],rot:P|THREE.Quaternion=[0,0,0],scale:P=[1,1,1]){
    const start=this.pos.length/3
    const p=g.getAttribute('position'),n=g.getAttribute('normal'),uv=g.getAttribute('uv')
    const q=rot instanceof THREE.Quaternion?rot:new THREE.Quaternion().setFromEuler(new THREE.Euler(...rot))
    this.matrix.compose(vec(at),q,vec(scale))
    this.nm.getNormalMatrix(this.matrix)
    const v=new THREE.Vector3(),normal=new THREE.Vector3()
    for(let i=0;i<p.count;i++){
      v.fromBufferAttribute(p,i).applyMatrix4(this.matrix)
      normal.fromBufferAttribute(n,i).applyMatrix3(this.nm).normalize()
      this.vertex([v.x,v.y,v.z],[normal.x,normal.y,normal.z],m,uv?uv.getX(i):0,uv?uv.getY(i):0)
    }
    if(g.index){
      const arr=g.index.array
      for(let i=0;i<arr.length;i+=3)this.tri(start+arr[i],start+arr[i+1],start+arr[i+2])
    }else for(let i=0;i<p.count;i+=3)this.tri(start+i,start+i+1,start+i+2)
  }
  box(at:P,dims:P,m:Paint,rot:P=[0,0,0],bevel=0){
    const key=bevel>0?dims.join(',')+'b'+bevel:'unit'
    let g=boxes.get(key)
    if(!g){
      g=bevel>0?new RoundedBoxGeometry(...dims,1,bevel):new THREE.BoxGeometry()
      boxes.set(key,g)
    }
    this.add(g,m,at,rot,bevel>0?[1,1,1]:dims)
  }
  rod(a:P,b:P,r:number,m:Paint,r2=r,n=10,open=false){
    const d=vec(b).sub(vec(a))
    const len=d.length()
    const q=new THREE.Quaternion().setFromUnitVectors(up,d.normalize())
    const key='r'+[n,r2/r,open].join(',')
    let g=boxes.get(key)
    if(!g){g=new THREE.CylinderGeometry(r2/r,1,1,n,1,open);boxes.set(key,g)}
    this.add(g,m,vec(a).lerp(vec(b),.5).toArray() as P,q,[r,len,r])
  }
  hoop(center:P,r:number,tube:number,m:Paint,n=48,scale:P=[1,1,1],rot:P=[0,0,0]){
    const key='t'+[n,tube/r].join(',')
    let g=boxes.get(key)
    if(!g){g=new THREE.TorusGeometry(1,tube/r,8,n);boxes.set(key,g)}
    this.add(g,m,center,rot,[r*scale[0],r*scale[1],r*scale[2]])
  }
  loft(stations:readonly Station[],m:Paint|((j:number,i:number)=>Paint),profile:Point[]=plateShape,caps=true){
    const n=profile.length
    const ring=stations.map(([z,x,y,w,h])=>profile.map(([a,b])=>[x+a*w,y+b*h,z] as P))
    const paint=(j:number,i:number)=>typeof m==='function'?m(j,i):m
    for(let i=1;i<ring.length;i++){
      const a=ring[i-1],b=ring[i]
      for(let j=0;j<n;j++){
        const k=(j+1)%n
        this.quad(a[j],a[k],b[k],b[j],paint(j,i-1))
      }
    }
    if(caps)for(let j=1;j<n-1;j++){
      this.face(ring[0][0],ring[0][j+1],ring[0][j],paint(j,0))
      const b=ring[ring.length-1]
      this.face(b[0],b[j],b[j+1],paint(j,ring.length-2))
    }
  }
  // Convex airfoil/fin, described by a 3D perimeter, with an inset bevel.
  panel(points:P[],thickness:P,paint:Paint,side=iron,bevel=.034){
    const a=points.map(vec),depth=vec(thickness)
    const center=a.reduce((v,p)=>v.add(p),new THREE.Vector3()).divideScalar(a.length)
    const tuple=(v:Vec)=>v.toArray() as P
    const p=a.map(v=>tuple(v.clone().lerp(center,bevel)))
    const b=a.map(v=>tuple(v.clone().addScaledVector(depth,.32)))
    const back=a.map(v=>tuple(v.clone().add(depth)))
    for(let j=0;j<a.length;j++){
      const k=(j+1)%a.length
      this.quad(p[j],b[j],b[k],p[k],paint)
      this.quad(b[j],back[j],back[k],b[k],side)
    }
    for(let i=1;i<a.length-1;i++){
      this.face(p[0],p[i],p[i+1],paint)
      this.face(back[0],back[i+1],back[i],side)
    }
  }
  geometry(){
    const geo=new THREE.BufferGeometry()
    for(const [name,arr,n] of [['position',this.pos,3],['normal',this.norm,3],['aColor',this.rgb,3],['aSurface',this.surface,3],['uv',this.uv,2]] as const)
      geo.setAttribute(name,new THREE.Float32BufferAttribute(arr,n))
    geo.setIndex(this.index)
    geo.computeBoundingSphere()
    return geo
  }
  mesh(material:THREE.Material){
    return new THREE.Mesh(this.geometry(),material)
  }
}
