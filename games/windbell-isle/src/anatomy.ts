import * as T from 'three'
import {Brush,K} from './brush'
import {vec,arr,V,P,TAU,clamp,tint,tone,min,max,sin,cos,lerp,abs,smooth} from './lib'
import {metric,facets,register} from './meshdata'

// The last two influences are the lower jaw and the interior lip contour.
type Control=[number,number,number,number,number,number,number,number]
const upperLip=[78,191,80,81,82,13,312,311,310,415,308]
const lowerLip=[78,95,88,178,87,14,317,402,318,324,308]
const lip=new Set([...upperLip,...lowerLip])
type Skin={points:Control[],index:number[]}
const outline=[356,389,251,284,332,297,338,10,109,67,103,54,21,162,127,234,93,132,58,172,136,150,149,176,148,152,377,400,378,379,365,397,288,361,323,454]
const eyes=[
  [[33,246,161,160,159,158,157,173,133],[33,7,163,144,145,153,154,155,133]],
  [[362,398,384,385,386,387,388,466,263],[362,382,381,380,374,373,390,249,263]]
]
// Control mesh in centimetres is fitted to the individual characters.
// Preserve the nose depth and jaw profile of the metric base. The optical fits
// provide the surface coordinates and small individual differences in anatomy.
function cranium(style:number,identity:number){
  const uv=register[identity],points:Control[]=[],index=facets.slice()
  const male=style===1||style===4
  const width=male?.01013:.009366
  const height=male?.01013:.009929
  const center=(uv[33*3]+uv[263*3])*.00005
  const span=(uv[263*3]-uv[33*3])*.0001
  const y0=(uv[33*3+1]+uv[263*3+1])*.00005
  for(let i=0;i<metric.length;i+=3){
    let x=metric[i]*.0001,y=metric[i+1]*.0001,z=metric[i+2]*.0001
    const u=uv[i]*.0001,v=uv[i+1]*.0001,d=uv[i+2]*.0001
    const px=(u-center)*8.891/span
    const py=2.661-(v-y0)*8.534/span
    const dz=3.519-d*19.48
    const middle=1.-smooth(5.1,7.43,abs(x))
    const low=smooth(-1.07,-4.11,y)*smooth(-8.2,-5.24,y)
    const g=middle*.304
    x=lerp(x,px,g)*width
    y=(lerp(y,py,g+.084)-.48)*height
    // Taper the profile and close the gap between the neutral lips.
    z=lerp(z,dz,.191*middle)*.00956+.032
    if(low>.2&&abs(x)<.029){
      y+=.00221*Math.tanh((-y-.047)*972.)*smooth(.029,.012,abs(x))*Math.exp(-(((y+.047)/.0061)**2))
    }
    const blend=1-.91*smooth(.062,.072,abs(x))*(1-smooth(.033,.071,y))
    const id=i/3
    const angle=smooth(.069,.011,abs(x))
    const amount=smooth(-.022,-.076,y)*(.174+.826*angle)
    const lipMask=smooth(.043,.013,abs(x))*smooth(.041,.067,z)
    let jaw=lerp(amount,smooth(-.046,-.049,y),lipMask)
    let wall=.5
    if(lip.has(id)){
      const span=sin(Math.PI*(upperLip.includes(id)?upperLip:lowerLip).indexOf(id)/10)
      wall=upperLip.includes(id)?0:1
      jaw=lerp(.239,wall>.5?1.07:-.147,span)
      if(id===78||id===308)wall=.5
    }
    points.push([x,y,z,u,1-v,blend,jaw,wall])
  }
  // Round the forehead behind the hairline and close the jaw underneath,
  // extending through the temporal bone to the occipital ridge.
  let last=outline
  for(const s of [.24,.517,.76,.913]){
    const ring=outline.map(i=>{
      const [x,y,z,u,v]=points[i]
      const top=smooth(.029,.077,y),lower=smooth(-.014,-.093,y)
      const arc=sin(s*Math.PI)
      const a=x*(1.-s*s*.918+arc*.071)
      const b=lerp(y,.019,s*s)*(1.+.164*arc)+top*arc*.031-lower*arc*.002
      const c=lerp(z,-.104,Math.pow(s,.84))+.0117*arc*top
      points.push([a,b,c,lerp(u,center,.072*s),v+s*top*.281,(.216+.784*top)*(1.-s),points[i][6]*(1.-s)**3,.5])
      return points.length-1
    })
    for(let i=0;i<last.length;i++){
      const j=(i+1)%last.length
      index.push(last[j],last[i],ring[i],ring[i],ring[j],last[j])
    }
    last=ring
  }
  const rear=points.push([0,.018,-.103,.5,.7,0,0,.5])-1
  for(let i=0;i<last.length;i++)index.push(last[(i+1)%last.length],last[i],rear)
  return {points,index}
}
// A closed manifold with a smooth limit surface. Interpolate position, UV and
// the skin transition at exactly the same support points as the curved mesh.
function split({points:p,index:f}:Skin,strength:number):Skin{
  const points=p.map(q=>q.slice() as Control)
  const index:number[]=[],edge=new Map<number,number>()
  const neighbours:number[][]=p.map(()=>[])
  function mid(a:number,b:number,c:number){
    const key=min(a,b)*p.length+max(a,b)
    let i=edge.get(key)
    if(i!==undefined){
      const m=points[i]
      for(let k=0;k<8;k++)m[k]+=strength*(p[c][k]-.5*(p[a][k]+p[b][k]))*.125
      return i
    }
    neighbours[a].push(b);neighbours[b].push(a)
    const pt:Control=[0,0,0,0,0,0,0,0]
    for(let k=0;k<8;k++){
      const avg=(p[a][k]+p[b][k])*.5
      pt[k]=lerp(avg,p[c][k],.125*strength)
    }
    edge.set(key,i=points.length)
    points.push(pt)
    return i
  }
  for(let i=0;i<f.length;i+=3){
    const a=f[i],b=f[i+1],c=f[i+2]
    const ab=mid(a,b,c),bc=mid(b,c,a),ca=mid(c,a,b)
    index.push(a,ab,ca,b,bc,ab,c,ca,bc,ab,bc,ca)
  }
  for(let i=0;i<p.length;i++){
    const list=neighbours[i],n=list.length
    if(!n)continue
    const weight=strength*(n===3?.5625:.375)/n
    for(const q of list)for(let j=0;j<8;j++)points[i][j]+=weight*(p[q][j]-p[i][j])
  }
  return {points,index}
}
function lut(style:number,u:number,v:number):[number,number]{
  if(style>=5){
    const i=style-5
    return [4.+(u+i%3)/3.,(v+2-Math.floor(i/3))/3.]
  }
  return style?[2+(u+((style-1)%2))*.5,(v+(style<3?1:0))*.5]:[u,v]
}
export type Lids={start:number;open:Float32Array;shut:Float32Array;jaw:Float32Array;jawEnd:number}
export function facial(b:Brush,style:number,skin:number,identity=style){
  const control=cranium(style,identity)
  let geo=split(control,.772)
  geo=split(geo,.91)
  const {points,index}=geo,offset=b.positions.length/3
  const normals=points.map(()=>V()),a=V(),d=V()
  const inside:number[]=[],targets:number[]=[]
  const addTarget=(i:number,k:number)=>{
    const [x,y,z,,,m,amount]=points[i]
    if(amount<.001&&abs(amount)<.001)return
    const f=smooth(.045,.02,abs(x))*smooth(.032,.073,z)*smooth(-.019,-.048,y)
    targets.push(k*3,x,y,z,-.086*f*x,-.0096*amount,.0018*f-.0023*amount)
  }
  for(let i=0;i<index.length;i+=3){
    const [j,k,l]=[index[i],index[i+1],index[i+2]],p=points[j],q=points[k],r=points[l]
    a.set(q[0]-p[0],q[1]-p[1],q[2]-p[2])
    d.set(r[0]-p[0],r[1]-p[1],r[2]-p[2])
    a.cross(d);normals[j].add(a);normals[k].add(a);normals[l].add(a)
    const parent=Math.floor(i/48)*3
    if(lip.has(control.index[parent])&&lip.has(control.index[parent+1])&&lip.has(control.index[parent+2]))inside.push(j,k,l)
    else b.indices.push(offset+j,offset+k,offset+l)
  }
  for(let i=0;i<points.length;i++){
    const [x,y,z,u,v,m]=points[i]
    const uv=lut(identity,u,v)
    addTarget(i,b.vertex([x,y,z],arr(normals[i].normalize()),skin,K.portrait,m,...uv))
  }
  const inner=new Map<number,number>()
  for(const i of inside){
    let k=inner.get(i)
    if(k===undefined){
      const [x,y,z,,,,,edge]=points[i]
      k=b.vertex([x,y,z],arr(normals[i]),0x3d1b1a,K.mouth,1,x,edge)
      inner.set(i,k);addTarget(i,k)
    }
    b.indices.push(k)
  }
  const jawEnd=b.positions.length
  // Thin corneal surfaces follow the eyelid contours and retain the eye colour
  // from each character's own registered atlas. Eyelids use moving vertices.
  const pairs=eyes.map(([top,bottom])=>{
    const spline=(ids:number[])=>new T.CatmullRomCurve3(ids.map(i=>V(...control.points[i].slice(0,3) as P)))
    const tex=(ids:number[])=>new T.CatmullRomCurve3(ids.map(i=>V(control.points[i][3],control.points[i][4],0)))
    return [spline(top),spline(bottom),tex(top),tex(bottom)]
  })
  for(const [top,bottom,up,dn] of pairs){
    const cols=26,rows=12
    const iris=register[identity],ii=(top.getPoint(.487).x<0?468:473)*3
    const rx=(iris[ii+3]-iris[ii+9])*.5
    const ry=(iris[ii+13]-iris[ii+7])*.5
    for(let i=0;i<=rows;i++)for(let j=0;j<=cols;j++){
      const u=j/cols,v=i/rows,s=sin(u*Math.PI)
      const p=bottom.getPoint(u).lerp(top.getPoint(u),v)
      const tc=dn.getPoint(u).lerp(up.getPoint(u),v)
      p.z+=.00043+.0016*s*sin(v*Math.PI)
      const norm=arr(V(1.31*(u-.5),.724*(v-.5),1).normalize())
      // Pigment is already stored in the atlas. Use the spare colour streams
      // for coordinates in iris radii and the tear line, independent of atlas.
      const k=b.vertex(arr(p),norm,0,K.eye,1,...lut(identity,tc.x,tc.y))
      b.eye(k,(tc.x*1e4-iris[ii])/rx,(tc.y*1e4-1e4+iris[ii+1])/ry,v)
      if(i&&j)b.indices.push(k-cols-2,k-cols-1,k,k-cols-2,k,k-1)
    }
  }
  const start=b.positions.length
  const shut:number[]=[]
  for(const [top,bottom,up,dn] of pairs){
    // The moving edge travels over the cornea on an arc. Skin warms and
    // darkens toward the crease, and a separate lash line rides the edge.
    const cols=28,rows=9
    const upper=(t:number,q:number,closed:boolean)=>{
      const s=sin(t*Math.PI)
      const p=top.getPoint(t),z=bottom.getPoint(t)
      if(closed){
        p.lerp(z,q)
        p.y+=s*(.00096*(1-q)-q*.00021)
        p.z+=.00082+s*(.00236*sin(q*Math.PI)+.00043)
      }else{
        p.y+=s*(.000914-q*.001256)
        p.z+=.00072+.000271*q
      }
      return p
    }
    for(let i=0;i<=rows;i++)for(let j=0;j<=cols;j++){
      const t=j/cols,q=i/rows,s=sin(t*Math.PI)
      const p0=upper(t,q,false),p1=upper(t,q,true)
      const ridge=sin(Math.PI*q*.983)
      const tint0=tint(skin,0x833932,.231+.161*(1-s))
      const pigment=i===rows?0x3b1917:tone(tint0,.698+.239*ridge)
      const norm=arr(V((t-.5)*1.185,.46-.869*q,1.).normalize())
      const k=b.vertex(arr(p0),norm,pigment,K.face,.654+.187*ridge)
      shut.push(p1.x,p1.y,p1.z)
      if(i&&j)b.indices.push(k-cols-2,k-cols-1,k,k-cols-2,k,k-1)
    }
    const right=top.getPoint(.473).x>0
    // Tapered, curved lashes fan out at the outer canthus.
    const count=style===0?34:17
    for(let i=0;i<count;i++){
      const across=(i+.3)/count
      const t=.046+.913*(right?across:1.-across)
      const opening=upper(t,1,false),closed=upper(t,1,true)
      const size=(.00212+.00112*sin(i*12.2)+.0031*across)*sin(2.02*across+.281)
      for(let j=0;j<=4;j++)for(const side of [-1,1]){
        const q=j/4
        const dx=size*q*(right?1:-1)*.538+side*.000175*(1-q*.91)
        const dy=size*(q*q*.621-.211*q)
        const dz=q*size*.931
        const k=b.vertex([opening.x+dx,opening.y+dy,opening.z+dz],[0,.45,1],0x381d19,K.hair,.743)
        shut.push(closed.x+dx,closed.y+dy-q*size*.99,closed.z+dz*.53)
        if(j&&side===1)b.indices.push(k-3,k-2,k,k-3,k,k-1)
      }
    }
  }
  const lids={start,jawEnd,jaw:new Float32Array(targets),open:new Float32Array(b.positions.slice(start)),shut:new Float32Array(shut)}
  for(const side of [-1,1]){
    const x=side*(style===4||style===1?.0754:.0697)
    // Sculpt the curled helix, a second antihelix ridge and the lobe.
    // Derive tone from adjacent skin to avoid any backdrop from the plate.
    const rows=16,columns=36
    const edge:P[]=[]
    for(let i=0;i<=rows;i++)for(let j=0;j<=columns;j++){
      const t=i/rows,a=TAU*j/columns
      const u=t*cos(a),v=t*sin(a)
      const fold=Math.exp(-((t-.827)**2)*74)
      const inner=Math.exp(-((t-.431-.084*sin(3*a))**2)*57)*smooth(-.75,.06,v)
      const lobe=Math.exp(-((v+.702)**2)*22)*(1.-t*.462)
      const hollow=Math.exp(-((t-.295)**2)*31)
      const px=x+side*(.0044+.0073*fold+.0041*inner+.0028*lobe+.0032*v-.0037*u)
      const py=-.0024+v*.0271-.002*u
      const pz=.003+.0142*u*(1+.143*v)-.005*v+.0013*v*v
      const curvature=(t-.827)*8.17*fold+.526*t
      const norm:P=arr(V(side,.116+curvature*sin(a),.244+curvature*cos(a)).normalize())
      const c=tint(skin,0x992f21,.129+.121*hollow)
      const n=b.vertex([px,py,pz],norm,c,K.face,.796+.182*fold-.227*hollow-.061*t)
      if(i&&j)b.indices.push(n-columns-2,n-columns-1,n,n-columns-2,n,n-1)
      if(i===rows)edge.push([px,py,pz])
    }
    for(let i=1;i<edge.length;i++)b.quad(edge[i-1],edge[i],[x-.012*side,edge[i][1],edge[i][2]],[x-.012*side,edge[i-1][1],edge[i-1][2]],tone(skin,.913),K.face)
    if(style===0||style===2||style===3){
      b.orb([x+side*.006,-.019,.008],[.0029,.0028,.003],0xcc9656,K.gold,3)
      b.torus([x+side*.007,-.025,.008],.0056,.00096,0xe3b574,K.gold,21,[.04,.284*side,0])
      if(!style)b.orb([x+side*.007,-.031,.009],[.0023,.0034,.0026],0x609c99,K.crystal,2)
    }
  }
  return lids
}
