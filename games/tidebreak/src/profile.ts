import type {RecordRun} from './race'
import type {Quality} from './post'
import {gates,FINISH} from './course'
export type Phase='home'|'grid'|'play'|'finish'
export type ViewMode=0|1|2
export type Settings={
  quality:Quality
  camera:ViewMode
  motion:boolean
  ghost:boolean
  stats:boolean
  mute:boolean
  music:number
  sfx:number
  livery:number
  sensitivity:number
}
const defaults:Settings={
  quality:'auto',camera:0,motion:true,ghost:true,stats:false,
  mute:false,music:.58,sfx:.76,livery:0,sensitivity:1
}
const key='tidebreak.v1.'
const plain=(v:unknown)=>typeof v==='object'&&v!==null&&!Array.isArray(v)
function read(name:string){
  try{return JSON.parse(localStorage.getItem(key+name)||'null')}catch{return null}
}
function save(name:string,value:unknown){
  try{localStorage.setItem(key+name,JSON.stringify(value));return true}catch{return false}
}
export function loadSettings():Settings{
  const s=read('options'), settings={...defaults}
  if(!plain(s))return settings
  for(const k of ['motion','ghost','stats','mute'] as const)if(typeof s[k]==='boolean')settings[k]=s[k]
  for(const k of ['camera','livery'] as const)if([0,1,2].includes(s[k]))settings[k]=s[k]
  for(const k of ['music','sfx'] as const)if(Number.isFinite(s[k])&&s[k]>=0&&s[k]<=1)settings[k]=s[k]
  if(['auto','eco','high','ultra'].includes(s.quality))settings.quality=s.quality
  if(Number.isFinite(s.sensitivity)&&s.sensitivity>=.65&&s.sensitivity<=1.45)settings.sensitivity=s.sensitivity
  return settings
}
export function loadRecord():RecordRun|null{
  const r=read('record')
  if(!plain(r)||!Number.isFinite(r.time)||r.time<=0||!Number.isFinite(r.raw))return null
  if(!Array.isArray(r.splits)||r.splits.length!==gates.length||!r.splits.every(Number.isFinite))return null
  if(!Array.isArray(r.frames)||r.frames.length<2||r.frames.length>1700)return null
  if(!r.frames.every((f:unknown)=>Array.isArray(f)&&f.length===6&&f.every(Number.isFinite)))return null
  if(r.frames[r.frames.length-1][0]!==FINISH)return null
  return r
}
export const saveRecord=(v:RecordRun)=>save('record',v)
export const saveSettings=(v:Settings)=>save('options',v)
