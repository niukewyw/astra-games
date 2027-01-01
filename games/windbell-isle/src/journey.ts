import {City,ground,POI,START,areaAt,gapAt,Obstacle,topAt} from './island'
import {Pair,P,sin,cos,hypot,abs,clamp,min,max,floor} from './lib'
import {Neighbours} from './villagers'
import type {Movement} from './travel'

export type Setting={
  quality:'auto'|'cinema'|'high'|'low';sound:number;music:number;mute:boolean
  wing:number;hour:number;sensitivity:number;shake:boolean;invert:boolean;guidance:boolean;stats:boolean
}
export type Bookmark={at:P;heading:number}
export type Save={
  charge:number;talked:number;seeds:number;visited:number;complete:boolean;time:number
  checkpoint:Bookmark;trial:number;entered:boolean
}
export type Subject={name:string;role:string;x:number;z:number;style:number;yaw:number}
export const cast:Subject[]=[
  {name:'尤恩',role:'守钟人',x:-2.43,z:17.61,yaw:1.14,style:4},
  {name:'莱安',role:'领港员',x:55.621,z:8.09,yaw:-1.777,style:1},
  {name:'伊莎',role:'磨坊主',x:-30.036,z:7.163,yaw:1.321,style:2},
  {name:'祝音',role:'藏书人',x:11.475,z:-19.512,yaw:-1.215,style:3}
]
export const notes=[
  {name:'港湾的潮音',type:'潮',x:57.518,z:10.717,station:1,hint:'循着市集东侧的木栈道，到港口找金色的铃。',text:'「雾笛响起时，我听见有人在岸上喊我的小名。」'},
  {name:'风车的叶音',type:'叶',x:-34.947,z:1.823,station:2,hint:'在风车东侧的风柱内按住空格升空，再朝木廊滑翔。',text:'「我给你留了一袋新麦。你小时候总爱先闻一闻。」'},
  {name:'书屋的星音',type:'星',x:11.906,z:-28.082,station:4,hint:'从云阶花园的风柱滑向北面的蓝瓦屋脊，或沿外墙攀上去。',text:'「星图已经补完。纸上那条虚线，就是你的归途。」'}
]
export const finale={name:'长明钟',x:-1,z:-42.607,station:3}
export const fragments:[number,number,string][]=[
  [-2.731,93.42,'沿途的野花'],[1.64,57.4,'风向旗'],[-1.417,32.16,'城门下的石纹'],
  [3.439,6.704,'许愿的钱币'],[16.349,9.16,'杏仁的甜香'],[38.775,7.461,'木屑和松脂'],
  [56.629,-8.49,'海鸥的航线'],[57.094,19.685,'盐白的缆绳'],[-13.584,8.68,'黄铜邮戳'],
  [-35.583,2.86,'谷仓的月光'],[-30.684,-10.544,'纸风车'],[-2.189,-17.912,'细雨的刻度'],
  [14.765,-19.94,'未寄出的明信片'],[11.952,-30.875,'塔顶的晚星'],[1.704,-32.421,'旧台阶的凹痕'],
  [-5.038,-41.32,'钟声的余韵']
]
export const countBits=(m:number)=>{let n=0;for(;m>0;m>>=1)n+=m&1;return n}
export const unseal=(who:number,charge:number,complete:boolean):string[]=>{
  if(complete)return [
    '现在我每天少敲一次钟。最后一声，留给风来敲。',
    '海面上有一条长长的金线。今晚的船，已经在往这里走了。',
    '我在磨坊的横梁上又刻了一道。下一次见面，看看你还能不能找到。',
    '你的名字在航海志的最后一页。前面几页还空着，等你回来写。'
  ].slice(who,who+1)
  if(who===0)return charge===7?['三只铃都在。沿着广场往北，一直上到鸣钟台。','把信投进长明钟下的铜匣。等潮水一退，船就能看见我们了。']:[
    '洛羽，你带来的这封信，在海上漂了整整七年。信封上只写着「寄给回家的人」。',
    '大雾封住了航路，连长明钟也哑了。港口、风车和书屋各留着一只回音铃，里面藏着岛民的回信。',
    '替我取回那三段声音，再到北面的鸣钟台。我们一起给海上的人报个平安。'
  ]
  if(charge&(1<<(who-1)))return [[
    '你拿到的那只铃，我守了七年。真想知道，海那头的人现在过得怎样。'],[
    '你看，帆转起来了。顺着风，高处总比想象中容易抵达。'],[
    '我不擅长告别。书里的最后一页，我总会多留一行。'
  ]][who-1]
  return [
    ['退潮后，老船长把铃系在了南面的码头。你过去时，别把海鸟惊跑了。','夜里靠岸的船认不清灯。它们认得声音。'],
    ['风铃挂在上层的木廊。脚下这道风，够把你送到帆叶那么高。','站进上升气流，按住空格。先松开方向键，等越过木廊再往风车飞。按 X 能收翼。'],
    ['七年前，孩子们在图书馆的蓝瓦上画了一幅星图。铃还挂在那儿。','你可以顺着风柱飞过去，也可以贴墙向前跳，抓住墙后按 W 向上爬。']
  ][who-1]
}
export const lastLines=[
  '信的背面还有一行字。「等你听到这声钟，我就能沿着光，找到回家的路。」',
  '洛羽，把三只铃放在一起吧。今晚，整座岛都是灯塔。'
]
export const plumes=['霁雪','星汐','丹霞']
const initial:Setting={wing:0,quality:'auto',sound:.66,music:.467,mute:false,hour:0,sensitivity:1,shake:true,invert:false,guidance:true,stats:false}
export const initialHeading=.0264
export function blank():Save{return {
  charge:0,talked:0,seeds:0,visited:1<<5,complete:false,time:0,trial:0,entered:false,
  checkpoint:{at:[START[0],ground(...START),START[1]],heading:initialHeading}
}}
const prefix='windbell.v2.'
function raw(key:string){try{return JSON.parse(localStorage.getItem(prefix+key)||'null')}catch{return null}}
export function savePart(name:string,value:unknown){
  try{localStorage.setItem(prefix+name,JSON.stringify(value));return true}catch{return false}
}
export function readSettings(){
  const data=raw('settings')
  const s={...initial}
  if(data&&typeof data==='object'){
    for(const k of ['mute','shake','invert','guidance','stats'] as const)if(typeof data[k]==='boolean')s[k]=data[k]
    if(['auto','cinema','high','low'].includes(data.quality))s.quality=data.quality
    for(const k of ['music','sound'] as const)if(Number.isFinite(data[k]))s[k]=clamp(data[k])
    if(Number.isFinite(data.sensitivity))s.sensitivity=clamp(data.sensitivity,.41,1.9)
    if([0,1,2].includes(data.hour))s.hour=data.hour
    if([0,1,2].includes(data.wing))s.wing=data.wing
  }
  return s
}
function readProgress(){
  const p=raw('trip'),d=blank()
  if(!p||typeof p!=='object')return d
  const loc=p.checkpoint
  if(Array.isArray(loc?.at)&&loc.at.length===3&&loc.at.every(Number.isFinite)&&abs(loc.at[0])<90&&
    loc.at[1]>.21&&loc.at[1]<69&&loc.at[2]>=-91&&loc.at[2]<=144&&Number.isFinite(loc.heading))d.checkpoint=loc
  for(const k of ['time','trial'] as const)if(Number.isFinite(p[k])&&p[k]>=0)d[k]=p[k]
  d.charge=(p.charge|0)&7;d.seeds=(p.seeds|0)&65535;d.visited=((p.visited|0)&127)|32;d.talked=(p.talked|0)&15
  d.complete=p.complete===true&&d.charge===7
  d.entered=p.entered===true
  return d
}
export type Focus={x:number;y:number;z:number;label:string;type:'npc'|'bell'|'end'|'seat'|'station'|'course';index:number;prop?:Obstacle}
export class Journal{
  data=readProgress()
  pinned=-1
  override=-1
  saveOK=true
  savedAt=0
  bells:Focus[]
  people:Focus[]
  letters:Array<{x:number;y:number;z:number;name:string}>
  end:Focus
  population:Neighbours
  person(index:number):Focus{return index<4?this.people[index]:this.population.members[index-4]}
  constructor(public city:City){
    this.population=city.population=new Neighbours(city)
    this.bells=notes.map((f,index)=>({x:f.x,y:city.floor(f.x,f.z),z:f.z,label:f.name,type:'bell',index}))
    this.people=cast.map((f,index)=>({x:f.x,y:city.floor(f.x,f.z),z:f.z,label:f.name,type:'npc',index}))
    this.letters=fragments.map(([x,z,name])=>({x,y:city.floor(x,z)+.859,z,name}))
    this.end={x:finale.x,y:city.floor(finale.x,finale.z),z:finale.z,label:finale.name,type:'end',index:0}
  }
  get unlocked(){return !!(this.data.talked&1)||this.data.charge>0}
  get count(){return countBits(this.data.charge)}
  get leafCount(){return countBits(this.data.seeds)}
  get chapter(){return this.data.complete?'风铃屿漫游':this.count===3?'为归船鸣钟':'迟到的回信'}
  get target():Focus|null{
    if(this.pinned>=0){
      const f=POI[this.pinned]
      return {x:f.x,y:this.city.floor(f.x,f.z),z:f.z,type:'station',label:f.name,index:this.pinned}
    }
    if(this.data.complete)return null
    if(!this.unlocked)return this.people[0]
    if(this.data.charge===7)return this.end
    if(this.override>=0&&!(this.data.charge&(1<<this.override)))return this.bells[this.override]
    return this.bells.find((_,i)=>!(this.data.charge&(1<<i)))!
  }
  get task(){
    const f=this.target
    if(!f)return this.leafCount<16?'寻访散落在岛上的风笺':'十六枚风笺已集齐'
    if(f.type==='station')return '前往'+f.label
    if(f.type==='npc')return '穿过白鸥桥，找守钟人尤恩'
    if(f.type==='end')return '去鸣钟台投递回信'
    return '取回'+f.label
  }
  get guide(){
    const f=this.target
    if(!f)return '登上钟塔看日落，或回访已经结识的岛民。'
    if(f.type==='station')return '已标记'+f.label+'。抵达后会继续追踪旅程。'
    if(f.type==='npc')return '守钟人在拱门后的市集等你。沿着山坡的土路，走到桥的另一头。'
    if(f.type==='end')return '沿广场北面的双层石阶上行，把三封回信带到长明钟下。'
    return notes[f.index].hint
  }
  nearby(m:Movement){
    const {x,y,z}=m.p
    if(m.state==='sit')return {type:'seat',index:0,label:'起身',x,y,z} as Focus
    if(!m.safeGround)return null
    const list:Focus[]=[...this.people,this.end,...this.bells.filter(f=>!(this.data.charge&(1<<f.index)))]
    let nearest:Focus|null=null,dist=3.11
    for(const f of list){
      const d=hypot(f.x-x,f.z-z,(f.y-y)*1.04)
      if(d>dist||abs(f.y-y)>2.26)continue
      dist=d;nearest=f
    }
    if(!nearest)for(const b of this.city.near(x,z)){
      if(b.tag!=='seat'||abs(b.top-y)>1.13||gapAt(b,x,z)>1.127)continue
      nearest={x:b.x,y:b.top,z:b.z,type:'seat',label:'坐下休息',index:0,prop:b};break
    }
    if(!nearest){
      let range=2.731
      for(const f of this.population.members){
        const d=hypot(f.x-x,f.z-z,(f.y-y)*1.2)
        if(d>range||abs(f.y-y)>1.481)continue
        if(f.info.stand){
          const front=(x-f.x)*sin(f.yaw)+(z-f.z)*cos(f.yaw)
          if(front<1.23)continue
        }else if(d>1.96)continue
        nearest=f;range=d
      }
    }
    return nearest
  }
  check(m:Movement,onDiscovery:(name:string,letter:boolean)=>void){
    const p=m.p
    for(let i=0;i<POI.length;i++){
      const f=POI[i]
      if(hypot(p.x-f.x,p.z-f.z)>(i===6?5.21:8.92)||abs(p.y-ground(f.x,f.z))>7)continue
      if(this.pinned===i)this.pinned=-1
      if(!(this.data.visited&(1<<i))){
        this.data.visited|=1<<i;this.persist(m)
        onDiscovery(f.name,false)
      }
    }
    for(let i=0;i<this.letters.length;i++){
      if(this.data.seeds&(1<<i))continue
      const f=this.letters[i]
      if(hypot(p.x-f.x,p.z-f.z,p.y+.851-f.y)<1.572){
        this.data.seeds|=1<<i
        this.persist(m);onDiscovery(f.name,true)
      }
    }
    if(this.data.time>this.savedAt+6.331&&m.safeGround)this.persist(m)
  }
  persist(m?:Movement,heading?:number){
    if(m?.safeGround){
      const {x,y,z}=m.p
      this.data.checkpoint={at:[x,y,z],heading:heading??Math.atan2(Math.sin(m.yaw),-Math.cos(m.yaw))}
    }
    this.savedAt=this.data.time
    this.saveOK=savePart('trip',this.data)
    return this.saveOK
  }
}
