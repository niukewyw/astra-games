// Longlight astronomical dial. Four cast rims share a single time source.
// Height is measured from the central axle, depth from the tower face.
import {Brush,K} from './brush'
import {C} from './kit'
import {P,TAU,cos,sin,rng} from './lib'
const ink=0x2c2731,brass=0xcf9348,bronze=0xa56d34
const gilded=0xf7c577,onyx=0x1f3a50,ivory=0xffedbf
const numerals=['XII','I','II','III','IIII','V','VI','VII','VIII','IX','X','XI']

function number(b:Brush,i:number){
  const letters=numerals[i],widths:number[]=Array.from(letters,c=>c==='I'?.141:.289)
  let x=-(widths.reduce((a,b)=>a+b)+.041*(letters.length-1))*.5
  const h=.254
  for(let j=0;j<letters.length;j++){
    const w=widths[j],u=x+w*.5
    const stroke=(x0:number,y0:number,x1:number,y1:number,t:number)=>{
      b.beam([x0,2.415+y0,.314],[x1,2.415+y1,.314],t,.053,ink,K.wood)
    }
    if(letters[j]==='I'){
      stroke(u,-h,u,h,.079)
      for(const d of [-1,1])stroke(x,d*h,x+w,d*h,.044)
    }else{
      const xx=w*.444
      if(letters[j]==='V'){
        stroke(u-xx,h,u+.006,-h,.079)
        stroke(u+xx,h,u,-h,.046)
      }else{
        stroke(u-xx,h,u+xx,-h,.079)
        stroke(u+xx,h,u-xx,-h,.043)
        for(const d of [-1,1])stroke(u+d*xx-.061,-h,u+d*xx+.061,-h,.034)
      }
      for(const d of [-1,1])stroke(u+d*xx-.061,h,u+d*xx+.061,h,.034)
    }
    x+=w+.041
  }
}
function rose(b:Brush,y:number,z:number,r:number){
  // A repoussé compass with alternate satin and polished facets.
  const tip:P=[0,y,z+.039]
  const p=(j:number):P=>{
    const angle=j*TAU/16,f=j%2?.283:j%4?.704:1
    return [r*f*sin(angle),y+r*f*cos(angle),z]
  }
  for(let j=0;j<16;j++)b.face(p(j),p(j+1),tip,j%2?gilded:bronze,K.gilt)
}
export function dial(b:Brush){
  const plate=(z:number,t:number,r:number,s:number,c:number,k:K)=>{
    b.pole([0,0,z],[0,0,z+t],r,s,c,k,84)
  }
  plate(-.723,.721,3.704,3.697,C.beam,K.wood)
  plate(0,.093,3.606,3.53,bronze,K.gold)
  plate(.08,.078,3.498,3.459,onyx,K.metal)
  plate(.154,.062,3.134,3.092,brass,K.gold)
  plate(.204,.069,2.986,2.982,ivory,K.opal)
  plate(.273,.021,2.043,2.016,0x277080,K.opal)
  for(const [r,t,z,c] of [[3.621,.081,.061,brass],[3.459,.041,.156,gilded],[3.053,.079,.217,gilded],
    [2.747,.024,.279,bronze],[2.067,.032,.283,bronze],[1.971,.051,.307,brass],[1.87,.014,.318,gilded],[1.487,.027,.308,brass]]){
    b.torus([0,0,z],r,t,c,K.gilt,88)
  }
  // The scale is cut into the dial. Each hour sits on a brass stud.
  for(let i=0;i<60;i++)b.local([0,0,0],[0,0,-i*TAU/60],[1,1,1],()=>{
    b.box([0,2.853,.302],[i%5===0?.083:.037,.144,.031],ink,K.wood)
    if(i%5){
      if(i%5===2||i%5===3)b.box([0,3.279,.196],[.056,.057,.056],brass,K.gilt,[0,0,.7854])
      return
    }
    number(b,i/5)
    if(i%15===0)rose(b,3.279,.214,.22)
    else b.box([0,3.27,.186],[.159,.159,.078],gilded,K.gilt,[0,0,.7854])
    b.face([0,1.824,.309],[-.058,1.549,.309],[.058,1.549,.309],brass,K.gilt)
    b.face([0,1.889,.306],[-.059,1.657,.306],[.059,1.657,.306],gilded,K.gilt)
    for(const side of [-1,1]){
      b.path([[0,3.257,.201],[side*.267,3.165,.199],[side*.598,3.342,.199],[side*.853,3.169,.2]],
        .0172,brass,K.gilt,4,8)
    }
  })
  // The inner dial carries a meridian and a tilted ecliptic.
  b.torus([0,0,.317],1.428,.022,gilded,K.gilt,64,[0,0,.478],[.576,1,1])
  b.torus([0,0,.326],1.413,.021,brass,K.gilt,64,[0,0,.478],[1,.38,1])
  b.torus([.425,.292,.318],.789,.018,brass,K.gilt,54)
  rose(b,0,.352,.764)
  const rnd=rng(56)
  for(let j=0;j<51;j++){
    const a=rnd()*TAU,r=.487+rnd()*.933,t=.014+.027*rnd()
    b.box([r*cos(a),r*sin(a),.307],[t,t,.012],0xffdb93,K.gilt,[0,0,.7854])
  }
  // Raised corbels carry the dial on the masonry rather than on the glass.
  for(const sx of [-1,1])for(const sy of [-1,1]){
    b.local([sx*3.811,sy*3.498,-.276],[0,0,sy===1?0:Math.PI],[sx*sy,1,1],()=>{
      b.beam([0,0,0],[-.148,-1.448,-.052],.219,.477,bronze,K.gold)
      b.beam([0,0,0],[-1.692,-.093,-.064],.223,.456,bronze,K.gold)
      b.path([[-.22,-1.562,.08],[-.879,-1.806,.14],[-1.411,-1.429,.122],[-1.631,-.39,.071]],
        .113,C.corner,K.stone,8,18)
      b.torus([-.765,-.773,.019],.53,.063,brass,K.gold,36)
      b.torus([-.765,-.773,.028],.42,.017,gilded,K.gilt,32)
      b.local([-.765,-.773,.031],[0,0,0],[1,1,1],()=>rose(b,0,.002,.326))
    })
  }
}
export function clockHands(b:Brush,long:boolean){
  const len=long?2.719:1.795
  b.local([0,0,long?.589:.429],[0,0,0],[1,1,1],()=>{
    b.beam([0,-.607,.003],[0,len*.939,.003],long?.142:.19,.091,ink,K.wood)
    b.beam([0,-.566,.069],[0,len*.971,.069],long?.041:.067,.042,gilded,K.gilt)
    for(const side of [-1,1]){
      b.path([[0,len*.37,.057],[side*.157,len*.62,.053],[side*.181,len*.774,.053],[0,len,.054]],.043,ink,K.wood,6,11)
    }
    b.torus([0,len*.716,.069],.121,.033,gilded,K.gilt,20)
    b.quad([0,len,.079],[-.088,len*.86,.079],[0,len*.772,.079],[.088,len*.86,.079],brass,K.gilt)
    b.torus([0,-.47,.043],.163,.047,brass,K.gilt,20)
    b.orb([0,-.466,.034],[.119,.12,.086],onyx,K.metal,2)
  })
  if(long){
    b.orb([0,0,.714],[.22,.22,.128],bronze,K.gold,3)
    b.torus([0,0,.789],.149,.034,gilded,K.gilt,32)
    b.orb([0,0,.832],[.098,.098,.062],C.teal,K.opal,3)
  }
}
