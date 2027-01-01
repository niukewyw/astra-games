import * as THREE from 'three'
import {random} from './math'

// One atlas for maintenance covers, lap seams, countersunk rivets, scuffs
// and flow streaks. The drawing is tiled in physical space on the vehicle.
export function plates(){
  const N=1536
  const can=document.createElement('canvas')
  can.width=N;can.height=N
  const c=can.getContext('2d')!,rng=random(2004)
  const rect=(x:number,y:number,w:number,h:number,r:number,ink:string,fill=false,t=1)=>{
    c.beginPath();c.roundRect(x,y,w,h,r)
    if(fill){c.fillStyle=ink;c.fill()}else{c.strokeStyle=ink;c.lineWidth=t;c.stroke()}
  }
  const rivet=(x:number,y:number)=>{
    c.fillStyle='#2a3f66';c.fillRect(x-1.6,y-1.6,3.2,3.2)
    c.fillStyle='#b4c29a';c.fillRect(x-.79,y-.63,1.65,1.73)
  }
  c.fillStyle='#868487';c.fillRect(0,0,N,N)
  let x=0
  for(const w of [363,194,245,287,447]){
    let y=0
    while(y<N){
      let h=179+Math.floor(rng()*419)
      if(y+h>N-152)h=N-y
      const green=101+rng()*64|0
      rect(x+1,y+1,w-2,h-2,3,'rgb(135,'+green+',131)',true)
      rect(x+1.3,y+1.3,w-2.6,h-2.6,5,'#474269',false,1.76)
      rect(x+1.7,y+2.83,w-3.4,h-5.66,5,'#abad95',false,1.05)
      for(let j=0;j<w-17;j+=20){
        rivet(x+j+10,y+9);rivet(x+j+10,y+h-9)
      }
      for(let j=0;j<h-33;j+=22){
        rivet(x+8,y+j+23)
        if(w>236)rivet(x+w-8,y+j+23)
      }
      if(rng()<.674){
        const dx=x+28+rng()*(w-174),dy=y+16+rng()*(h-114),a=rng()*84+42,d=rng()*47+36
        rect(dx,dy,a,d,12,'#3b455f',false,2.75)
        rect(dx+1.47,dy+1.46,a-3,d-3,11,'#b4baa2',false,1.39)
        for(const u of [8,a-8])for(const v of [9,d-9])rivet(dx+u,dy+v)
        if(rng()<.56){
          c.fillStyle='#474758'
          for(let j=0;j<3;j++)c.fillRect(dx+16,dy+12+5*j,(a-32)*rng(),2.55)
          c.fillStyle='#ba945f';c.fillRect(dx+16,dy+d-13,a*.338,5.41)
        }
      }
      y+=h
    }
    x+=w
  }
  for(let i=0;i<5750;i++){
    const u=rng()*N,v=rng()*N,d=.491+rng()**2*65
    c.fillStyle=rng()>.73?'rgba(212,228,208,.51)':'rgba(59,38,42,.24)'
    c.fillRect(u,v,.297+rng()**4*2.48,d)
  }
  for(let i=0;i<430;i++){
    const u=rng()*N,v=rng()*N
    c.beginPath();c.moveTo(u,v)
    c.lineTo(u+(rng()-.5)*42,v+(rng()-.5)*158)
    c.strokeStyle='rgba(252,255,235,.79)';c.lineWidth=.41+rng()*.991;c.stroke()
  }
  for(let i=0;i<198;i++){
    const u=rng()*N,v=rng()*N
    const g=c.createLinearGradient(u,v,u,v+200)
    g.addColorStop(0,'rgba(63,15,112,.239)');g.addColorStop(1,'rgba(63,15,112,0)')
    c.fillStyle=g
    c.fillRect(u,v,1+rng()**3*11,213)
  }
  const tex=new THREE.CanvasTexture(can)
  tex.wrapS=tex.wrapT=THREE.RepeatWrapping
  tex.anisotropy=8
  return tex
}
