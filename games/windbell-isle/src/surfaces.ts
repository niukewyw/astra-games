import * as THREE from 'three'
import {POI} from './island'
import skyURL from '../assets/surfaces/kloofendal_48d_partly_cloudy_tonemapped.jpg'
import branches from '../assets/surfaces/canopy.png'
import forest from '../assets/surfaces/woodland.png'
import inn from '../assets/surfaces/inn.png'
import locals from '../assets/cast/locals.png'
import luoyu from '../assets/cast/luoyu.png'
import islanders from '../assets/cast/islanders.png'
import d0 from '../assets/surfaces/plastered_stone_wall_Diffuse.jpg'
import n0 from '../assets/surfaces/plastered_stone_wall_nor_gl.jpg'
import d1 from '../assets/surfaces/medieval_wall_02_Diffuse.jpg'
import n1 from '../assets/surfaces/medieval_wall_02_nor_gl.jpg'
import d2 from '../assets/surfaces/cobblestone_square_Diffuse.jpg'
import n2 from '../assets/surfaces/cobblestone_square_nor_gl.jpg'
import d3 from '../assets/surfaces/clay_roof_tiles_02_Diffuse.jpg'
import n3 from '../assets/surfaces/clay_roof_tiles_02_nor_gl.jpg'
import d4 from '../assets/surfaces/rough_wood_Diffuse.jpg'
import n4 from '../assets/surfaces/rough_wood_nor_gl.jpg'
import d5 from '../assets/surfaces/bark_willow_Diffuse.jpg'
import n5 from '../assets/surfaces/bark_willow_nor_gl.jpg'
import d6 from '../assets/surfaces/rock_face_04_Diffuse.jpg'
import n6 from '../assets/surfaces/rock_face_04_nor_gl.jpg'
import d7 from '../assets/surfaces/grass_ground_Diffuse.jpg'
import n7 from '../assets/surfaces/grass_ground_nor_gl.jpg'
import d8 from '../assets/surfaces/grass_path_2_Diffuse.jpg'
import n8 from '../assets/surfaces/grass_path_2_nor_gl.jpg'
import d9 from '../assets/surfaces/rough_linen_Diffuse.jpg'
import n9 from '../assets/surfaces/rough_linen_nor_gl.jpg'
import d10 from '../assets/surfaces/brown_leather_Diffuse.jpg'
import n10 from '../assets/surfaces/brown_leather_nor_gl.jpg'
import d11 from '../assets/surfaces/medieval_blocks_02_Diffuse.jpg'
import n11 from '../assets/surfaces/medieval_blocks_02_nor_gl.jpg'

// Both sets are aligned by material. Array layers prevent bleeding across
// neighbouring tiles even with anisotropic filtering viewed at a grazing angle.
const materials=[
  [d0,n0], // 0 plastered_stone_wall
  [d1,n1], // 1 medieval_wall_02
  [d2,n2], // 2 cobblestone_square
  [d3,n3], // 3 clay_roof_tiles_02
  [d4,n4], // 4 rough_wood
  [d5,n5], // 5 bark_willow
  [d6,n6], // 6 rock_face_04
  [d7,n7], // 7 grass_ground
  [d8,n8], // 8 grass_path_2
  [d9,n9], // 9 rough_linen
  [d10,n10], // 10 brown_leather
  [d11,n11], // 11 medieval_blocks_02
]
async function layers(channel:number,n:number){
  const canvas=document.createElement('canvas')
  canvas.width=canvas.height=n
  const dc=canvas.getContext('2d',{willReadFrequently:true,alpha:false})!
  dc.setTransform(1,0,0,-1,0,n)
  const count=materials.length+(channel===0?1:0)
  const data=new Uint8Array(n*n*4*count)
  for(let i=0;i<materials.length;i++){
    const image=new Image()
    image.src=materials[i][channel];await image.decode()
    dc.drawImage(image,0,0,n,n)
    data.set(dc.getImageData(0,0,n,n).data,i*n*n*4)
  }
  if(channel===0){
    // Seven gilded inscriptions share a mipmapped layer. Row j matches
    // landmark j in the map, compass and all the physical signposts.
    dc.fillStyle='#000';dc.fillRect(0,0,n,n)
    dc.textAlign='center';dc.textBaseline='middle'
    dc.fillStyle=dc.strokeStyle='#fff'
    dc.font='bold '+n*.092+'px "STKaiti","KaiTi","Noto Serif CJK SC","Songti SC","SimSun",serif'
    dc.lineWidth=n*.0016;dc.lineJoin='round'
    POI.forEach((p,i)=>{
      const row=(i+.529)*n/8
      const gap=Math.min(.162,.473/p.name.length)*n
      const letters=Array.from(p.name)
      letters.forEach((s,k)=>{
        const x=n/2+(k-(letters.length-1)*.5)*gap
        dc.fillText(s,x,row);dc.strokeText(s,x,row)
      })
    })
    data.set(dc.getImageData(0,0,n,n).data,materials.length*n*n*4)
  }
  const t=new THREE.DataArrayTexture(data,n,n,count)
  t.wrapT=t.wrapS=THREE.RepeatWrapping
  t.anisotropy=4
  t.minFilter=THREE.LinearMipmapLinearFilter;t.magFilter=THREE.LinearFilter
  t.generateMipmaps=true
  t.needsUpdate=true
  return t
}
export async function loadSky(small=false){
  const loader=new THREE.TextureLoader(),n=small?512:1024
  const [weather,cast,residents,maps,bump,sprays,rooms,neighbours,woodland]=await Promise.all([
    loader.loadAsync(skyURL),loader.loadAsync(luoyu),loader.loadAsync(islanders),layers(0,n),layers(1,n),loader.loadAsync(branches),loader.loadAsync(inn),loader.loadAsync(locals),loader.loadAsync(forest)
  ])
  weather.wrapS=THREE.RepeatWrapping
  cast.anisotropy=4;residents.anisotropy=4
  sprays.anisotropy=4;woodland.anisotropy=4
  rooms.anisotropy=4;neighbours.anisotropy=4
  return {weather,cast,residents,maps,bump,sprays,rooms,neighbours,woodland}
}
export type Surfaces=Awaited<ReturnType<typeof loadSky>>
