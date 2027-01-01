import * as T from 'three'
import type {Actor} from './actor'

// The boot pivots are animated with the legs. Projecting an oval at the root
// would leave a dark patch under airborne feet on stairs, seats and slopes.
// Gather short capsules representing the soles once the pose has been drawn.
const capacity=8
const stride=5
export class Footprints{
  private near:Actor[]=[]
  private nodes=Array.from({length:capacity*stride},()=>new T.Vector3())
  uniforms={
    solePoints:{value:this.nodes},
    soleCount:{value:0},
    eyeFrame:{value:new T.Matrix4()},
    slope:{value:new T.Vector2()}
  }
  measure(cam:T.Camera,hero:Actor|undefined,people:Actor[]=[]){
    const {near,nodes,uniforms:u}=this
    const lens=cam.projectionMatrix.elements
    u.slope.value.set(2/lens[0],2/lens[5])
    u.eyeFrame.value.copy(cam.matrixWorld)
    near.length=0
    if(hero?.root.visible)near.push(hero)
    for(const a of people)if(a.root.visible&&a.root.position.distanceToSquared(cam.position)<625)near.push(a)
    if(near.length>capacity)near.sort((a,b)=>
      cam.position.distanceToSquared(a.root.position)-cam.position.distanceToSquared(b.root.position))
    const count=u.soleCount.value=Math.min(capacity,near.length)
    for(let i=0;i<count;i++){
      const a=near[i],n=i*stride
      nodes[n].copy(a.root.position)
      for(let j=0;j<2;j++){
        const mat=a.feet[j].foot.matrixWorld
        nodes[n+1+j*2].set(0,-.107,-.048).applyMatrix4(mat)
        nodes[n+2+j*2].set(0,-.099,.142).applyMatrix4(mat)
      }
    }
  }
}

export const contacts=/*glsl*/`
  uniform mat4 eyeFrame;
  uniform vec2 slope;
  uniform vec3 solePoints[${capacity*stride}];
  uniform int soleCount;
  vec3 eyePosition(vec2 uv,float z){
    return vec3(z*slope*(uv-.5),-z);
  }
  float sole(vec3 p,vec3 a,vec3 b){
    vec3 d=b-a,pa=p-a;
    vec3 r=pa-d*clamp(dot(pa,d)/max(.001,dot(d,d)),0.,1.);
    float r2=dot(r.xz,r.xz);
    float weight=1.-smoothstep(.014,.067,r.y);
    float near=exp2(-r2*164.-r.y*r.y*171.);
    float broad=exp2(-r2*28.-r.y*r.y*25.);
    return weight*(.586*near+.294*broad);
  }
  float footVisibility(vec3 view){
    if(soleCount==0||view.z< -25.)return 1.;
    vec3 p=(eyeFrame*vec4(view,1.)).xyz;
    float ao=0.;
    for(int i=0;i<${capacity};i++){
      if(i>=soleCount)break;
      int k=i*${stride};
      vec3 d=p-solePoints[k];
      if(dot(d,d)>.973)continue;
      float pair=sole(p,solePoints[k+1],solePoints[k+2])+sole(p,solePoints[k+3],solePoints[k+4]);
      float shade=exp2(-dot(d,d)*6.43)*(1.-smoothstep(.016,.097,d.y));
      ao+=.171*shade+.841*pair;
    }
    return 1.-min(.825,ao)*(1.-smoothstep(18.,24.6,-view.z));
  }
`
