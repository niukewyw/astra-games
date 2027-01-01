import {build} from 'esbuild'
import {fileURLToPath} from 'node:url'
import {readFile,writeFile,mkdir} from 'node:fs/promises'
process.chdir(fileURLToPath(new URL('../',import.meta.url)))
const testing=process.argv.includes('--qa')
const res=await build({
  entryPoints:['src/main.ts'],bundle:true,write:false,minify:true,target:'es2020',
  format:'iife',platform:'browser',legalComments:'inline',charset:'utf8',
  define:{__QA__:testing?'true':'false'},
  loader:{'.jpg':'dataurl','.png':'dataurl','.webp':'dataurl','.mp3':'dataurl','.woff2':'dataurl'}
})
const [shell,css,lic,mediapipe]=await Promise.all(['src/page.html','src/style.css','node_modules/three/LICENSE','docs/licenses/MediaPipe-LICENSE.txt'].map(f=>readFile(f,'utf8')))
const out=shell.replace('<!--CSS-->',()=>'<style>'+css+'</style>')
  .replace('<!--BUNDLE-->',()=>'<!-- Three.js\n'+lic+'-->\n<!-- Modified MediaPipe canonical face model, Google LLC (Apache-2.0). Converted, registered, reshaped, UV-mapped and subdivided.\n'+mediapipe+'-->\n<script>'+res.outputFiles[0].text.replace(/<\/script/gi,'<\\/script')+'</script>')
if(testing)await mkdir('.work',{recursive:true})
await writeFile(testing?'.work/qa.html':'index.html',out)
console.log((Buffer.byteLength(out)/1048576).toFixed(2)+' MiB')
