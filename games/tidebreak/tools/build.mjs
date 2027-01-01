import { build } from 'esbuild'
import { mkdir, readFile,writeFile } from 'node:fs/promises'
import { fileURLToPath } from 'node:url'
process.chdir(fileURLToPath(new URL('../',import.meta.url)))
const qa=process.argv.includes('--qa')
const code=await build({
  entryPoints:['src/main.ts'],format:'iife',bundle:true,write:false,legalComments:'inline',
  plugins:qa?[{name:'probe',setup(builder){
    builder.onLoad({filter:/[\\/]main\.ts$/},async({path})=>({
      contents:(await readFile(path,'utf8')).replace('  return game','  Object.assign(window,{game});return game'),
      loader:'ts'
    }))
  }}]:[],
  platform:'browser',target:'es2020',charset:'utf8',minify:true,
  loader:{'.png':'dataurl','.jpg':'dataurl','.mp3':'dataurl','.woff2':'dataurl'}
})
const [shell,style,license]=await Promise.all([
  readFile('src/shell.html','utf8'),readFile('src/style.css','utf8'),readFile('node_modules/three/LICENSE','utf8')
])
const js=code.outputFiles[0].text.replace(/<\/script/gi,'<\\/script')
const page=shell.replace('<!--STYLE-->',()=>'<style>\n'+style+'</style>').replace('<!--GAME-->',()=>
  '<!-- Three.js\n'+license+'-->\n<script>'+js+'</script>')
const target=qa?'.work/qa.html':'index.html'
if(qa)await mkdir('.work',{recursive:true})
await writeFile(target,page)
console.log(target+'  '+(Buffer.byteLength(page)/1048576).toFixed(2)+' MiB  •  offline')
