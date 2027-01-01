import {Brush,K} from './brush'
import {C,archedFace,faceArch,flowerbox,lantern,crest} from './kit'
import {trailing,leaflet,bloom} from './botany'
import {sin,cos,abs,min,max,floor,rng,TAU,tint,tone,lerp,clamp,P} from './lib'
const pi=Math.PI
const iron=0x2c3130, oldBrass=0xa37639
const PAINT=[0xfff0c8,0x6d4a31,0x815238,0x435145,0x693120,0xbaa77b]
function muralGlass(b:Brush,w:number,h:number,arch:boolean,room:number,seed:number){
  // UV on the entire light opening, independent of the individual lead panes.
  const payload=(room*57+26)<<16|(seed%255)<<8|((seed>>5)%251)
  const pane=(x:number,y:number)=>b.vertex([x,y,.048],[0,0,1],payload,K.interior,1,.5+x/w,y/h)
  const spring=arch?h-w*.5:h
  const a=pane(-w*.5,0)
  pane(w*.5,0);pane(w*.5,spring);pane(-w*.5,spring)
  b.indices.push(a,a+1,a+2,a,a+2,a+3)
  if(arch){
    const q=pane(0,spring-.003)
    for(let j=0;j<=22;j++){
      const u=pi*j/22
      const n=pane(w*.5*cos(u),spring+w*.5*sin(u))
      if(j)b.indices.push(q,n-1,n)
    }
  }
}
function sash(b:Brush,side:number,w:number,h:number,col:number,opening:number){
  const panel=w*.397,hinge=w*.5+.118
  b.push(side*hinge,.027,.077,opening*side,1,()=>{
    const x=side*panel*.5
    const wood=tint(col,C.wood,.157)
    b.box([x,h*.5,0],[panel,h,.065],wood,K.wood)
    b.detail(1,()=>{
      for(let i=0;i<3;i++){
        const t=(i+.5)/3
        b.box([side*t*panel,h*.497,.034],[panel*.316,h-.018,.027],tone(wood,.918+.081*sin(i*3.73)),K.wood)
      }
      for(const y of [h*.133,h*.866]){
        b.box([x,y,.054],[panel+.022,.066,.04],tone(wood,.768),K.wood)
        b.box([x*.673,y,.081],[panel*.762,.037,.019],iron,K.metal)
      }
      b.beam([side*.047,h*.178,.064],[side*(panel-.047),h*.831,.064],.052,.024,tone(wood,.874))
    })
    b.detail(2,()=>{
      for(const y of [h*.133,h*.866]){
        b.cylinder(0,y-.053,.059,.021,.106,iron,K.metal,9)
        for(const f of [.091,.591])b.orb([side*panel*f,y,.096],[.011,.01,.008],oldBrass,K.metal,0)
      }
    })
  })
}
export function windowPane(b:Brush,x:number,y:number,z:number,w:number,h:number,accent:number,detail:number,plant=0){
  const [u,t,v]=b.transform([x,y,z])
  const seed=1+Math.abs(Math.round(u*17203+t*37791+v*8679))
  const rand=rng(seed)
  const top=detail>1
  const trim=tint(0x39251b,0xa4835b,rand()*.584)
  const frame=detail===0?0x765039:PAINT[floor(rand()*PAINT.length)]
  const arch=top&&h>w
  const room=t>12.891?rand()>.391?0:3:rand()>.672?2:rand()>.581?3:1
  const sill=h-(arch?w*.5:0),post=.073
  const c=tint(accent,C.wood,rand()*.401)
  const colonial=rand()>.628,plain=rand()>.571
  const pale=rand()>.617
  const paneColor=tint(frame,trim,.33)
  const glaze=rand()*.574
  b.push(x,y,z,0,1,()=>{
    muralGlass(b,w,h,arch,room,seed)
    if(arch){
      faceArch(b,0,sill,.056,w*.5,post,.164,trim,K.wood,18)
      b.detail(1,()=>{
        faceArch(b,0,sill,.096,w*.5-.016,.024,.076,frame,K.wood,20)
        // Fanlight over the transom.
        for(const m of [-1,1]){
          b.beam([0,sill,.091],[m*w*.345,sill+w*.347,.091],.027,.044,paneColor)
          if(!plain)b.beam([m*.104,sill+.045,.093],[m*.217,sill+w*.401,.093],.018,.028,paneColor)
        }
      })
    }else{
      b.box([0,h+.036,.042],[w+.154,.091,.174],trim,K.wood)
      if(h>1.1)b.detail(1,()=>b.box([0,h+.096,.053],[w+.264,.057,.215],tone(trim,1.11),K.wood))
    }
    for(const k of [-1,1]){
      b.box([k*(w+post)*.5,sill*.5,.048],[post,sill,.181],trim,K.wood)
      b.detail(1,()=>b.box([k*(w*.5-.01),sill*.5,.091],[.036,sill,.04],frame,K.wood))
    }
    b.box([0,sill*.5,.096],[.049,sill+.012,.061],paneColor,K.wood)
    if(arch)b.box([0,sill,.112],[w,.061,.087],trim,K.wood)
    b.box([0,-.051,.124],[w+.327,.108,.309],pale?0xbbac92:tone(trim,1.171),pale?K.stone:K.wood)
    const rows=h<1?1:arch?2:3
    for(let g=1;g<=rows;g++)b.box([0,sill*g/(rows+1),.093],[w,.025,.056],paneColor,K.wood)
    b.detail(1,()=>{
      if(colonial||w>1.069)for(const k of [-1,1])b.box([k*w*.257,sill*.5,.082],[.019,sill,.034],paneColor,K.wood)
      for(const side of [-1,1]){
        b.box([side*w*.352,-.14,.098],[.073,.128,.167],tone(trim,.815),K.wood)
        b.beam([side*w*.352,-.184,.057],[side*w*.352,-.061,.224],.039,.052,trim)
      }
      b.box([0,-.006,.197],[w+.424,.03,.231],tone(trim,1.266),K.wood)
    })
    if(top||h>1.2&&!plain){
      const swivel=glaze*.371
      for(const s of [-1,1])sash(b,s,w,sill,c,-swivel-(s>0?.061:0))
    }
    if(plant)b.detail(1,()=>flowerbox(b,0,.087,.341,w+.232,plant+seed))
  })
}
export function door(b:Brush,z:number,accent:number){
  const [x,y,t]=b.transform([0,0,z])
  const seed=Math.abs(Math.round(x*17223+y*17431+t*36505))
  const rand=rng(seed)
  const finish=tint(accent,0x504029,.318)
  const trim=0x48362b
  b.push(0,.016,z,0,1,()=>{
    archedFace(b,0,.017,0,1.532,2.803,trim,K.wood,true)
    // Inset panels, broad stone threshold and a leaded fanlight.
    for(const side of [-1,1]){
      b.box([side*.373,.984,.058],[.716,1.898,.094],finish,K.wood)
      for(let i=0;i<2;i++){
        const yy=i===0?.492:1.432
        b.box([side*.372,yy,.11],[.558,.714,.051],tone(finish,.841),K.wood)
        b.detail(1,()=>{
          b.box([side*.372,yy,.121],[.489,.653,.057],tone(finish,1.089),K.wood)
          for(const k of [-1,1]){
            b.box([side*.374,yy+.361*k,.128],[.576,.031,.043],tone(finish,1.186),K.wood)
            b.box([side*.374+.274*k,yy,.129],[.036,.743,.041],tone(finish,.823),K.wood)
          }
        })
      }
      for(const h of [.254,1.683]){
        b.box([side*.598,h,.163],[.392,.063,.034],iron,K.metal)
        b.pole([side*.461,h,.185],[side*.283,h,.181],.029,.008,iron,K.metal,7)
        b.detail(2,()=>{
          for(let j=0;j<3;j++)b.orb([side*(.462+j*.118),h,.187],[.015,.016,.009],0x747062,K.metal,1)
        })
      }
      b.box([side*.127,.993,.126],[.123,.217,.038],oldBrass,K.gold)
      b.orb([side*.126,1.041,.169],[.047,.046,.044],C.bronze,K.gold,2)
      b.torus([side*.126,.984,.212],.076,.011,C.bronze,K.gold,19)
      b.cylinder(side*.837,.029,.069,.138,.258,0x99866e,K.stone,18)
    }
    b.box([0,1.973,.089],[1.56,.137,.175],trim,K.wood)
    b.box([0,.046,.221],[1.821,.122,.643],0xcabda2,K.stone)
    faceArch(b,0,2.075,.091,.702,.073,.163,trim,K.wood,28)
    if(rand()>.448){
      b.detail(1,()=>{
        for(let i=0;i<16;i++){
          const q=(j:number):P=>[.707*cos(j*pi/16),2.044+.712*sin(j*pi/16),.076]
          b.face([0,2.039,.076],q(i),q(i+1),0x23443e,K.window)
          if(i%4===0)b.pole([0,2.049,.091],q(i),.024,.014,C.bronze,K.metal,8)
        }
      })
      b.torus([0,2.141,.141],.247,.022,C.bronze,K.gold,29)
    }else crest(b,0,2.306,.114,.483)
    b.box([1.162,2.59,.231],[.093,.078,.557],trim,K.wood)
    b.beam([1.162,2.306,.069],[1.162,2.568,.341],.056,.057,iron,K.metal)
    b.detail(1,()=>lantern(b,1.162,1.907,.485,.795))
  })
}
function brackets(b:Brush,w:number,c:number){
  for(const s of [-1,1])b.push(s*w*.381,0,0,0,1,()=>{
    b.box([0,-.314,.072],[.159,.798,.154],c,K.wood)
    b.beam([0,-.559,.126],[0,-.112,.774],.126,.136,c)
    b.pole([-.096,-.283,.489],[.096,-.283,.489],.037,.037,iron,K.metal)
  })
}
export function balcony(b:Brush,x:number,y:number,z:number,w:number,style:number,seed:number){
  b.push(x,y,z,0,1,()=>{
    const trim=style?0x754532:0x383a39
    const kind=style?K.wood:K.metal
    b.box([0,-.112,.357],[w+.143,.223,.831],0x77513b,K.wood)
    b.box([0,-.033,.418],[w+.263,.093,.911],0x986744,K.wood)
    brackets(b,w,0x70432d)
    for(const s of [-1,1]){
      b.box([s*w*.5,.484,.824],[.076,1.022,.087],trim,kind)
      b.box([s*w*.5,.956,.426],[.083,.083,.832],trim,kind)
      for(let j=1;j<4;j++)b.box([s*w*.5,.452,j*.212],[.037,.883,.031],trim,kind)
      b.orb([s*w*.5,1.027,.824],[.064,.071,.066],oldBrass,K.gold,1)
    }
    const n=Math.ceil(w/.208)
    for(const h of [.144,.946])b.box([0,h,.826],[w+.118,.075,.091],trim,kind)
    for(let j=0;j<n;j++){
      const xx=w*(j/n-.5)
      b.pole([xx,.096,.826],[xx,.911,.826],.022,.014,trim,kind,6)
      if(j%2===0)b.detail(2,()=>{
        b.path([[xx,.821,.821],[xx+.097,.767,.813],[xx+.176,.891,.815],[xx+.127,.529,.814],[xx+.029,.326,.822],[xx+.093,.216,.83],[xx+.189,.282,.834]],.011,trim,kind,5,15)
      })
    }
    b.detail(1,()=>{
      flowerbox(b,-.216*w,.831,.977,w*.404,seed)
      if(style)flowerbox(b,.31*w,.831,.958,w*.274,seed+11)
      else for(let i=0;i<4;i++)trailing(b,[(.116+i*.093)*w,1.02,.905],.579+i*.211,seed+i,true)
    })
  })
}

export function downspout(b:Brush,x:number,y:number,z:number,a:number,c:number){
  b.push(x,0,z,a,1,()=>{
    const height=y-.462
    b.pole([0,.327,.236],[0,height-.36,.236],.065,.06,c,K.metal,12)
    b.path([[0,height-.381,.236],[0,height-.218,.261],[0,height-.061,.453],[0,height+.043,.508]],.065,c,K.metal,9,12,.081)
    b.path([[0,.336,.236],[0,.261,.245],[0,.162,.312],[0,.138,.398]],.065,c,K.metal,9,9,.079)
    for(let h=.591;h<height-.297;h+=1.879){
      b.cylinder(0,h,.236,.077,.046,0x795c3e,K.metal,14)
      b.box([0,h,.109],[.113,.056,.151],iron,K.metal)
    }
  })
}
