// A 60 Hz montage made with live world rendering, movement, conversations
// and sound. Location changes happen on edit cuts only. No replacement art.
// Run after tools/build.mjs --qa. --proof writes frame samples and a shot log.
import {openCapture} from './capture.mjs'
import {mkdir,writeFile} from 'node:fs/promises'
import {strict as assert} from 'node:assert'
const proof=process.argv.includes('--proof')
const fps=60,frames=6780,step=proof?30:1
const {page,browser,grab,end}=await openCapture(114,proof?768:1920,proof?432:1080)
const folder='.work/story'
try{
  await mkdir(folder,{recursive:true})
  await page.evaluate(proof=>{
    const g=window.game,{w,m,j,ui,input}=g,r=w.rig
    const {sin,cos,atan2,PI,hypot,min,max}=Math
    const damp=(a,b,t)=>a+atan2(sin(b-a),cos(b-a))*t
    const ease=t=>t<0?0:t>1?1:t*t*(3-2*t)
    let state={},render=true
    // Skip the GPU passes between samples but always advance the rig,
    // garments, boat poses and wing hinges on the same fixed clock.
    if(proof)for(const [object,key] of [[w.post,'draw'],[w.sea,'draw'],[w.light,'track'],[w,'meadow']]){
      const pass=object[key].bind(object)
      object[key]=(...args)=>{if(render)return pass(...args)}
    }
    input.motion=()=>({x:0,z:0,heading:r.heading,dash:false,leap:false,hold:false,drop:false,...state})
    w.t=3.5;g.w.adapt=()=>{}
    let cut='',oldCut='',head,go,fold=false
    function nu(label,x,z,a,p=.139,clean=true,dist=4.19){
      cut=label
      if(g.story)g.action('skip')
      if(w.mode==='photo')g.action('photo')
      if(w.mode!=='play')throw Error('Edit in '+w.mode)
      m.warp(x,z,PI-a)
      w.view(a);r.distance=dist;r.pitch=p
      head=a;go=true;fold=false
      ui.reset();ui.hide=clean;ui.sync()
      m.stamina=100;m.wet=0;m.exhaustion=false
      w.hero.glide=0
    }
    function ask(type,index){
      const near=j.nearby(m)
      if(near?.type!==type||near?.index!==index){
        const reason='No '+type+' '+index+' at '+m.p.toArray().map(n=>n.toFixed(3))+' got '+near?.label+' '+m.state
        if(!proof)throw Error(reason)
        console.warn(reason)
        window.problems.push(reason)
        return
      }
      g.action('act')
    }
    function travel(angle,dash=false,amount=1){state.z=amount;state.heading=angle;state.dash=dash}
    function seek(x,z,dash,stop=.422){
      const a=x-m.p.x,b=z-m.p.z,d=hypot(a,b)
      if(go&&d>stop+min(.961,m.speed**2/60))travel(atan2(a,-b),dash&&d>2.72)
      else go=false
    }
    window.problems=[]
    window.sceneAt=(i,bake)=>{
      render=bake
      window.clock=i/60
      state={}
      let t=i/60
      if(i===0)cut='南湾'
      if(i===180){g.action('enter');cut='向阳坡';head=.0264}
      if(t>=3&&t<10){
        const x=t-3
        if(x>.713){
          const aim=atan2((-m.p.x+.731),max(11.7,m.p.z-56.6))
          travel(aim,x<2.23||m.state==='ground')
        }
        state.leap=i===287||i===324
        r.heading=.0264+.061*sin(t*.423)
        r.pitch=.094+.076*ease((x-1.72)/1.7)
        if(i===316)g.action('hide')
      }
      if(i===600){cut='海门';go=true}
      if(t>=10&&t<18){
        seek(-.872,18.416,t<10.74)
        r.pitch=.168-.176*ease((t-10)/1.514)+.136*ease((t-12.223)/3.091)
        r.heading=-.036-.106*ease((t-10)/1.18)-.386*ease((t-15.949)/1.926)
        if(i===993){ui.reset();g.action('hide')}
      }
      if(i===1080){cut='守钟人的信';ask('npc',0)}
      if(i===1344)g.action('next')
      if(i===1620)nu('晴帆市集',3.847,14.886,.06,.097,true,3.679)
      if(t>=27&&t<31.5){
        if(t<29.17)seek(4.109,6.9,false,.16)
        else if(m.p.x<14.008)travel(1.58)
        r.heading=.156+1.518*ease((t-27.36)/2.65)
        r.pitch=.046+.119*ease((t-27.2)/3.55)
      }
      if(i===1890)nu('琉蓝港',31.132,8.23,1.679,.068,true,4.135)
      if(t>=31.5&&t<35.5){
        travel(1.584,true);r.heading=1.61+.248*sin((t-31.5)*.973)
        r.pitch=.061+.067*sin((t-31.5)*.926)
      }
      if(i===2130)nu('登船',59.77,-4.529,1.56,.226,true,3.49)
      if(t>=35.5&&t<41.5){
        const q=t-35.5
        if(q<.513||q>2.63)travel(PI/2,q>3.91)
        state.leap=i===2130||i===2289
        r.heading=.893-.644*ease(q/3.185)+.742*ease((q-3.151)/2.62)
        r.pitch=.223-.096*ease((q-.9)/1.38)+.141*sin(PI*ease((q-2.32)/2.74))
      }
      if(i===2490)nu('潮音',56.072,14.139,.357,.137,false,3.167)
      if(t>=41.5&&t<43)seek(56.998,11.966,false)
      if(i===2580)ask('bell',0)
      if(i===2760)nu('风信丘',-18.726,8.804,-1.601,-.038,true)
      if(t>=46&&t<49.5){
        seek(-28.596,7.962,true)
        r.pitch=-.061+.198*ease((t-46.994)/2.431)
        r.heading=-1.49+.43*ease((t-47.16)/2.12)
      }
      if(i===2970){cut='伊莎';ask('npc',2)}
      if(i===3180){nu('叶音',-30.84,1.91,-1.51,-.061,false);w.wing(1)}
      if(t>=53&&t<58){
        if(go&&m.p.y<18.94){state.hold=true;state.leap=i===3193}
        else{
          go=false
          const dx=-35.274-m.p.x,dz=2.606-m.p.z,d=hypot(dx,dz)
          if(d>.36)travel(atan2(dx-m.v.x*.372,-dz+m.v.z*.372))
          if(!fold&&d<2.296&&m.p.y>18.02){state.drop=true;fold=true}
        }
        r.pitch=-.127+.506*ease((t-53)/2.098)
        r.heading=-.902-.416*ease((t-53.3)/2.052)
      }
      if(i===3480)ask('bell',1)
      if(i===3660)nu('蓝瓦书屋',11.941,-22.964,0,-.214,true,3.39)
      if(t>=61&&t<67){
        if(go){
          travel(0,true);state.leap=i===3676;state.hold=true
          if(m.p.y>19&&m.state==='ground')go=false
        }else if(m.p.z>-26.691)travel(0)
        r.heading=-.576*sin(PI*ease((t-61)/4.983))
        r.pitch=-.242+.519*ease((t-63.14)/2.89)
      }
      if(i===4020)ask('bell',2)
      if(i===4200){nu('乘风',6,-43,3.07,-.031,true,4.426);w.wing(1)}
      if(t>=70&&t<84){
        state.leap=i===4219
        if(go&&m.p.y<46.806){state.hold=true}
        else{
          go=false
          travel(2.996-.827*ease((t-74)/3.3)+1.763*ease((t-78.033)/4.834))
        }
        r.heading=4.404-.573*ease((t-70)/1.91)-1.637*ease((t-71.628)/5.26)+1.513*ease((t-77.84)/5.442)
        r.pitch=-.037+.51*ease((t-70.14)/3.966)-.324*ease((t-76.93)/5.816)
      }
      if(i===5040){nu('丹霞',14,-16,2.137,.096,true,4.27);w.hour(1);w.wing(2)}
      if(t>=84&&t<95.5){
        state.leap=i===5054
        if(go&&m.p.y<33.895)state.hold=true
        else{go=false;travel(2.09+1.272*ease((t-86.5)/4.9)+.812*ease((t-91)/4))}
        r.heading=2.085+1.387*ease((t-86.219)/5.117)+.994*ease((t-91.316)/4)
        r.pitch=.086+.25*ease((t-84)/2.54)-.326*ease((t-87.53)/5.74)
      }
      if(i===5730){nu('灯火',.643,-34.882,-.153,-.15,true);w.hour(2)}
      if(t>=95.5&&t<97.75){
        seek(-1.922,-41.619,false)
        r.pitch=-.236+.316*ease((t-95.7)/2.032)
        r.heading=-.379+.457*ease((t-96.468)/1.292)
      }
      if(i===5865)ask('end',0)
      if(i===6075)g.action('next')
      if(i===6240){g.action('next');cut='长明钟'}
      g.step(1/60)
      if(bake){
        for(const a of document.getAnimations()){
          if(!window.stopwatch.has(a)){
            window.stopwatch.set(a,window.clock)
            a.pause()
          }
          a.currentTime=1000*(window.clock-window.stopwatch.get(a))
        }
        return [t,cut,w.mode,g.story?.name||m.state,...m.p.toArray().map(n=>+n.toFixed(1)),+r.boom.toFixed(1),+m.bank.toFixed(2)]
      }
    }
  },proof)
  const table=[]
  for(let i=0;i<frames;i+=step){
    const row=await page.evaluate(([i,step])=>{
      for(let k=i;k<i+step-1;k++)window.sceneAt(k,false)
      return window.sceneAt(i+step-1,true)
    },[i,step])
    if(i%30===0)table.push([Math.round(row[0]*100)/100,...row.slice(1)].join(' '))
    if(proof){
      const jpg=await page.screenshot({type:'jpeg',quality:88})
      await writeFile(folder+'/'+String(i/step+1).padStart(3,'0')+'.jpg',jpg)
    }else{
      await grab(i)
      if(i%600===0)console.log(Math.floor(i/60)+'s',row.slice(1).join(' '))
    }
  }
  const detail=await page.evaluate(()=>({errors:window.problems,bells:game.j.count,complete:game.j.data.complete,ending:game.w.beat}))
  console.log(detail)
  await writeFile(folder+'/log.txt',table.join('\n'))
  if(!proof)await end(frames)
  assert.deepEqual(detail.errors,[])
  assert.equal(detail.complete,true)
}finally{await browser.close()}
