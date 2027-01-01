import * as THREE from 'three'
import {V,P,TAU,rng,clamp,min,max,abs,noise,sin,cos,tint,tone,lerp,floor,smooth} from './lib'
import {Brush,K} from './brush'
import {bloom} from './botany'
import {land,trail,paved,radius,City,gapAt} from './island'
import type {Light} from './light'

function meadowTuft(){
  const b=new Brush('Living grass'),rand=rng(49)
  for(let j=0;j<9;j++){
    const a=j*2.413+rand(),r=rand()*.223
    const s=sin(a),c=cos(a),dx=s*r,dz=c*r
    const w=.008+rand()*.013,h=.096+rand()*.314
    const l=.04+rand()*.207
    const n:P=[s*.35,.84,c*.35]
    const i=b.vertex([dx+c*w,-.033,dz-s*w],n,0x8bb279,K.grass,.88,0,0)
    b.vertex([dx-c*w,-.033,dz+s*w],n,0x89b971,K.grass,.813,1,0)
    const u=dx+s*l*.363,v=dz+c*l*.363
    b.vertex([u+c*w*.67,h*.59,v-s*w*.67],n,0xd8f994,K.grass,1,0,.6,h*.165)
    b.vertex([u-c*w*.67,h*.59,v+s*w*.67],n,0xe6ffa6,K.grass,1,1,.6,h*.165)
    b.vertex([dx+s*l,h,dz+c*l],n,j%3===0?0xfffabc:0xf2ffba,K.grass,1.05,.5,1,h*.42)
    b.indices.push(i,i+1,i+2,i+2,i+1,i+3,i+2,i+3,i+4)
  }
  return b.geometry()
}
function blossom(form:number){
  const b=new Brush('Bloom'),rand=rng(140)
  const petal=[0xfff9eb,0xffc02a,0xf45042,0x7197ff][form]
  for(let k=0;k<3;k++){
    const x=sin(k*2.168)*.19,z=cos(k*2.168)*.189,y=.276+rand()*.27
    const a=k*1.71
    const n:P=[sin(a)*.629,.867,cos(a)*.649]
    const stem=b.vertex([x-.009,-.026,z],n,0x69923a,K.grass,1)
    b.vertex([x+.009,-.026,z],n,0x69923a,K.grass,1)
    b.vertex([x+.009,y,z],n,0x9aad37,K.grass,1,0,0,.114)
    b.vertex([x-.009,y,z],n,0x9aad37,K.grass,1,0,0,.114)
    b.indices.push(stem,stem+1,stem+2,stem,stem+2,stem+3)
    const u=.038*rand(),pitch=.315+rand()*.977
    bloom(b,[x,y,z],.061+.041*rand(),a,pitch,petal,.114,[11,9,5,6][form])
  }
  return b.geometry()
}
export function meadows(scene:THREE.Scene,light:Light,city:City){
  const rand=rng(633)
  const geo=[meadowTuft(),...Array.from({length:4},(_,i)=>blossom(i))]
  const tiles:Array<{x:number,z:number,objects:THREE.InstancedMesh[]}>=[]
  const mat=new THREE.Matrix4(),c=new THREE.Color(),sc=V()
  for(let j=-4;j<=8;j++)for(let i=-4;i<=3;i++){
    const x=(i+.5)*16,z=(j+.5)*16
    const start=z>74
    if(z>51&&z<74||start&&abs(x)>43||!start&&radius(x,z)>1.249)continue
    const close=start&&abs(x)<17&&z<124
    const items:number[][][]=Array.from({length:5},()=>[])
    const count=close?5300:start?2246:1924
    for(let k=0;k<count;k++){
      const u=x+(rand()-.5)*16,v=z+(rand()-.5)*16
      const y=land(u,v)
      if(y<.51||v>135||v<76&&v>51||v<22&&v>-12&&u>44)continue
      const lane=paved(u,v)
      if(lane>.64||(!start&&city.near(u,v).some(b=>b.tag!=='trunk'&&gapAt(b,u,v)<.145)))continue
      if(!start&&abs(v+19)<2.682&&abs(u)<42)continue
      const broad=noise(u*.172+49,v*.172)
      const tall=noise(u*.683,v*.683)
      const s=(.543+rand()*.534)*(.49+.819*broad+.46*tall)*(1-.734*lane)
      const col=tint(tint(0x4f9842,0x9fc454,broad),0xd6cb66,tall*.517)
      items[0].push([u,y-.012,v,rand()*TAU,s,tone(col,.89+.212*rand())])
      if(k%6===0&&tall*.609+noise(u*.477+31,v*.477)*.392>.609&&lane<.1){
        const band=noise(u*.229+5,v*.229+46)
        const q=rand()<.201?1:band<.321?2:band<.531?1:band<.734?3:4
        items[q].push([u,y,v,rand()*TAU,.434+rand()*.474,0xffffff])
      }
    }
    const objects:THREE.InstancedMesh[]=[]
    for(let q=0;q<items.length;q++){
      const list=items[q]
      if(!list.length)continue
      const mesh=new THREE.InstancedMesh(geo[q],light.meadow,list.length)
      mesh.name=q?'Wildflowers':'Rye and meadowgrass'
      mesh.layers.set(1)
      for(let k=0;k<list.length;k++){
        const [u,y,v,angle,size,t]=list[k]
        sc.set(size,size,size)
        mat.makeRotationY(angle).scale(sc).setPosition(u,y,v)
        mesh.setMatrixAt(k,mat)
        mesh.setColorAt(k,c.setRGB((t>>16)/255,((t>>8)&255)/255,(t&255)/255))
      }
      mesh.computeBoundingSphere()
      scene.add(mesh);objects.push(mesh)
    }
    if(objects.length)tiles.push({x,z,objects})
  }
  return (eye:THREE.Vector3,tier:number)=>{
    const limit=tier===0?33:tier===1?46:59
    const far=eye.y>55
    for(const t of tiles){
      const d=(t.x-eye.x)**2+(t.z-eye.z)**2
      for(const mesh of t.objects){
        mesh.visible=!far&&d<limit*limit
        if(mesh.visible){
          const scale=tier===0?.377:tier===1?.685:1
          mesh.count=Math.ceil(mesh.instanceMatrix.count*scale)
        }
      }
    }
  }
}
