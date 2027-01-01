import {Rotor} from './rotor'
import {hullRadius,sheer,trim,Trim} from './tide'
import {abs,clamp,smooth,lerp,fbm,noise,cos,sin,hypot,min,max,floor,TAU,Pair,P} from './lib'

export const DECK=5.6
export const LEVEL=10.8
export const HIGH=17
export const PIER=1.7
export const START:Pair=[-1.91,108]
export const SPAWN:Pair=[0,24]
export const FOUNTAIN:Pair=[0,9]
export const arches=[30.7,80.7]
export const POI=[
  {id:'square',x:0,z:17.6,name:'晴帆市集',label:'市集'},
  {id:'quay',x:54,z:7,name:'琉蓝港',label:'港口'},
  {id:'mill',x:-30.79,z:6.93,name:'风信丘',label:'风车丘'},
  {id:'bell',x:-1,z:-39.84,name:'鸣钟台',label:'钟塔'},
  {id:'garden',x:10,z:-21,name:'云阶花园',label:'花园'},
  {id:'hill',x:-1.91,z:108,name:'向阳坡',label:'草坡'},
  {id:'bridge',x:0,z:56,name:'白鸥桥',label:'拱桥'}
]
export const DRAFTS=[
  {x:-30.84,z:1.91,r:2.46,y:27},{x:14,z:-16,r:2.32,y:36},
  {x:42,z:14,r:2.19,y:20},{x:6,z:-43,r:2.62,y:51}
]
export const BOAT_START=[60,15] as const
export const winds=['港湾的潮音','风车的叶音','庭院的星音']
export const clampStairs=(z:number)=>clamp((-z-1)/13)
export function fullHeight(x:number,z:number){
  const west=smooth(-19,-34,x)*(1-smooth(8,24,z))
  const tier=clampStairs(z)
  const main=lerp(DECK,LEVEL,max(tier,west))+(HIGH-LEVEL)*clamp((-z-27)/12)
  const dock=smooth(-12,-1,z)*(1-smooth(12,22,z))*clamp((x-34)/12)
  return lerp(main,PIER,dock)
}
export function radius(x:number,z:number){
  const p=abs(x/59),q=abs((z+15)/49)
  return powSum(p,q)+(noise(x*.063,z*.075)-.5)*.066+(noise(x*.161,z*.111)-.5)*.023
}
function powSum(a:number,b:number){return Math.pow(a*a*a+b*b*b,1/3)}
export function hillHeight(x:number,z:number){
  const hill=DECK+(z-81)*.344
  const worn=fbm(x*.049,z*.068)
  const verge=smooth(2.5,11,abs(x-trail(z)))
  const hillTop=min(17,hill)+(worn-.44)*6.5*verge+cos(x*.194+z*.056)*verge*1.34
  const shoulder=1-smooth(30,57,abs(x+11))
  const erosion=smooth(72,80+min(abs(x)*.108,6),z)
  return lerp(-4.1,hillTop,shoulder*erosion*(1-smooth(127,156,z)))
}
export function trail(z:number){
  return -2.24*sin((z-80)*.131)-smooth(84,111,z)*4.51
}
export function headland(x:number){
  const a=abs(x)
  return 44.941+(noise(x*.115,53.)-.412)*4.632+sin(.247*x)*2.214-5.524*smooth(20,34,a)-14.31*smooth(39,57,a)-5.17*(1.-smooth(1.1,12.1,a))
}
export function land(x:number,z:number){
  if(z>68)return hillHeight(x,z)
  const r=radius(x,z)
  if(r>1.16&&!(z>17&&z<54&&abs(x)<61))return -4.7
  const h=fullHeight(x,z)
  const lip=1-smooth(.928,1.056,r)
  let bed=lerp(-4.7,h,lip)
  if(z>18&&z<54){
    const a=abs(x)
    const end=headland(x)
    if(z<end+3.5){
      const t=smooth(19.36,26.45,z)
      const shoulder=smooth(1.982,6.611,a)*(1.-smooth(46.653,58.136,a))
      const grain=(fbm(x*.117,z*.126,4)-.474)
      const pitch=smooth(27,44,z)
      const drop=(1.-smooth(end-3.341,end+3.35,z))*shoulder
      const hill=h-.09-1.435*pitch+.814*grain+(1.033+.932*sin(.37*x))*sin(3.14*pitch)
      bed=lerp(bed,max(bed,lerp(-4.7,hill,drop)),t)
    }
  }
  // The quay cuts into the natural shoreline. Keep the sloped seabed
  // below the planks on both arms, including at minus tide.
  if(x>41.4&&z>-16.5&&z<24){
    const harbour=smooth(-16.5,-10.92,z)*(1-smooth(18.1,24,z))
    const ledge=smooth(41.4,46.09,x)*harbour
    const water=smooth(49.89,53.62,x)*harbour
    bed=lerp(bed,min(bed,PIER-.096),ledge)
    bed=lerp(bed,-4.67,water)
  }
  return bed
}
export function bridgeY(z:number){return DECK+.84*sin(clamp((z-30)/52)*Math.PI)}
export function paved(x:number,z:number){
  if(z>70)return 1-smooth(2.41,3.17,abs(x-trail(z)))
  const c=abs(x)
  const ring=hypot(x,z-9)
  const lane=min(c-(z>1?3.69:4.18),abs(z-8.2)-3.52,ring-10.25,
    max(abs(z+19.4)-3.12,c-40),max(abs(z+43)-5.6,c-17),
    max(abs(x+30.2)-2.17,abs(z+7.5)-19),max(abs(x-30.2)-2.29,abs(z+7.3)-20))
  return 1-smooth(-.09,.35,lane)
}
export function areaAt(x:number,z:number){
  if(z>77)return POI[5]
  if(z>31)return POI[6]
  if(z<-32)return POI[3]
  if(x<-22)return POI[2]
  if(x>34)return POI[1]
  if(z<-7)return POI[4]
  return POI[0]
}
export function ground(x:number,z:number,under=1e4){
  let h=land(x,z)
  if(z>29.5&&z<82.5&&abs(x)<3.716&&under>bridgeY(z)-.21)h=max(h,bridgeY(z))
  if(under<PIER-.3)return h
  if(x>44.5&&x<63&&z>2.9&&z<13.1)h=max(h,PIER)
  if(x>53.5&&x<60.1&&z>-11.13&&z<21.196)h=max(h,PIER)
  return h
}

export type Obstacle={
  x:number;z:number;w:number;d:number;c:number;s:number;y:number;top:number
  cap:number;roof:'none'|'gable'|'cone'|'round'|'hull';tag:string;trim?:Trim;hatch?:Obstacle
}
export type Probe={x:number;z:number;dx:number;dz:number;gap:number;nx:number;nz:number}
export function relative(b:Obstacle,x:number,z:number):Pair{
  return [(x-b.x)*b.c-(z-b.z)*b.s,(x-b.x)*b.s+(z-b.z)*b.c]
}
export function topAt(b:Obstacle,x:number,z:number){
  if(b.tag==='rail')return bridgeY(z)+.73
  if(b.tag==='lintel')return bridgeY(z)
  if(b.roof==='hull'){
    const [u,v]=relative(b,x,z)
    return b.top+sheer(clamp(v/b.d,-1,1))*b.d/4.15+u*(b.trim?.heel||0)-v*(b.trim?.pitch||0)
  }
  if(b.roof==='none'||!b.cap)return b.top
  const [u,v]=relative(b,x,z)
  const t=b.roof==='gable'?abs(u)/b.w:b.roof==='cone'?hypot(u/b.w,v/b.d):max(abs(u)/b.w,abs(v)/b.d)
  return b.top+clamp(1-t)*b.cap
}
export function gapAt(b:Obstacle,x:number,z:number){
  const dx=x-b.x,dz=z-b.z
  const u=dx*b.c-dz*b.s,v=dx*b.s+dz*b.c
  if(b.roof==='cone'||b.roof==='round')return hypot(u,v)-b.w
  if(b.roof==='hull'){
    // Correct lateral distance at the curved bow to approximate the normal.
    const zeta=v/b.d
    const m=(hullRadius(zeta+.006)-hullRadius(zeta-.006))*b.w/(.012*b.d)
    const side=abs(u)-b.w*hullRadius(zeta)
    return max(abs(v)-b.d,side/Math.sqrt(1+m*m))
  }
  const a=abs(u)-b.w,d=abs(v)-b.d
  return max(a,d)<0?max(a,d):hypot(max(0,a),max(0,d))
}
export function pushNormal(b:Obstacle,x:number,z:number):Pair{
  const [u,v]=relative(b,x,z)
  if(b.roof==='cone'||b.roof==='round'){
    const east=x-b.x,south=z-b.z,l=hypot(east,south)||1
    return [east/l,south/l]
  }
  if(b.roof==='hull'){
    const dx=gapAt(b,x+.031,z)-gapAt(b,x-.031,z),dz=gapAt(b,x,z+.031)-gapAt(b,x,z-.031)
    const k=hypot(dx,dz)
    if(k>.000001)return [dx/k,dz/k]
  }
  const dx=u-clamp(u,-b.w,b.w), dz=v-clamp(v,-b.d,b.d)
  const len=hypot(dx,dz)
  if(len>1e-5)return [(dx*b.c+dz*b.s)/len,(-dx*b.s+dz*b.c)/len]
  if(abs(u)-b.w>=abs(v)-b.d)return u>0?[b.c,-b.s]:[-b.c,b.s]
  return v>0?[b.s,b.c]:[-b.s,-b.c]
}
export class City {
  population?:import('./villagers').Neighbours
  rock?:{read(x:number,z:number):number}
  bed(x:number,z:number){
    const h=land(x,z)
    return this.rock&&h<6.31?max(h,this.rock.read(x,z)):h
  }
  surface(x:number,z:number,under=1e4){
    const h=ground(x,z,under)
    return this.rock&&h<6.31?max(h,this.rock.read(x,z)):h
  }
  vessels:Obstacle[]=[]
  rotors:Rotor[]=[]
  blade(x:number,y:number,z:number,pad:number){
    if(y<12)return null
    for(const rotor of this.rotors){
      const hit=rotor.hit(x,y,z,pad)
      if(hit)return hit
    }
    return null
  }
  tide(t:number){
    for(const rotor of this.rotors)rotor.setTime(t)
    for(const b of this.vessels){
      const scale=b.d/4.15
      const q=trim(b.x,b.z,b.c,b.s,scale,t)
      b.top=q.height+.836*scale
      b.trim=q
      if(b.hatch)b.hatch.top=q.height+(1.083+q.pitch*2.339)*scale
    }
  }
  all:Obstacle[]=[]
  buckets=new Map<number,Obstacle[]>()
  box(x:number,z:number,w:number,d:number,top:number,angle=0,tag='wall',y=-8,roof:Obstacle['roof']='none',cap=0){
    const b:Obstacle={x,z,w:w*.5,d:d*.5,c:cos(angle),s:sin(angle),y,top,cap,roof,tag}
    this.all.push(b)
    if(roof==='hull')this.vessels.push(b)
    const r=hypot(w,d)*.5+3
    for(let i=floor((x-r)/8);i<=floor((x+r)/8);i++)
      for(let j=floor((z-r)/8);j<=floor((z+r)/8);j++){
        const k=i+j*200
        if(!this.buckets.has(k))this.buckets.set(k,[])
        this.buckets.get(k)!.push(b)
      }
    return b
  }
  circle(x:number,z:number,r:number,top:number,tag='wall',cap=0,y=-8){
    return this.box(x,z,r*2,r*2,top,0,tag,y,cap?'cone':'round',cap)
  }
  near(x:number,z:number){return this.buckets.get(floor(x/8)+200*floor(z/8))??[]}
  floor(x:number,z:number,under=1e4,margin=.025){
    let h=this.surface(x,z,under)
    for(const b of this.near(x,z)){
      if(b.y>under||b.top+b.cap<h&&b.tag!=='rail'&&b.roof!=='hull'||gapAt(b,x,z)>margin)continue
      const t=topAt(b,x,z)
      if(t<=under+.003)h=max(h,t)
    }
    return h
  }
  blocked(x:number,y:number,z:number,pad=.18,camera=false){
    if(y<this.surface(x,z,y+.08)-.08)return true
    if(!camera&&this.blade(x,y,z,pad))return true
    for(const b of this.near(x,z)){
      if(camera&&b.tag==='person')continue
      // Leave the eight jets transparent to movement. Keep the lens out
      // of them as the player circles the fountain or stands on its rim.
      if(camera&&b.tag==='spillway'&&y>=DECK+.783&&y<=b.top+.137){
        const d=clamp((b.top-y)/1.91)
        if(gapAt(b,x,z)<pad+.138+.43*Math.sqrt(d))return true
      }
      const extra=camera?(b.tag==='sign'&&y>b.top-.98?.83:b.tag==='post'?.198:['house','mill','gate','abbey','clock'].includes(b.tag)?.187:0):0
      if(b.y<=y&&(b.top+b.cap+extra>=y||b.roof==='hull')&&gapAt(b,x,z)<pad+extra&&topAt(b,x,z)+extra>y)return true
    }
    return false
  }
}
