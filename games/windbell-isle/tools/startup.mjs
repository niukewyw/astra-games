// Offline cold page load. Does not run the 3D scene with an artificial clock.
import {playtest} from './rehearse.mjs'
import {writeFile} from 'node:fs/promises'
const {page,browser,check,ready}=await playtest({quality:process.argv[2]||'cinema'})
try{
 const data=await page.evaluate(()=>{
   const finish=performance.now()
   const marks=performance.getEntriesByType('mark').map(m=>[m.name,Math.round(m.startTime)])
   const seen=new Set(),meshes=[],sum={}
   let bytes=0,n=0
   game.w.scene.traverse(o=>{
     const g=o.geometry
     if(g&&!seen.has(g)){
       seen.add(g)
       const size=Object.values(g.attributes).reduce((v,a)=>v+a.array.byteLength,0)+(g.index?.array.byteLength||0)
       const name=o.name||g.name||'other'
       const tris=g.index?g.index.count/3:g.attributes.position.count/3
       sum[name]=(sum[name]||0)+Math.round(tris)
       meshes.push([name,Math.round(tris),Math.round(size/1024)])
       bytes+=size;n+=tris
     }
   })
   const nav=performance.getEntriesByType('navigation')[0]
   return {finish:Math.round(finish),network:Math.round(nav.responseEnd),dom:Math.round(nav.domInteractive),marks,
     gpu:game.w.r.info.memory,heapMB:performance.memory&&Math.floor(performance.memory.usedJSHeapSize/1048576),
     geometryMB:Math.round(bytes/1048576),triangles:Math.round(n),
     meshes:meshes.sort((a,b)=>b[2]-a[2]).slice(0,10),
     groups:Object.entries(sum).sort((a,b)=>b[1]-a[1]).slice(0,19)}
 })
 check()
 await writeFile('.work/startup.json',JSON.stringify({...data,ready},null,2))
 console.log(JSON.stringify({...data,ready}))
}finally{await browser.close()}
