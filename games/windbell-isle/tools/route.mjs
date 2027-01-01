// CHAPTER ROUTE
// A driver for reproducible play-throughs. It only supplies input — the
// courier must still accelerate, collide, take off, land and collect each item.
const {abs,atan2,sin,cos,hypot,min,max}=Math
const bound=(x,a,b)=>min(b,max(a,x))
export const angle=x=>atan2(sin(x),cos(x))
export function* course(game,options={}){
  const m=game.m,j=game.j
  const full=options.all!==false
  const hz=options.hz||60
  const say=options.log??(()=>{})
  let timer=0
  const count=t=>Math.round(hz*t)
  function* wait(t,opts={}){
    for(let i=0;i<count(t);i++)yield {...opts}
  }
  function* goto(x,z,params={}){
    const {walk=false,slow=.0,finish=.392,timeout=17,keep=false,ahead=false,pitch=.149,aim=0,leap=false}=params
    const startD=hypot(m.p.x-x,m.p.z-z)
    let moving=0
    for(let i=0;i<count(timeout);i++){
      const dx=x-m.p.x,dz=z-m.p.z
      const d=hypot(dx,dz)
      const heading=atan2(dx,-dz)
      const speedNear=max(0,(m.v.x*dx+m.v.z*dz)/max(.1,d))
      const nearing=d-min(1.101,speedNear*speedNear/58)
      if(d<finish||!keep&&nearing<finish*.716)break
      if(m.speed<.031) moving++
      else moving=0
      if(moving>hz*1.571||i>=count(timeout)-1)throw new Error('Blocked on the way to '+x+' '+z)
      const dash=!walk&&d>slow&&m.stamina>11.6
      const cam=typeof aim==='function'?aim(m):heading+(aim||0)
      const face=typeof pitch==='function'?pitch(m):pitch
      yield {z:1,heading,dash,cam,pitch:face,leap:i===0&&leap}
    }
    if(!keep)yield* wait(.303)
    say('at '+x+' '+z)
  }
  function* stop(action,extra){
    yield {action,...extra}
    yield* wait(.2)
  }
  function* read(type,index){
    const f=j.nearby(m)
    if(!f||f.type!==type||f.index!==index)throw new Error('No '+type+' '+index+' here. Got '+JSON.stringify(f))
    yield {action:'act'}
    if(options.dialogue){
      while(game.story){
        const s=game.story
        const length=s.lines[s.index].length
        yield* wait(.741+length*.081)
        yield {action:'next'}
      }
    }else{
      yield* wait(.15)
      yield {action:'skip'}
    }
    yield* wait(.21)
    say(type+' '+index)
  }
  function* lift(x,z,top,dx,dz,landing){
    const face=atan2(dx-x,z-dz)
    for(let i=0;i<count(5);i++){
      yield {leap:i===0,hold:true,heading:face,cam:face,pitch:.236}
      if(m.p.y>top)break
    }
    if(m.state!=='glide')throw new Error('No wing at '+x+' '+z)
    say('updraft')
    let folded=false
    for(let i=0;i<count(8);i++){
      const a=dx-m.p.x,b=dz-m.p.z,d=hypot(a,b)
      const approach=.372
      const xDif=a-m.v.x*approach,zDif=b-m.v.z*approach
      const follow=atan2(xDif,-zDif)
      const speed=d>1.061?1:(d>.364?.624:0)
      const close=d<2.296&&m.p.y>landing+.9
      const drop=!folded&&close
      folded||=drop
      if(i%30===0)say('steer '+Math.round(d*100)/100+(drop?' fold':''))
      yield {z:speed?1:0,heading:follow,cam:face,pitch:.36,drop,holdDrop:folded}
      if(m.state==='ground')break
    }
    yield* wait(.365)
    say('touchdown')
  }
  function* dash(points,props={}){
    for(let i=0;i<points.length;i++){
      const [x,z,extra={}]=points[i]
      yield* goto(x,z,{keep:i!==points.length-1,finish:i===points.length-1?.29:.613,...props,...extra})
    }
  }
  yield* wait(options.start??.216)
  yield* dash([[-2.539,93.349],[.268,80.16],[1.292,57.716],[-1.18,32.309],[-.56,18.299,{slow:2.94}]])
  yield* read('npc',0)
  yield* dash([[3.812,14.176],[4.156,7.088],[7.278,6.471],[11.713,6.675],[16.283,8.874],[23.266,7.465],
    [32.313,8.356],[38.445,7.774],[53.369,8.661],[56.994,9.591,{slow:2.71}]])
  yield* read('bell',0)
  if(full){
    yield* dash([[57.39,5],[57.207,-8.309]])
    yield* dash([[57.01,3.686],[57.221,12.63],[56.004,16.662],[56.124,18.793],[57.041,19.492]])
    yield* dash([[55.903,18.359],[55.793,15.816],[56.714,11.693],[56.993,8.317]])
    yield* read('npc',1)
  }
  yield* dash([[53.479,9.036],[45,8.343],[29.771,7.362],[15.09,7.71],[11.744,6.834],[7.423,6.482],[4.966,6.429],
    [3.73,4.79],[.842,4.27],[-3.334,4.297],[-4.81,6.731],[-6.67,6.897],[-10.964,6.839],[-13.466,8.833],
    [-18.937,8.746],[-24.871,8.57],[-30.106,8.731]])
  if(full)yield* read('npc',2)
  yield* dash([[-31.797,7.305],[-30.84,1.91]],{walk:true})
  yield* lift(-30.84,1.91,18.928,-35.274,2.606,17.12)
  yield* read('bell',1)
  yield* dash([[-33.754,1.193,{leap:true}],[-30.663,-3.39],[-30.677,-10.615],[-30.22,-18.696]])
  yield* dash([[-25.687,-19.701],[-14.96,-19.407],[-5.047,-19.367],[-2.18,-18.139],[7.568,-19.251],[10.024,-19.291]])
  if(full)yield* read('npc',3)
  yield* dash([[11.263,-18.211],[13.161,-18.779],[14.66,-19.692],[11.941,-22.964]],{walk:true})
  for(let i=0;i<count(8.81);i++){
    yield {z:1,heading:0,cam:0,pitch:-.061,hold:true,dash:true,leap:i===0}
    if(m.p.y>19&&m.state==='ground')break
  }
  say('climbed')
  yield* dash([[11.881,-27.413],[11.924,-30.639]],{walk:true})
  yield* read('bell',2)
  yield* dash([[8.753,-30.292,{leap:true}],[5.715,-29.133],[1.751,-29.411],[1.747,-32.446],[.573,-38.826],
    [-4.851,-41.018],[-1.902,-41.532,{walk:true}]])
  yield* read('end',0)
  yield* wait(options.end??.3)
  say('finish')
}
