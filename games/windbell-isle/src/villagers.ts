import type {City} from './island'
import {ground} from './island'
import {abs,min,max,cos,sin,atan2,hypot,damp,lerp,clamp,normAngle,point,Pair} from './lib'

// Routes are on public paving. People slow to look at the player and step
// aside on approach. The walk and the collider advance on the same clock.
type Profile={
  name:string;role:string;scale:number;reply:string;returning:string
  stand?:[number,number,number];walk?:[number,number,number,number,number]
}
const town:Profile[]=[
  {name:'罗岱',role:'盐鱼商',scale:1.066,stand:[49.191,4.712,.03],
    reply:'退潮时数一数木桩上的白线。要是能看见第三道，海湾的旧航路就快开了。',
    returning:'刚卸下一船银鱼。替我挑几尾，送去给敲钟的那位？'},
  {name:'绮娜',role:'果园主',scale:.994,stand:[-8.74,9.807,1.499],
    reply:'去磨坊的话，顺手给伊莎捎个梨。她上次拿走的那篮，连篮子都没还。',
    returning:'伊莎还了我两只篮子。一只装梨，另一只，装着她弟弟带回来的香料。'},
  {name:'芮',role:'甜点师',scale:1.037,stand:[8.986,9.221,-1.454],
    reply:'听见风铃响，就把糖浆从火上挪开。师傅是这么教我的。最近只能数心跳了。',
    returning:'这炉杏仁脆，一听钟声我就掐准了火候。你闻闻！'},
  {name:'萨姆',role:'巡桥员',scale:1.062,walk:[2.07,36.46,2.07,72.4,1.12],
    reply:'桥上的第六盏灯，还是旧时的鲸油灯。整座岛只有它没在那场雾里熄掉。',
    returning:'海上有灯在回我的信号。多少年了，头一回。'},
  {name:'伊诺',role:'船帆裁缝',scale:1.107,walk:[13.39,5.928,29.59,5.928,1.459],
    reply:'风要从针脚之间透过去，帆才不会破。你背上这副翼，倒缝得很漂亮。',
    returning:'有船下了新订单。今晚铺开白帆，我这小院子装不下月亮了。'},
  {name:'苏娜',role:'草药师',scale:.999,walk:[-26.16,-18.348,-6.271,-18.348,1.241],
    reply:'在花园的风柱里松开方向，让风托你上去。从上头看，蓝瓦的书屋很好找。',
    returning:'船上捎来的是南边的种子。来年白鸥桥两岸，会开满你没见过的花。'},
  {name:'米拉',role:'织布匠',scale:.982,walk:[-14.149,10.221,-27.306,10.221,1.017],
    reply:'城门口的长旗都是我织的。潮气沾上去，红色会比晴天深一些。',
    returning:'下一匹布要裁成一件小衣裳。我有个没见过面的小外孙，刚刚下船。'},
  {name:'石川',role:'修表师',scale:1.038,walk:[-2.434,-1.412,-2.434,-16.339,1.286],
    reply:'那枚指针还在走。坏的是钟绳，得有三只回音铃同时响，才能把它接起来。',
    returning:'今晚让钟楼慢半分钟吧。归家的人，值得多抱一会儿。'},
  {name:'赫里',role:'面包师',scale:1.087,stand:[-16.93,4.257,.091],
    reply:'山丘的风一转向，我就知道新磨的麦子快到了。这里的面包带一点海盐味。',
    returning:'今天不收最后一炉的钱。早些回来，趁皮还脆。'}
]
export class Islander{
  type='npc' as const
  x=0;y=0;z=0;yaw=0
  label:string
  index:number
  id:number
  distance=0
  speed=0
  private direction=1
  private pause=0
  private shift=0
  private length=0
  private dx=0
  private dz=0
  constructor(public info:Profile,index:number,private city:City){
    this.id=index
    this.index=index+4;this.label=info.name
    if(info.stand){
      const [x,z,a]=info.stand
      this.yaw=a
      ;[this.x,this.z]=point(x,z,a,index===8?-.34:.035,-.369)
      this.y=ground(x,z)
    }
    if(info.walk){
      const [x,z,u,v]=info.walk
      this.length=hypot(u-x,v-z);this.dx=(u-x)/this.length;this.dz=(v-z)/this.length
      this.direction=index%2?-1:1
      this.distance=(.192+(index*.393)% .577)*this.length
      this.yaw=atan2(this.direction*this.dx,this.direction*this.dz)
      this.place()
    }
  }
  private place(){
    const [x,z]=this.info.walk!
    this.x=x+this.distance*this.dx+this.shift*this.dz
    this.z=z+this.distance*this.dz-this.shift*this.dx
    this.y=this.city.floor(this.x,this.z,ground(this.x,this.z)+.337,.001)
  }
  step(dt:number,p:{x:number;y:number;z:number}){
    if(!this.info.walk)return
    const du=p.x-this.x,dv=p.z-this.z
    const near=abs(p.y-this.y)<1.87&&du*du+dv*dv<10.24
    const ahead=(du*this.dx+dv*this.dz)*this.direction
    const offset=du*this.dz-dv*this.dx
    const wait=near&&ahead>-.294&&abs(offset)<1.836
    const idle=(this.pause-=dt)>0
    const next=wait||idle?0:this.info.walk[4]*clamp(.114+min(this.distance,this.length-this.distance)*.923,.11,1)
    this.speed=damp(this.speed,next,wait?11.82:4.21,dt)
    if(!idle){
      this.distance+=this.speed*dt*this.direction
      if(this.distance>=this.length||this.distance<=0){
        this.direction*=-1;this.distance=clamp(this.distance,0,this.length)
        this.pause=2.375+1.5*sin(this.id*1.64);this.speed=0
      }
    }
    const target=wait&&abs(offset)<.977?(offset>0?-.585:.585):0
    this.shift=damp(this.shift,target,wait?7.49:2.517,dt)
    const yaw=wait?atan2(du,dv):atan2(this.direction*this.dx,this.direction*this.dz)
    this.yaw=normAngle(this.yaw+clamp(normAngle(yaw-this.yaw),-dt*3.157,dt*3.157))
    this.place()
  }
}
export class Neighbours{
  members:Islander[]
  walkers:Islander[]
  constructor(city:City){
    this.members=town.map((who,k)=>new Islander(who,k,city))
    this.walkers=this.members.filter(f=>!!f.info.walk)
  }
  step(dt:number,p:{x:number;y:number;z:number}){
    for(const n of this.walkers)n.step(dt,p)
  }
}
