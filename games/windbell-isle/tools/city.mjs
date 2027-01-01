import {build} from 'esbuild'
const res=await build({stdin:{contents:`
  import * as T from 'three'
  import {City} from './src/island'
  import {Journal} from './src/journey'
  export * from './src/journey'
  import {roads} from './src/roads'
  import {landmarks} from './src/landmarks'
  import {houses} from './src/houses'
  import {market} from './src/market'
  import {fleetAtAnchor} from './src/fleet'
  import {coast} from './src/coast'
  import {grove} from './src/grove'
  export * from './src/island'
  export * from './src/travel'
  export * from './src/rotor'
  export {Rig} from './src/camera'
  export {Signal} from './src/signal'
  export {T}
  export const lab=()=>{
    const c=new City(),scene=new T.Scene(),l={mat:new T.MeshBasicMaterial()}
    for(const place of [coast,roads,houses,market,landmarks,fleetAtAnchor,grove])place(scene,l,c)
    const j=new Journal(c)
    const {x,y,z}=j.end
    c.box(x,z,.74,.5,y+1.83,0,'mailbox',y-.09)
    for(const [i,p] of j.people.entries())c.circle(p.x,p.z,.274,p.y+1.681*[1.115,1.092,1.016,.981][i]-.065,'person',0,p.y+.033)
    c.j=j
    return c
  }`,resolveDir:process.cwd(),loader:'ts'},platform:'node',bundle:true,format:'esm',write:false})
const bundle=await import('data:text/javascript;base64,'+Buffer.from(res.outputFiles[0].contents).toString('base64'))
export const {T,Rig,Signal,lab,DT,clothPoint,Movement,Journal,still,DECK,HIGH,LEVEL,ground,land,topAt,gapAt,POI,DRAFTS,START,SPAWN,City,atSea,wind,GRAVITY,wallDistance,PIER}=bundle
export const city=lab()
export function sample(x,z){
  return {x,z,y:city.floor(x,z),ground:ground(x,z),near:city.near(x,z).filter(b=>gapAt(b,x,z)<.5).map(b=>b.tag+' '+topAt(b,x,z).toFixed(2))}
}
export function testFrame(body,time,command){
  for(let k=0;k<Math.round(time/DT);k++){
    const input=typeof command==='function'?command(k,body):command
    body.step(DT,{...still(),...input})
  }
  return body
}
export function describe(body){
  return [body.state,...body.p.toArray(),...body.v.toArray(),body.stamina].map(v=>typeof v==='number'?v.toFixed(2):v).join(' ')
}
