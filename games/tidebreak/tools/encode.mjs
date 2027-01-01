import {spawnSync} from 'node:child_process'
import {readFile,mkdir,stat} from 'node:fs/promises'
import {strict as assert} from 'node:assert'
// Optional offline preview exporter. Requires a local FFmpeg with libx264.
// Use FFMPEG=/path/to/ffmpeg for an executable outside PATH.
const frames=Number(await readFile('.work/film/length.txt','utf8'))
assert.equal(frames,3104)
const fx='.work/film/effects.raw'
assert.ok((await stat(fx)).size>=Math.round(frames/60*48000)*4)
await mkdir('预览',{recursive:true})
const r=spawnSync(process.env.FFMPEG||'ffmpeg',[
  '-hide_banner','-loglevel','error','-y',
  '-framerate','60','-i','.work/film/%05d.jpg',
  '-f','s16le','-ar','48000','-ac','2','-i',fx,'-i','assets/wake.mp3',
  '-filter_complex','[1:a]volume=2.6[fx];[2:a]adelay=1600|1600,volume=0.94[music];[fx][music]amix=inputs=2,alimiter=limit=0.932:level=false,afade=t=out:st=49.68:d=1.97[a]',
  '-map','0:v','-map','[a]','-vf','scale=in_range=full:out_range=tv:out_color_matrix=bt709,format=yuv420p',
  '-c:v','libx264','-preset','fast','-crf','17','-threads','8','-colorspace','bt709',
  '-color_primaries','bt709','-color_trc','bt709','-c:a','aac','-b:a','224k',
  '-t',(frames/60).toFixed(5),'-movflags','+faststart','预览/掠潮-海峡全程.mp4'
],{stdio:'inherit'})
if(r.error)throw r.error
assert.equal(r.status,0)
console.log('Exported '+frames+' frames at 60 Hz.')
