import * as THREE from 'three'
import {V,vec,arr,P,Pair,TAU,color,clamp,lerp,min,max,sin,cos} from './lib'
export const enum K{
  plain, plaster, stone, wood, shingle, metal, window, cloth, glow, cliff, bark, leaves, grass, path, flower, face, hair, costume, water, crystal, gold, flag, foliage, sparkle, portrait, ink, eye, leather, mountain, tress, lantern, petal, wicker, rope, jacket, sail, interior, mouth, mainsail, membrane, feather, enamel, cabochon, silk, ashlar, hills, forest, mill, rose, produce, canvas, opal, gilt, inlay
}
const spheres=new Map<number,THREE.BufferGeometry>()
export type Ring=[number,number,number,number?,number?] // y, rx, rz, [x, z]
const ident=new THREE.Matrix4()
const a=V(),b=V(),v=V(),n=V()
const white:P=[1,1,1]
export class Brush{
  positions:number[]=[]
  normals:number[]=[]
  private colors:number[]=[]
  private iris:number[]=[]
  eye(k:number,x:number,y:number,v:number){this.iris.push(k,x,y,v)}
  extra:number[]=[]
  uvs:number[]=[]
  indices:number[]=[]
  details:number[][]=[[],[]]
  rank=0
  matrix=ident
  constructor(public label='Object'){}
  detail(rank:1|2,draw:()=>void){
    const old=this.indices,level=this.rank
    this.rank=max(this.rank,rank)
    this.indices=this.details[this.rank-1]
    draw()
    this.indices=old;this.rank=level
  }
  push(x:number,y:number,z:number,yaw:number,scale:number,draw:()=>void){
    const old=this.matrix
    this.matrix=new THREE.Matrix4().makeRotationY(yaw).scale(V(scale,scale,scale)).setPosition(x,y,z).premultiply(old)
    draw()
    this.matrix=old
  }
  local(origin:P,rot:P,scale:P,draw:()=>void){
    const old=this.matrix
    this.matrix=new THREE.Matrix4().makeRotationFromEuler(new THREE.Euler(...rot)).scale(vec(scale)).setPosition(...origin).premultiply(old)
    draw()
    this.matrix=old
  }
  transform(p:P):P{return arr(vec(p).applyMatrix4(this.matrix))}
  vertex(p:P,normal:P,c:number,k=K.plain,ao=1,u=0,v=0,wind=0){
    a.set(...p);b.set(...normal)
    if(this.matrix!==ident){a.applyMatrix4(this.matrix);b.transformDirection(this.matrix)}
    this.positions.push(a.x,a.y,a.z);this.normals.push(b.x,b.y,b.z)
    this.colors.push(c)
    this.extra.push(k,ao,wind)
    this.uvs.push(u,v)
    return this.positions.length/3-1
  }
  face(p:P,q:P,r:P,c:number,k=K.plain,ao=1){
    const i=this.positions.length/3
    const norm=arr(v.subVectors(vec(q),vec(p)).cross(n.subVectors(vec(r),vec(p))).normalize())
    this.vertex(p,norm,c,k,ao);this.vertex(q,norm,c,k,ao,1,0);this.vertex(r,norm,c,k,ao,0,1)
    this.indices.push(i,i+1,i+2)
  }
  quad(p:P,q:P,r:P,s:P,c:number,k=K.plain,ao=1,uv:[number,number,number,number]=[0,0,1,1],wind=0){
    const i=this.positions.length/3
    const norm=arr(v.set(q[0]-p[0],q[1]-p[1],q[2]-p[2]).cross(n.set(s[0]-p[0],s[1]-p[1],s[2]-p[2])).normalize())
    const [x,y,z,w]=uv
    this.vertex(p,norm,c,k,ao,x,y,wind);this.vertex(q,norm,c,k,ao,z,y,wind)
    this.vertex(r,norm,c,k,ao,z,w,wind);this.vertex(s,norm,c,k,ao,x,w,wind)
    this.indices.push(i,i+1,i+2,i,i+2,i+3)
  }
  // 24 shared tangent vertices. The 12 edge bands interpolate the two face
  // normals into a fillet. Three tangent points finish each trihedral corner.
  // A dressed edge catches sunlight even when it projects to a single pixel.
  dressed(p:P,d:P,c:number,k:K,rad:number,ao=1){
    const table:number[][]=[[],[],[]]
    const sign=(v:number,i:number)=>v&(1<<i)?1:-1
    for(let axis=0;axis<3;axis++){
      const i=(axis+2)%3,j=(axis+1)%3
      const a=1<<axis,u=1<<i,v=1<<j
      const row=table[axis]
      for(let cell=0;cell<8;cell++){
        const point:P=[0,0,0],normal:P=[0,0,0]
        normal[axis]=sign(cell,axis)
        for(let h=0;h<3;h++)point[h]=p[h]+sign(cell,h)*(d[h]*.5-(h===axis?0:rad))
        const hor=axis===0?2:0,ver=axis===1?2:1
        const x=point[hor]-p[hor]+d[hor]*.5,y=point[ver]-p[ver]+d[ver]*.5
        row[cell]=this.vertex(point,normal,c,k,ao*(normal[1]<0?.918:1),x,y)
      }
      this.indices.push(row[0],row[u],row[u|v],row[0],row[u|v],row[v],
        row[a],row[a|v],row[a|u|v],row[a],row[a|u|v],row[a|u])
    }
    for(let axis=0;axis<3;axis++){
      const b=(axis+1)%3,c=(axis+2)%3
      for(let corner=0;corner<8;corner++){
        if(corner&(1<<axis))continue
        const other=corner|(1<<axis)
        const [s,t]=sign(corner,b)*sign(corner,c)>0?[b,c]:[c,b]
        this.indices.push(table[s][corner],table[t][corner],table[t][other],table[t][other],table[s][other],table[s][corner])
      }
    }
    for(let corner=0;corner<8;corner++){
      const flip=sign(corner,0)*sign(corner,1)*sign(corner,2)<0
      this.indices.push(table[0][corner],table[flip?2:1][corner],table[flip?1:2][corner])
    }
  }
  box(p:P,d:P,c:number,k=K.plain,rot?:P,ao=1){
    if(rot){this.local(p,rot,white,()=>this.box([0,0,0],d,c,k,undefined,ao));return}
    const t=min(d[0],d[1],d[2])
    if(t>.079&&(k===K.wood||k===K.stone||k===K.ashlar||k===K.metal||k===K.plaster)){
      const bevel=k===K.stone?.043:k===K.wood?.027:k===K.metal?.019:.032
      this.dressed(p,d,c,k,min(t*.156,bevel),ao)
      return
    }
    const [x,y,z]=p,[rx,ry,rz]=[d[0]*.5,d[1]*.5,d[2]*.5]
    const X=x+rx,L=x-rx,Y=y+ry,D=y-ry,F=z+rz,B=z-rz
    const a:P=[L,D,F],b:P=[X,D,F],e:P=[X,Y,F],f:P=[L,Y,F],
      g:P=[L,D,B],h:P=[X,D,B],i:P=[X,Y,B],j:P=[L,Y,B]
    this.quad(a,b,e,f,c,k,ao,[0,0,d[0],d[1]])
    this.quad(h,g,j,i,c,k,ao,[0,0,d[0],d[1]])
    this.quad(b,h,i,e,c,k,ao,[0,0,d[2],d[1]])
    this.quad(g,a,f,j,c,k,ao,[0,0,d[2],d[1]])
    this.quad(f,e,i,j,c,k,ao,[0,0,d[0],d[2]])
    this.quad(g,h,b,a,c,k,ao*.92,[0,0,d[0],d[2]])
  }
  beam(from:P,to:P,w:number,d:number,c:number,k=K.wood){
    const old=this.matrix,dir=vec(to).sub(vec(from))
    const length=dir.length()
    if(length<.00001)return
    const y=dir.normalize()
    const x=V().crossVectors(y,Math.abs(y.z)>.993?V(0,1,0):V(0,0,1)).normalize()
    const z=V().crossVectors(x,y)
    this.matrix=new THREE.Matrix4().makeBasis(x,y,z).setPosition(vec(from).lerp(vec(to),.5)).premultiply(old)
    this.box([0,0,0],[w,length,d],c,k)
    this.matrix=old
  }
  pole(p:P,q:P,r:number,s:number,c:number,k=K.plain,sides=8,cap=true){
    const width=max(r,s)
    if(width>.111&&(k===K.metal||k===K.stone||k===K.plaster||k===K.wood||k===K.gold||k===K.shingle)){
      sides=max(sides,width>4?72:width>1.68?48:width>.81?36:width>.36?24:16)
    }
    const x=vec(p),y=vec(q),dir=y.clone().sub(x)
    const l=dir.length()
    if(l<.00001)return
    dir.normalize()
    const u=V().crossVectors(dir,Math.abs(dir.y)>.97?V(0,0,1):V(0,1,0)).normalize()
    const w=V().crossVectors(dir,u)
    const start=this.positions.length/3,circ=TAU*(r+s)*.5
    for(let i=0;i<=sides;i++){
      const a=TAU*i/sides,angle=u.clone().multiplyScalar(cos(a)).addScaledVector(w,sin(a))
      const norm=arr(angle.clone().addScaledVector(dir,(r-s)/l).normalize())
      this.vertex(arr(x.clone().addScaledVector(angle,r)),norm,c,k,.93,circ*i/sides,0)
      this.vertex(arr(y.clone().addScaledVector(angle,s)),norm,c,k,1,circ*i/sides,l)
      const t=start+2*i
      if(i)this.indices.push(t-2,t,t+1,t-2,t+1,t-1)
    }
    if(cap){
      for(const [offset,radius,sign] of [[0,r,-1],[1,s,1]]){
        if(radius<=.0001)continue
        const norm=arr(dir.clone().multiplyScalar(sign))
        const j=this.positions.length/3
        for(let i=0;i<sides;i++){
          const a=TAU*i/sides
          const point=(offset?y:x).clone().addScaledVector(u,radius*cos(a)).addScaledVector(w,radius*sin(a))
          this.vertex(arr(point),norm,c,k,1,cos(a)*radius,sin(a)*radius)
          if(i>1)sign>0?this.indices.push(j,j+i-1,j+i):this.indices.push(j,j+i,j+i-1)
        }
      }
    }
  }
  cylinder(x:number,y:number,z:number,r:number,h:number,c:number,k=K.plain,sides=12,r2=r){
    this.pole([x,y,z],[x,y+h,z],r,r2,c,k,sides)
  }
  orb(p:P,r:P,c:number,k=K.plain,detail=1,rot?:P,ao=1,wind=0){
    let g=spheres.get(detail)
    if(!g){
      const raw=new THREE.IcosahedronGeometry(1,detail)
      const mapped=new Map<string,number>(),idx:number[]=[],pos:number[]=[]
      const src=raw.getAttribute('position')
      for(let i=0;i<src.count;i++){
        const x=src.getX(i),y=src.getY(i),z=src.getZ(i)
        const key=[Math.round(x*1e5),Math.round(y*1e5),Math.round(z*1e5)].join(',')
        let off=mapped.get(key)
        if(off==null){off=pos.length/3;mapped.set(key,off);pos.push(x,y,z)}
        idx.push(off)
      }
      g=new THREE.BufferGeometry()
      g.setAttribute('position',new THREE.Float32BufferAttribute(pos,3))
      g.setIndex(idx);spheres.set(detail,g)
    }
    const off=this.positions.length/3
    const a=g.getAttribute('position'),ids=g.index!.array
    const q=rot?new THREE.Quaternion().setFromEuler(new THREE.Euler(...rot)):null
    for(let i=0;i<a.count;i++){
      const x=a.getX(i),y=a.getY(i),z=a.getZ(i)
      v.set(x*r[0],y*r[1],z*r[2]);n.set(x/r[0],y/r[1],z/r[2]).normalize()
      if(q){v.applyQuaternion(q);n.applyQuaternion(q)}
      this.vertex([v.x+p[0],v.y+p[1],v.z+p[2]],arr(n),c,k,ao*(.96+.04*y),x*.5+.5,y*.5+.5,wind)
    }
    for(let i=0;i<ids.length;i++)this.indices.push(off+ids[i])
  }
  // Smoothly varying tailored sections, with rings ordered bottom to top.
  loft(rings:Ring[],c:number,k=K.plain,sides=20,cap=true,shape?:(p:P,t:number,i:number)=>P){
    const points=rings.map(([y,w,d,x=0,z=0],i)=>Array.from({length:sides},(_,j)=>{
      const t=j*TAU/sides
      const p:P=[x+w*sin(t),y,z+d*cos(t)]
      return shape?shape(p,t,i):p
    }))
    const first=this.positions.length/3
    for(let i=0;i<rings.length;i++)for(let j=0;j<=sides;j++){
      const q=j%sides
      const a=vec(points[i][(q+sides-1)%sides]),b=vec(points[i][(q+1)%sides])
      const d=vec(points[max(i-1,0)][q]),e=vec(points[min(i+1,rings.length-1)][q])
      const norm=arr(b.sub(a).cross(e.sub(d)).normalize())
      const n=this.vertex(points[i][q],norm,c,k,1,j/sides,i/(rings.length-1))
      if(j&&i)this.indices.push(n-sides-2,n-sides-1,n,n-sides-2,n,n-1)
    }
    if(cap)for(const row of [0,rings.length-1]){
      const [y,,,x=0,z=0]=rings[row]
      for(let j=0;j<sides;j++){
        const a=points[row][j],b=points[row][(j+1)%sides]
        if(row)this.face([x,y,z],a,b,c,k)
        else this.face([x,y,z],b,a,c,k)
      }
    }
  }
  path(points:P[],r:number,c:number,k=K.plain,sides=5,res=12,end=r){
    const path=new THREE.CatmullRomCurve3(points.map(vec))
    const frames=path.computeFrenetFrames(res,false)
    for(let i=0;i<=res;i++){
      const p=path.getPointAt(i/res),radius=lerp(r,end,i/res)
      for(let j=0;j<=sides;j++){
        const d=frames.normals[i].clone().multiplyScalar(cos(TAU*j/sides)).addScaledVector(frames.binormals[i],sin(TAU*j/sides))
        const off=this.vertex(arr(p.clone().addScaledVector(d,radius)),arr(d),c,k,1,j/sides,i/res)
        if(i&&j)this.indices.push(off-sides-2,off-sides-1,off,off-sides-2,off,off-1)
      }
    }
  }
  torus(p:P,r:number,t:number,c:number,k=K.gold,segments=24,rot:P=[0,0,0],scale:P=white){
    this.local(p,rot,scale,()=>{
      for(let i=0;i<=segments;i++){
        const a=TAU*i/segments
        for(let j=0;j<=6;j++){
          const d=TAU*j/6,rad=r+t*cos(d)
          const o=this.vertex([rad*cos(a),rad*sin(a),t*sin(d)],[cos(a)*cos(d),sin(a)*cos(d),sin(d)],c,k,1,i/segments,j/6)
          if(i&&j)this.indices.push(o-8,o-1,o,o-8,o,o-7)
        }
      }
    })
  }
  geometry(recalculate=false){
    const g=new THREE.BufferGeometry()
    // Keep positions, atlas coordinates and animated eyes in full precision.
    // Other streams fit in aligned native vertex formats: original 8-bit dye,
    // signed 16-bit unit normals, half-float material ID, occlusion and sway.
    const count=this.colors.length
    const paint=this.iris.length?new THREE.Float32BufferAttribute(count*3,3):new THREE.Uint8BufferAttribute(count*4,4,true)
    const normal=recalculate?null:new THREE.Int16BufferAttribute(count*4,4,true)
    const ink=new THREE.Float16BufferAttribute(count*4,4)
    const half=THREE.DataUtils.toHalfFloat
    for(let i=0;i<count;i++){
      const c=this.colors[i],a=i*3,t=i*4
      if(!this.iris.length){
        paint.array[t]=(c>>>16)&255
        paint.array[t+1]=(c>>>8)&255
        paint.array[t+2]=c&255
        paint.array[t+3]=255
      }else paint.setXYZ(i,((c>>>16)&255)/255,((c>>>8)&255)/255,(c&255)/255)
      if(normal){
        normal.array[t]=Math.round(clamp(this.normals[a],-1,1)*32767)
        normal.array[t+1]=Math.round(clamp(this.normals[a+1],-1,1)*32767)
        normal.array[t+2]=Math.round(clamp(this.normals[a+2],-1,1)*32767)
      }
      ink.array[t]=half(this.extra[a])
      ink.array[t+1]=half(this.extra[a+1])
      ink.array[t+2]=half(this.extra[a+2])
    }
    for(let i=0;i<this.iris.length;i+=4)paint.setXYZ(this.iris[i],this.iris[i+1],this.iris[i+2],this.iris[i+3])
    g.setAttribute('position',new THREE.Float32BufferAttribute(this.positions,3))
    g.setAttribute('uv',new THREE.Float32BufferAttribute(this.uvs,2))
    g.setAttribute('paint',paint);g.setAttribute('ink',ink)
    if(normal)g.setAttribute('normal',normal)
    const [middle,near]=this.details
    if(middle.length||near.length){
      g.setIndex(this.indices.concat(middle,near))
      g.userData.ranges=[this.indices.length,this.indices.length+middle.length,g.index!.count]
    }else g.setIndex(this.indices)
    if(recalculate)g.computeVertexNormals()
    g.computeBoundingSphere()
    return g
  }
  finish(group:THREE.Object3D,mat:THREE.Material,cast=true,recalculate=false){
    const mesh=new THREE.Mesh(this.geometry(recalculate),mat)
    mesh.name=this.label;mesh.castShadow=cast
    group.add(mesh)
    return mesh
  }
}
