import {City,POI,DRAFTS,land,ground,trail,paved} from './island'
import type {World} from './world'
import {Pair,TAU,V,clamp,round,sin,cos,atan2,lerp,min,max,abs,hypot,noise,rng} from './lib'

type Pen=CanvasRenderingContext2D
const width=240,top=-90,unit=4
const size=width*unit
const fromX=(x:number)=>x+width*.5
const fromZ=(z:number)=>z-top
function dot(ctx:Pen,x:number,y:number,r:number,c:string){
  ctx.fillStyle=c;ctx.beginPath();ctx.arc(x,y,r,0,TAU);ctx.fill()
}
function path(ctx:Pen,points:Pair[],ink:string,w=0){
  ctx.beginPath();ctx.moveTo(...points[0])
  for(let i=1;i<points.length;i++)ctx.lineTo(...points[i])
  if(w){ctx.strokeStyle=ink;ctx.lineWidth=w;ctx.stroke()}
  else{ctx.fillStyle=ink;ctx.closePath();ctx.fill()}
}
function parchment(city:City){
  const canvas=document.createElement('canvas')
  canvas.width=canvas.height=size
  const dc=canvas.getContext('2d',{alpha:false,willReadFrequently:true})!
  const tex=dc.createImageData(size,size),px=tex.data
  const grain=rng(321)
  for(let j=0;j<size;j++)for(let i=0;i<size;i++){
    const x=(i+.5)/unit-width*.5,z=(j+.5)/unit+top
    const n=(j*size+i)*4,h=land(x,z),w=ground(x,z)
    let r=23,g=57,b=67
    const wave=noise(x*.123+z*.21,z*.413)
    const tone=(grain()-.5)*9+(noise(x*.17,z*.31)-.5)*16
    if(w>=.12){
      const road=paved(x,z)
      r=91+wave*6+h*.8;g=125+h*.984;b=99+h*.654
      r=lerp(r,189,road);g=lerp(g,169,road);b=lerp(b,128,road)
      if(w>h+.003&&x>40){r=162;g=123;b=84}
      else if(x>.1?x<3.8:abs(x)<3.8){
        if(z>31&&z<82){r=196;g=182;b=151}
      }
      if(h<1&&w===h){r=194;g=177;b=143}
      if(land(x-.66,z-.66)<h-.413){r+=15;g+=12;b+=4}
      if(land(x+1,z+1)<h-.679){r-=24;g-=29;b-=14}
    }else{
      const a=clamp((h+4.7)/4.86)
      r+=41*a;g+=61*a;b+=48*a
      if(a>.766||a>.03&&Math.floor(a*28)%9===0){r+=31;g+=29;b+=24}
    }
    px[n]=r+tone;px[n+1]=g+tone;px[n+2]=b+tone;px[n+3]=255
  }
  dc.putImageData(tex,0,0)
  dc.setTransform(unit,0,0,unit,unit*width*.5,-top*unit)
  dc.lineCap='round';dc.lineJoin='round'
  for(let i=0;i<670;i++){
    const x=grain()*width-width/2,z=grain()*width+top
    if(ground(x,z)>-3.7)continue
    const d=grain()*1.7+.6
    path(dc,[[x-d,z-.17],[x,z+.19],[x+d,z-.19]],'#dfd09928',.18)
  }
  for(const o of city.all){
    dc.save()
    dc.translate(o.x,o.z);dc.rotate(-atan2(o.s,o.c))
    const {w,d,tag}=o
    if(['house','market','arch','wall','gate','abbey','clock','canopy'].includes(tag)){
      const tile=tag==='house'?(grain()>.38?'#aa6947':'#587879'):tag==='market'||tag==='canopy'?'#c59756':'#95846a'
      dc.fillStyle='#102d35a6';dc.fillRect(-w+.79,-d+.87,w*2,d*2)
      dc.fillStyle=tile;dc.fillRect(-w,-d,w*2,d*2)
      dc.strokeStyle='#4d4e39';dc.lineWidth=.25;dc.strokeRect(-w,-d,w*2,d*2)
      dc.fillStyle='#ffde9a4f';dc.fillRect(-w,-d,w,d*2)
      if(tag==='house'){
        path(dc,[[-w,-d],[0,-d+1],[w,-d]],'#ffd89a73')
        path(dc,[[0,-d+1],[0,d-.91]],'#462c2096',.31)
      }
    }else if(['tree','mill','turret','watchtower','lantern','basin'].includes(tag)){
      const tree=tag==='tree',r=tree?1.658:w,ink=tree?'#4a6950':tag==='mill'?'#b8805d':'#69898b'
      dot(dc,.46,.64,r*1.06,'#1b34397d');dot(dc,0,0,r,ink);dot(dc,-.18,-.27,r*.69,'#fff4c82b')
      if(tag==='mill'){
        for(const a of [-.629,.942])path(dc,[[-cos(a)*4.96,-sin(a)*4.96],[cos(a)*5,sin(a)*5]],'#ffefbf',.84)
      }
    }
    dc.restore()
  }
  for(let j=0;j<2;j++)for(let i=0;i<26;i++){
    const a=i*10-width*.5
    path(dc,j===0?[[a,top],[a,top+width]]:[[a*2,i*10+top],[width*.5,i*10+top]],'#fbe0ab11',.176)
  }
  return canvas
}
function fit(w:number,h:number){
  const s=min(w/154,h/222)
  return {x:w*.5,y:h*.464-s*24,s}
}
function pointer(dc:Pen,x:number,z:number,a:number,u:number,arrow=false){
  dc.save();dc.translate(x,z);dc.rotate(a)
  if(arrow){
    path(dc,[[0,-u],[u*.787,u*.857],[0,u*.502],[-.787*u,u*.857]],'#fbce75')
  }else{
    dc.fillStyle='#f5f7cc32';dc.beginPath();dc.moveTo(0,0);dc.arc(0,0,u*3.49,-2.276,-.865);dc.closePath();dc.fill()
    path(dc,[[0,-u*1.37],[u,u],[0,u*.618],[-u,u]],'#1b3035')
    path(dc,[[0,-u*1.107],[u*.718,u*.74],[0,u*.387],[-u*.718,u*.74]],'#fffce4')
  }
  dc.restore()
}
export class Chart{
  private image:HTMLCanvasElement
  private tiny:Pen
  private last=0
  constructor(public w:World){
    this.image=parchment(w.city)
    this.tiny=(document.querySelector('#radar') as HTMLCanvasElement).getContext('2d',{alpha:false,willReadFrequently:true})!
    this.miniature(0,true)
    // Rasterize the chart under the loading screen, before the first stride.
    this.tiny.getImageData(0,0,1,1)
  }
  private paint(dc:Pen,ox:number,oy:number,s:number,full:boolean){
    const {m,j,rig}=this.w
    const {width:W,height:H}=dc.canvas
    dc.setTransform(1,0,0,1,0,0)
    const u=full?W*.011:11
    dc.fillStyle='#153641';dc.fillRect(0,0,W,H)
    dc.imageSmoothingQuality='high';dc.drawImage(this.image,ox-width*.5*s,oy+top*s,width*s,width*s)
    const pt=(x:number,z:number):Pair=>[ox+s*x,oy+s*z]
    for(const a of DRAFTS){
      const [x,y]=pt(a.x,a.z)
      dot(dc,x,y,u*1.17,'#184d59');dot(dc,x,y,u*.827,'#98ede5')
      dot(dc,x,y,u*.428,'#1d6874')
    }
    if(!full){
      for(const f of j.people)dot(dc,...pt(f.x,f.z),3.57,'#f8e7bf')
      for(let i=0;i<j.letters.length;i++)if(!(j.data.seeds&(1<<i)))dot(dc,...pt(j.letters[i].x,j.letters[i].z),2.67,'#e5e5bd')
    }
    const [cx,cy]=pt(m.p.x,m.p.z)
    const goal=j.target
    if(goal){
      const [gx,gy]=pt(goal.x,goal.z),dx=gx-cx,dy=gy-cy,d=hypot(dx,dy)
      const r=full?1:min(1,W*.43/max(1,d)),x=cx+dx*r,y=cy+dy*r
      if(full||d<W*.25){
        dc.setLineDash([u*.69,u*.51]);path(dc,[[cx,cy],[x,y]],'#ffedb7bb',u*.226);dc.setLineDash([])
      }
      if(r<1)pointer(dc,x,y,atan2(dx,-dy),u,true)
      else{
        dc.save();dc.translate(x,y);dc.rotate(Math.PI/4)
        dc.fillStyle='#19343b';dc.fillRect(-u,-u,u*2,u*2)
        dc.fillStyle='#ffd475';dc.fillRect(-u*.728,-u*.728,u*1.456,u*1.456);dc.restore()
      }
    }
    pointer(dc,cx,cy,rig.heading,u*(full?1.48:1.58))
    if(full){
      const x=W*.091,y=W*.109
      dc.textAlign='center';dc.fillStyle='#fae4b9';dc.font='bold '+u*2.71+'px Georgia';dc.fillText('N',x,y-3.6*u)
      for(let i=0;i<4;i++){
        dc.save();dc.translate(x,y);dc.rotate(Math.PI*i/2)
        path(dc,[[0,-u*(i%2?2.14:2.77)],[u*.71,0],[0,0]],'#eac482')
        path(dc,[[0,-u*(i%2?2.14:2.77)],[-u*.71,0],[0,0]],'#f4deac7a')
        dc.restore()
      }
    }
  }
  miniature(now:number,force=false){
    if(now-this.last<.066&&!force)return
    this.last=now
    const p=this.w.m.p,s=5.84
    this.paint(this.tiny,160-p.x*s,160-p.z*s,s,false)
  }
  large(){
    const canvas=document.querySelector<HTMLCanvasElement>('.atlas canvas')
    if(!canvas)return
    const w=canvas.clientWidth,h=canvas.clientHeight
    canvas.width=round(w*2);canvas.height=round(h*2)
    const {x,y,s}=fit(w,h)
    this.paint(canvas.getContext('2d')!,x*2,y*2,s*2,true)
    const sign=canvas.parentElement!.querySelectorAll<HTMLElement>('.poi')
    sign.forEach((el,i)=>{
      const a=POI[i]
      const px=x+a.x*s,py=y+a.z*s
      el.style.left=clamp(px,23,w-23)+'px';el.style.top=clamp(py,26,h-48)+'px'
    })
  }
}
