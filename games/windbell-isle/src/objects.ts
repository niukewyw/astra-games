import * as T from 'three'
import {Brush,K} from './brush'
import {Light} from './light'
import {C,copperBell,crest,archedFace} from './kit'
import {Actor} from './actor'
import {localLooks} from './workwear'
import {Journal,cast,Focus} from './journey'
import {Movement} from './travel'
import {V,P,TAU,sin,cos,atan2,hypot,abs,clamp,smooth,normAngle,damp} from './lib'

const bronze=0xb1793e, dark=0x283a3f, brass=0xedbb6b
const tints=[0x188778,0xab4732,0x325382]
const glints=[0x8fcdb9,0xffb877,0x8daffb]

function buildStand(b:Brush,c:number){
  b.loft([[-.016,.219,.219],[.058,.216,.216],[.066,.171,.171],[.108,.143,.143],[.156,.095,.095],[.269,.069,.069],
    [.752,.036,.036],[.809,.068,.068],[.845,.057,.057],[.953,.062,.062]],dark,K.metal,32)
  b.torus([0,.062,0],.189,.014,bronze,K.gold,32,[Math.PI/2,0,0])
  for(const [y,r] of [[.129,.129],[.265,.079],[.738,.06],[.829,.077],[.909,.078]]){
    b.cylinder(0,y,0,r,.025,brass,K.gold,24)
  }
  for(const s of [-1,1]){
    b.path([[0,.721,0],[s*.137,.873,0],[s*.362,1.096,0],[s*.443,1.397,0],[s*.388,1.652,0],[s*.198,1.831,0],[0,1.913,0]],.029,bronze,K.gold,10,32,.013)
    b.path([[0,.196,0],[s*.115,.144,0],[s*.141,.211,0],[s*.057,.457,0],[0,.67,0]],.009,bronze,K.gold,8,14)
    b.path([[s*.387,1.125,0],[s*.468,1.328,0],[s*.511,1.646,0],[s*.403,1.793,0],[s*.326,1.748,0],[s*.363,1.727,0]],.014,brass,K.gold,7,27,.006)
    b.pole([s*.488,1.549,0],[s*.512,1.527,-.113],.011,.011,brass,K.gold)
    for(let i=0;i<3;i++){
      const low=.95+i*.083,high=1.467,xx=s*(.475+i*.029)
      b.pole([xx,1.528,-.1],[xx,high,-.106],.004,.004,dark,K.metal)
      b.pole([xx,high,-.106],[xx,low,-.106],.008,.008,i%2?brass:bronze,K.gold)
    }
    b.torus([s*.48,1.565,-.009],.041,.008,brass,K.gold,16)
    b.orb([s*.48,1.565,-.009],[.033,.042,.019],c,K.crystal,1)
  }
  b.torus([0,1.394,0],.414,.009,brass,K.gold,52,[0,0,0],[1,1.169,1])
  b.pole([0,1.77,0],[0,2.071,0],.019,.007,brass,K.gold)
  for(const s of [-1,1])b.orb([0,1.958,0],[.015,.097,.014],brass,K.gold,1,[0,0,s*.642])
  b.orb([0,2.076,0],[.029,.057,.029],c,K.crystal,2)
}
function buildBell(b:Brush,i:number){
  copperBell(b,0,-.27,0,.366)
  const c=tints[i]
  for(const s of [-1,1]){
    b.torus([s*.035,-.044,0],.039,.012,c,K.cloth,21,[0,.674*s,0],[1,.67,1])
    b.path([[0,-.076,0],[s*.109,-.087,-.062],[s*.193,-.322,-.127],[s*.256,-.672,-.103]],.016,c,K.cloth,7,15,.009)
    b.orb([s*.256,-.682,-.103],[.015,.023,.016],brass,K.gold,1)
  }
}
function postBox(b:Brush){
  // Lacquered oak and green copper, raised lettering and a separate lid.
  b.loft([[0,.36,.36],[.11,.354,.354],[.139,.308,.308],[.221,.284,.284],[.25,.226,.226],[.63,.201,.201],
    [.71,.318,.318],[.766,.353,.353]],0x36615c,K.metal,36)
  for(const [y,r] of [[.105,.343],[.239,.252],[.29,.235],[.643,.231],[.762,.336]]){
    b.torus([0,y,0],r,.016,bronze,K.gold,36,[Math.PI/2,0,0])
  }
  b.box([0,1.08,0],[.722,.642,.484],0x7e4028,K.wood)
  b.box([0,1.076,.241],[.586,.535,.045],0x184745,K.metal)
  b.box([0,1.237,.275],[.488,.072,.034],0x170b0b,K.plain)
  b.box([0,1.277,.293],[.519,.035,.098],bronze,K.gold,[.201,0,0])
  for(const x of [-.334,.334]){
    b.box([x,1.083,.252],[.04,.597,.039],bronze,K.gold)
    for(let h=0;h<4;h++)b.orb([x,.814+h*.162,.277],[.014,.014,.007],brass,K.gold)
  }
  for(const yy of [.767,1.381]){
    b.box([0,yy,0],[.795,.083,.551],0x293b3d,K.metal)
    b.box([0,yy+.036,0],[.809,.014,.572],bronze,K.gold)
  }
  b.torus([0,.994,.273],.135,.009,C.gold,K.gold,42)
  crest(b,0,.976,.283,.201,brass)
  b.local([0,1.404,0],[Math.PI/2,0,0],[1,1,1],()=>{
    b.cylinder(0,-.292,0,.348,.584,0x2c5851,K.metal,42)
    for(const y of [-.319,-.176,.162,.294])b.cylinder(0,y,0,.358,.021,bronze,K.gold,46)
  })
  b.box([0,1.261,.3],[.744,.232,.046],0x274845,K.metal)
  b.box([0,1.239,.33],[.539,.067,.018],0x1a0f07)
  b.box([0,1.288,.353],[.567,.027,.087],brass,K.gold,[.281,0,0])
  b.torus([0,1.539,.344],.106,.01,brass,K.gold,32)
  crest(b,0,1.522,.349,.148,brass)
  b.pole([0,1.743,0],[0,1.877,0],.038,.021,bronze,K.gold)
  b.orb([0,1.846,0],[.053,.071,.053],brass,K.gold,2)
}
function paper(b:Brush){
  b.box([0,0,0],[.289,.183,.021],0xffebbe,K.cloth)
  for(const s of [-1,1]){
    const z=s*.012
    b.face([-.144,.086,z],[0,-.028,s*.023],[.144,.086,z],0xffedc9,K.plain)
    b.beam([-.142,.085,z],[0,-.026,s*.024],.006,.002,bronze,K.gold)
    b.beam([.142,.085,z],[0,-.026,s*.024],.006,.002,bronze,K.gold)
    b.orb([0,-.026,s*.023],[.024,.025,.009],0xb52b17,K.leather,1)
    b.torus([0,-.026,s*.032],.015,.0025,brass,K.gold,12)
  }
  b.torus([0,0,0],.242,.003,brass,K.gold,36)
  b.orb([0,.239,0],[.015,.026,.015],0xffdb97,K.sparkle,1)
}

export class Objects{
  actors:Actor[]=[]
  letters:T.Mesh[]=[]
  chimes:T.Mesh[]=[]
  mail:T.Mesh
  talk=-1
  private time=0
  constructor(scene:T.Scene,light:Light,public j:Journal){
    const stand=new Brush('Patina and hammered brass')
    for(const f of j.bells){
      const a=[-.467,1.168,.054][f.index]
      stand.push(f.x,f.y,f.z,a,1,()=>buildStand(stand,glints[f.index]))
      const chime=new Brush('Chime')
      buildBell(chime,f.index)
      const mesh=chime.finish(scene,light.mat,false)
      mesh.layers.enable(2)
      mesh.position.set(f.x,f.y+1.778,f.z);mesh.rotation.y=a
      this.chimes.push(mesh)
    }
    stand.finish(scene,light.mat)
    const mail=new Brush('Homeward post')
    postBox(mail)
    this.mail=mail.finish(scene,light.mat)
    const {x,y,z}=j.end
    this.mail.position.set(x,y,z)
    j.city.box(x,z,.74,.5,y+1.83,0,'mailbox',y-.09)
    const note=new Brush('Sealed letter')
    paper(note)
    const frame=note.geometry()
    this.letters=j.letters.map(f=>{
      const mesh=new T.Mesh(frame,light.mat)
      mesh.position.set(f.x,f.y,f.z)
      mesh.layers.set(1);mesh.layers.enable(2);scene.add(mesh);return mesh
    })
    this.actors=j.people.map((f,i)=>{
      const actor=new Actor(scene,light,cast[i].style)
      actor.root.position.set(f.x,f.y,f.z)
      actor.root.rotation.y=cast[i].yaw
      j.city.circle(f.x,f.z,.274,f.y+actor.height-.065,'person',0,f.y+.033)
      return actor
    })
    for(const f of j.population.members){
      const look=localLooks[f.id]
      const actor=new Actor(scene,light,look.style,look,f.info.scale)
      actor.root.position.set(f.x,f.y,f.z)
      actor.root.rotation.y=f.yaw
      this.actors.push(actor)
    }
  }
  tick(dt:number,t:number,m:Movement,eye:T.Vector3,gesture=0,speech=0){
    this.time=t
    this.chimes.forEach((obj,i)=>{
      obj.visible=!(this.j.data.charge&(1<<i))
      obj.rotation.z=sin(t*2.482+i)*(.043+.072*sin(t*.827+i))
      obj.rotation.x=sin(t*1.929+i)*.039
    })
    this.letters.forEach((obj,i)=>{
      const visible=!(this.j.data.seeds&(1<<i))&&eye.distanceToSquared(obj.position)<42*42
      obj.visible=visible
      if(visible){
        obj.rotation.set(.117+.24*cos(i+t*1.657),t*.714+i,.13*sin(i*1.782+t))
        obj.position.y=this.j.letters[i].y+.078*cos(1.846*t+i)
      }
    })
    this.actors.forEach((actor,i)=>{
      const local=this.j.population.members[i-4]
      const root=actor.root,who=local||cast[i],f=this.j.person(i),isTalking=i===this.talk
      if(local)root.position.set(f.x,f.y,f.z)
      const d=hypot(f.x-m.p.x,f.z-m.p.z,f.y-m.p.y)
      root.visible=eye.distanceToSquared(root.position)<(local?36*36:46*46)
      if(!isTalking){
        const v=V(m.p.x-eye.x,m.p.y+1.219-eye.y,m.p.z-eye.z)
        const q=V(f.x-eye.x,f.y+actor.height*.671-eye.y,f.z-eye.z)
        const u=v.dot(q)/Math.max(.034,v.lengthSq())
        if(u>-.041&&u<.971&&q.sub(v.multiplyScalar(u)).length()<.711)root.visible=false
      }
      if(!root.visible)return
      const head=atan2(m.p.x-f.x,m.p.z-f.z),attention=1-smooth(4.2,8.02,d)
      const angle=normAngle(head-who.yaw)
      const turn=local?(local.info.stand?clamp(angle,-.713,.713):angle*(1.-smooth(.02,.56,local.speed))):angle
      const desired=isTalking?head:who.yaw+turn*attention
      root.rotation.y+=normAngle(desired-root.rotation.y)*(isTalking?1:1-Math.exp(-dt*3.17))
      const wave=!local&&!isTalking&&d<7.79&&d>4.103&&!(this.j.data.talked&(1<<i))
      const vendor=local?.info.stand
      const sort=vendor?.452+.441*cos(t*1.572+i*2.111):0
      actor.pose(dt,t,{state:wave?'wave':'ground',speed:isTalking?0:(local?.speed||0),vertical:0,bank:0,city:vendor?undefined:this.j.city,wind:1.1,
        look:clamp(normAngle(head-root.rotation.y)*attention,-.671,.671),gesture:isTalking?gesture:sort,speech:isTalking?speech:0})
    })
  }
}
