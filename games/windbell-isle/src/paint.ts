import * as THREE from 'three'
import {canvasTexture,rng,TAU,clamp,noise,sin,cos,lerp} from './lib'

// Hand-drawn tile courses are reused at a metric scale across all façades.
// Channels store material brightness and surface recesses for line work.
export function paintAtlas(){
  const rand=rng(351)
  const n=1024
  return canvasTexture(n,n,c=>{
    c.fillStyle='#929395';c.fillRect(0,0,n,n)
    const stroke=(x:number,y:number,a:number,b:number,w:number,color:string)=>{
      c.beginPath();c.moveTo(x,y);c.lineTo(a,b);c.lineWidth=w;c.strokeStyle=color;c.stroke()
    }
    for(let j=-1;j<10;j++){
      const y=j*128
      for(let i=-1;i<10;i++){
        const x=i*128+(j%2)*64
        const off=rand()*11
        c.beginPath()
        c.moveTo(x+3,y-15);c.lineTo(x+126,y-15);c.lineTo(x+125,y+97+off)
        c.quadraticCurveTo(x+72,y+127+off,x+5,y+107+off)
        c.closePath()
        const value=156+Math.floor(rand()*67)
        const fill=c.createLinearGradient(x,y,x+22,y+114)
        fill.addColorStop(0,'rgb('+(value-64)+' 0 0)')
        fill.addColorStop(.48,'rgb('+value+' 0 0)')
        fill.addColorStop(1,'rgb('+(value+12)+' 0 0)')
        c.fillStyle=fill;c.fill()
        c.strokeStyle='#450000';c.lineWidth=4;c.stroke()
        stroke(x+10,y+101+off,x+62,y+111+off,5,'#ffa788a0')
        stroke(x+15,y+66,x+15,y+97,5,'#e988550a')
      }
    }
    const roof=c.getImageData(0,0,n,n)
    c.fillStyle='#626262';c.fillRect(0,0,n,n)
    for(let j=-1;j<13;j++){
      const height=n/12
      const y=j*height
      const shift=rand()*143
      let x=-n/5+shift
      while(x<n){
        const w=110+rand()*133
        const v=167+Math.floor(rand()*53)
        c.fillStyle='rgb('+v+' '+v+' '+v+')'
        c.beginPath();c.roundRect(x+2,y+1,w-4,height-4,5+rand()*7);c.fill()
        stroke(x+8,y+5,x+w-7,y+5,5,'#ffffff8d')
        stroke(x+7,y+height-6,x+w-7,y+height-6,7,'#43291940')
        for(let i=0;i<9;i++){
          const xx=x+rand()*w*.79,yy=y+rand()*height
          stroke(xx,yy,xx+rand()*w*.2,yy+rand()*6,rand()*9,'#79555518')
        }
        if(rand()>.78){
          const xx=x+w*.36
          stroke(xx,y+1,xx+6,y+19,3,'#40211254')
          stroke(xx+6,y+19,xx+26,y+21,3,'#40211254')
        }
        x+=w
      }
    }
    const stone=c.getImageData(0,0,n,n)
    for(let j=0,i=0;j<n;j++)for(let x=0;x<n;x++,i+=4){
      const u=x/n,v=j/n
      const f=noise(11*u,16*v)*.5+noise(44*u,44*v)*.29+noise(169*u,169*v)*.15+.06*rand()
      const warp=sin(v*TAU*2+sin(u*TAU)*3.7)*.73+sin(v*TAU*4+u*TAU*11)*.25
      const wood=.52+.27*sin(63*u*TAU+3.8*warp)+.09*sin(u*92*TAU+v*TAU*5)+.12*rand()
      roof.data[i]=clamp(roof.data[i]+(f-.5)*55,1,255)
      roof.data[i+1]=clamp(stone.data[i]+(f-.5)*89,1,255)
      roof.data[i+2]=clamp(wood*255,0,255)
      roof.data[i+3]=255
    }
    c.putImageData(roof,0,0)
  })
}

export function pepper(){
  const size=512
  const data=new Uint8Array(size*size*4)
  const sums=new Float32Array(data.length)
  const rand=rng(45)
  const octaves=[0,1,2,3,4,5,6]
  for(const i of octaves){
    const f=4<<i,mask=f-1
    const v=Float32Array.from({length:f*f},rand)
    for(let z=0;z<size;z++)for(let x=0;x<size;x++){
      const u=x*f/size,w=z*f/size
      const j=Math.floor(u),k=Math.floor(w)
      const a=u-j,b=w-k,aa=a*a*(3-2*a),bb=b*b*(3-2*b)
      const val=lerp(lerp(v[k*f+j],v[k*f+((j+1)&mask)],aa),
        lerp(v[((k+1)&mask)*f+j],v[((k+1)&mask)*f+((j+1)&mask)],aa),bb)-.5
      const id=(x+z*size)*4
      sums[id]+=val*(.72*Math.pow(.59,i))
      if(i>=2)sums[id+1]+=val*.79*Math.pow(.59,i-2)
      if(i>=4)sums[id+2]+=val*.889*Math.pow(.65,i-4)
      sums[id+3]+=val*(.32/(1+i*.11))
    }
  }
  for(let i=0;i<data.length;i++)data[i]=Math.round(clamp(.5+sums[i])*255)
  const t=new THREE.DataTexture(data,size,size)
  t.minFilter=THREE.LinearMipmapLinearFilter;t.magFilter=THREE.LinearFilter
  t.generateMipmaps=true;t.wrapS=t.wrapT=THREE.RepeatWrapping;t.needsUpdate=true
  return t
}
