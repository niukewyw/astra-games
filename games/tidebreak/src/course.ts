import {clamp, mix, smooth, noise} from './math'

// s measures distance down the strait. World Z points back towards the launch pad.
export const FINISH=6240
export const SECTORS=['晨曦海湾','裂谷回廊','天际海峡']
export const SECTOR_ENDS=[1980,4060,FINISH]
export const sectorFor=(s:number)=>s<SECTOR_ENDS[0]?0:s<SECTOR_ENDS[1]?1:2
export const MARSHAL=[55,63,76]
export type Gate={id:number;s:number;x:number;y:number;r:number;finish:boolean}
const controls=[
  [150,0,10,15.6], [406,23,12,15], [645,57,21,15], [900,30,18,15],
  [1190,-23,9,14.5], [1430,-61,12,14.5], [1700,-51,24,15], [1980,10,27,15],
  [2240,65,18,14.5], [2480,67,9,14], [2740,18,11,14], [3030,-49,22,14.5],
  [3300,-71,31,14.5], [3560,-18,22,14], [3790,44,10,14], [4060,85,9,14],
  [4320,62,18,14], [4600,-1,33,15], [4870,-61,26,14.5], [5120,-90,11,14],
  [5370,-47,10,14], [5610,21,20,14.5], [5900,57,16,14.5], [6240,0,11,18.5]
]
export const gates:Gate[]=controls.map(([s,x,y,r],i)=>({id:i+1,s,x,y,r,finish:s===FINISH}))
const courseNodes=[[-600,0,8],[0,0,8],...controls,[6600,-51,12],[7400,-51,12]]
type Channel=1|2
export function curve(s:number,index:Channel=1) {
  let i=0
  while(i<courseNodes.length-2 && courseNodes[i+1][0]<s)i++
  const a=courseNodes[Math.max(i-1,0)], b=courseNodes[i], c=courseNodes[i+1], d=courseNodes[Math.min(i+2,courseNodes.length-1)]
  const t=clamp((s-b[0])/(c[0]-b[0]))
  const v0=(c[index]-a[index])*.5,v1=(d[index]-b[index])*.5
  return b[index]+t*(v0+t*(3*(c[index]-b[index])-2*v0-v1+t*(2*(b[index]-c[index])+v0+v1)))
}
export const slope=(s:number,index:Channel=1)=>(curve(s+3,index)-curve(s-3,index))/6

// Paired coastline profiles, deliberately asymmetric. Tall sections alternate
// with sheltered channels, gaps between islands and two open-water straights.
const coast=[
  // s, west distance, west height, east distance, east height
  [-360,95,86,104,79],[-95,62,69,92,55],[10,77,72,64,43],[83,66,41,74,52],
  [165,102,65,111,61],[256,138,39,173,12],[385,116,48,245,14],
  [530,151,8,222,35],[710,189,11,136,98],[865,158,44,90,132],
  [1020,81,104,86,63],[1190,78,167,56,93],[1380,65,107,70,131],
  [1500,70,53,142,135],[1725,172,44,218,5],[1870,118,58,132,78],
  [2060,65,123,70,156],[2240,48,167,54,101],[2470,56,143,49,164],
  [2680,53,118,73,210],[2860,47,194,88,178],[3010,60,168,64,134],
  [3320,81,176,54,154],[3550,52,109,49,194],[3720,47,166,64,152],
  [3890,69,88,46,127],[4010,93,62,69,84],[4230,271,8,182,23],
  [4470,279,3,295,5],[4630,144,54,205,78],[4930,86,123,72,98],
  [5210,62,125,124,79],[5400,91,47,76,131],[5600,62,90,71,109],
  [5800,81,139,86,77],[5970,176,52,156,47],[6250,292,9,185,41],
  [6470,314,14,273,12],[7200,156,56,170,80]
]
export function profile(s:number,sign:number) {
  let i=0
  while(i<coast.length-2 && coast[i+1][0]<s)i++
  const a=coast[i],b=coast[i+1],k=sign>0?3:1
  const t=smooth(a[0],b[0],s)
  const radius=mix(a[k],b[k],t)+(noise(s*.015,sign*13)-.5)*13+(noise(s*.056,sign*7)-.5)*6
  const peak=mix(a[k+1],b[k+1],t)
  return {radius,peak}
}
