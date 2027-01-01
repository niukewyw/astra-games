import type {World} from './world'
import {areaAt,POI} from './island'
import {notes,countBits,Setting,plumes} from './journey'
import {round} from './lib'
export type Panel=''|'options'|'help'|'pause'|'map'|'confirm'|'archive'
export const el=<T extends HTMLElement=HTMLElement>(id:string)=>document.getElementById(id) as T
export const icon=(name:string)=>`<svg aria-hidden="true"><use href="#${name}"/></svg>`
export const hours=['晴昼','夕照','月夜']
export const hoursIcon=['sun','dusk','moon']
const row=(what:string,key:string)=>`<div class="guideRow"><span>${what}</span><span>${key}</span></div>`
const part=(ins:string,title:string,cn:string,body:string,slug='')=>`
  <section class="panel ${slug}" role="dialog" aria-label="${title}">
  <header>${icon(ins)}<h2>${title}</h2><span>${cn}</span><button class="round" data-go="back" aria-label="返回">${icon('close')}</button></header>
  ${body}</section>`
const action=(key:string,title:string,on=false,symbol='',off=false,cls='')=>`<button class="${on?'cta':'option'} ${cls}" data-go="${key}" ${off?'disabled':''}>${symbol?icon(symbol):''}${title}</button>`
const guideRow=(what:string,how:string)=>row(what,how.replace(/\[([^\]]+)\]/g,'<kbd>$1</kbd>'))
const places=[
  '白鸥桥的北岸。喷泉旁常能遇见守钟人尤恩。',
  '沿木栈道走向最外侧的泊位，渔船正在等涨潮。',
  '西岸的磨坊有一圈木廊。风车东侧有上升气流。',
  '钟楼朝南的石阶上方，有一只铜制邮匣。',
  '花园东边的风柱正对书屋。北侧屋脊铺着蓝瓦。',
  '岛对面开满雏菊的坡道。洛羽的旅程从这里开始。',
  '石桥拱起的地方，能看见两侧的群山和远帆。'
]
function timecode(t:number){
  return String(Math.floor(t/60)).padStart(2,'0')+' 分 '+String(Math.floor(t%60)).padStart(2,'0')+' 秒'
}
function select(s:Setting,key:'quality'|'hour'|'wing',name:string,choices:[string|number,string][]){
  return `<label><span>${name}</span><select data-pref="${key}" aria-label="${name}">${choices.map(([v,n])=>`<option value="${v}" ${v===s[key]?'selected':''}>${n}</option>`).join('')}</select></label>`
}
function slider(s:Setting,key:'music'|'sound'|'sensitivity',name:string){
  const value=round(s[key]*100)
  return `<label><span>${name}</span><span><input type="range" aria-label="${name}" data-pref="${key}" min="${key==='sensitivity'?41:0}" max="${key==='sensitivity'?190:100}" value="${value}"><span class="level">${value}%</span></span></label>`
}
function toggle(s:Setting,key:'shake'|'invert'|'mute'|'guidance'|'stats',name:string){
  return `<label><span>${name}</span><input data-pref="${key}" type="checkbox" ${s[key]?'checked':''}></label>`
}
function options(w:World){
  const s=w.setting
  return part('gear','设置','OPTIONS',`
    <div class="preferences">
    ${select(s,'quality','画质',[['auto','自动调整'],['cinema','电影'],['high','均衡'],['low','流畅']])}
    ${select(s,'hour','天色',[[0,hours[0]],[1,hours[1]],[2,hours[2]]])}
    ${select(s,'wing','滑翔翼',plumes.map((n,i)=>[i,n]))}
    ${slider(s,'music','音乐')}${slider(s,'sound','环境与动作声')}
    ${toggle(s,'mute','全部静音')}
    ${slider(s,'sensitivity','转动灵敏度')}${toggle(s,'invert','反转上下视角')}
    ${toggle(s,'shake','镜头随转向倾斜与落地震动')}
    ${toggle(s,'guidance','方向标记与操作提示')}
    ${toggle(s,'stats','帧率与分辨率')}
    </div>
    <footer>${action('full','全屏',false,'expand')}${action('back','完成',true)}</footer>
  `,'options')
}
function help(touch:boolean){
  return part('book','旅行手册','FIELD GUIDE',`
    <p class="desc">穿过白鸥桥，向守钟人打听一封迟到的信。港口、风车和蓝瓦书屋各有一只回音铃，找到它们后，去钟楼下的铜匣投递。途中靠近金色信笺即可拾取。</p>
    <h3>行走与互动</h3>
    ${touch?
     row('走动与转向','左侧摇杆移动，拖动画面转动镜头，双指缩放')+
     row('疾跑或游泳','移动时按住奔跑图标')+row('攀爬','靠近墙面，向前移动并点跳跃。按向下图标松手')+
     row('交谈或坐下','靠近时轻点提示文字'):
     guideRow('移动和疾跑','[W][A][S][D] 移动，按住 [Shift] 加速')+
     guideRow('视角','鼠标拖动或方向键转动，滚轮缩放，[C] 回正')+
     guideRow('交谈、取铃、长椅休息','[E] 互动或继续，[Esc] 跳过对话')+
     guideRow('攀爬','面向墙壁向前跳，按 [W] 上爬，[X] 放手')}
    <h3>乘风与探索</h3>
    ${touch?row('跳跃和滑翔','轻点向上图标跳跃，空中再点展开滑翔翼。向下图标收翼'):
     guideRow('滑翔','[空格] 跳跃，空中再按一次展开滑翔翼。[X] 收翼')}
    ${touch?row('滑翔翼','在设置中切换霁雪、星汐和丹霞'):guideRow('滑翔翼','[G] 切换霁雪、星汐和丹霞，留影时也能更换')}
    ${row('上升气流','在蓝绿色风柱内按住跳跃，松开方向即可原地上升')}
    ${row('水中','向前游至码头，贴紧木桩按住跳跃攀上岸')}
    ${touch?row('海岛图与拍照','点小地图或相机图标，留影时点「随行」切换观景点'):
     guideRow('海岛图和追踪','[M] 标记或快速前往，[Q] 切换回音铃')+
     guideRow('留影','[P] 定格，[B] 切换观景点，[C] 回到身边，[H] 隐藏界面，[J] 保存 PNG，支持高清保存的设备可按 [Shift]+[J]')+
     guideRow('环境与声音','[T] 切换天色，[V] 静音，[F] 全屏')+
     guideRow('旅程','[R] 回到安全处，[Esc] 暂停，[I] 手册')}
    <h3>标准手柄</h3>
    <p class="hint">双摇杆控制移动和镜头。A 跳跃与确认，B 收翼与返回，X 互动，Y 切换目标，RB 疾跑，菜单键暂停，视图键打开海岛图。</p>
    <p class="desc">已到访的地点可在海岛图中快速前往。游戏会自动保存旅程，离开游戏后请用同一浏览器打开同一文件。</p>
    <footer>${action('back','返回',true,'back')}</footer>
  `,'help')
}
function pause(w:World){
  const {m,j}=w
  const loc=areaAt(m.p.x,m.p.z)
  const suffix=j.saveOK?'已保存至此浏览器':'浏览器未启用本地存储'
  return part('pause','稍事休息','PAUSED',`
    <p class="subhead">${loc.name}　·　${hours[w.setting.hour]}</p>
    <h3>${j.chapter}</h3>
    <p class="hint">${j.guide}</p>
    <div class="choices">
    ${action('back','继续旅程<kbd>Esc</kbd>',true,'goto')}
    ${action('map','海岛图<kbd>M</kbd>',false,'map')}
    ${action('archive','风笺与回信',false,'letter')}
    ${action('photo','留影<kbd>P</kbd>',false,'photo')}
    ${action('options','设置<kbd>O</kbd>',false,'gear')}
    ${action('help','旅行手册<kbd>I</kbd>',false,'book')}
    ${action('rescue','回到安全处<kbd>R</kbd>',false,'pin')}
    ${action('home','返回标题',false,'back')}
    </div>
    <p class="desc">${suffix}　·　${timecode(j.data.time)}</p>
  `,'pause')
}
function archive(w:World){
  const j=w.j,progress=j.data
  const items=j.letters.map((letter,i)=>`<span class="${progress.seeds&(1<<i)?'read':''}"><small>${String(i+1).padStart(2,'0')}</small> ${progress.seeds&(1<<i)?letter.name:'未寻获'}</span>`).join('')
  return part('letter','风笺与回信','LETTERS',`
    <p class="hint">已访 ${countBits(progress.visited)} / 7　　相识 ${countBits(progress.talked)} / 4　　风笺 ${j.leafCount} / 16</p>
    <h3>${j.chapter}</h3>
    ${notes.map((n,i)=>`<p class="desc"><b>${n.name}</b>　${progress.charge&(1<<i)?n.text:n.hint}</p>`).join('')}
    <div class="collection">${items}</div>
    <footer>${action('confirm','重新启程',false,'',false,'warn')}${action('back','返回',true)}</footer>
  `,'archive')
}
function map(w:World,i:number){
  const {m,j}=w,place=POI[i],d=j.data
  const visited=(n:number)=>!!(d.visited&(1<<n))
  const marks=POI.map((p,n)=>`<button class="poi ${visited(n)?'visited':''} ${i===n?'current':''}" data-go="place-${n}" title="${p.name}"><span class="lozenge"></span><span>${p.name}</span></button>`).join('')
  const track=j.target
  const explain=visited(i)?'已到访':'尚未到访'
  const wp=j.bells.map((a,n)=>{
    const won=d.charge&(1<<n),active=track?.type==='bell'&&track.index===n
    return action('bell-'+n,`<span>${a.label}</span><span>${won?'已取回':active?'追踪中':'追踪'}</span>`,false,'bell',!!won,active?'sel':'')
  }).join('')
  const canGo=visited(i)&&Math.hypot(m.p.x-place.x,m.p.z-place.z,m.p.y-w.city.floor(place.x,place.z))>1.417
  return part('map','海岛图','WINDWARD ISLE',`
    <div class="mapCols">
      <section class="atlas" aria-label="选择目的地"><canvas></canvas>${marks}
        <div class="legend"><span><i></i>目的地</span><span><i></i>上升气流</span><span><i></i>洛羽</span></div>
      </section>
      <aside>
        <h3>${j.chapter}<small>回音铃　${j.count} / 3</small></h3>
        <p class="desc">${j.guide}</p>
        <div class="choices">${j.unlocked?wp:action('unpin','追踪守钟人尤恩',false,'pin')}${j.pinned>=0&&j.unlocked?action('unpin','取消标记',false,'pin'):''}</div>
        <div class="line"></div>
        <div class="travel">
          <small>已访 ${countBits(d.visited)} / 7　　风笺 ${j.leafCount} / 16</small>
          <h3>${place.name}<small>${explain}</small></h3>
          <p class="hint">${places[i]}</p>
          <footer>${action('pin',j.pinned===i?'取消标记':'标记此处',false,'pin')}${action('travel',visited(i)?'快速前往':'需先到访',true,'goto',!canGo)}</footer>
        </div>
      </aside>
    </div>
  `,'map')
}
export function panels(name:Panel,w:World,i:number,touch:boolean){
  if(name==='map')return map(w,i)
  if(name==='pause')return pause(w)
  if(name==='help')return help(touch)
  if(name==='options')return options(w)
  if(name==='archive')return archive(w)
  if(name==='confirm')return part('letter','重新启程','NEW JOURNEY',`
    <p class="desc">这会清除本浏览器里《风铃屿》的回信、风笺和地点进度，保留画面与声音设置。确定重新开始吗？</p>
    <footer>${action('back','保留当前旅程',true)}${action('erase','清除进度并启程',false,'',false,'warn')}</footer>
    `,'confirm')
  return ''
}
