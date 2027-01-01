# Windbell Isle · 风铃屿

**Three.js · TypeScript · Offline exploration**  
[Download Windbell-Isle.html · 58.9 MiB](https://github.com/niukewyw/astra-games/releases/download/v1.0.0/Windbell-Isle.html) · [Art and sound](docs/风铃屿素材.md) · [All four games](../../README.md)

![The walled town and windmills above the southern bay](../../media/windbell-isle/bay.jpg)

A letter has drifted at sea for seven years. Its address reads “To the person coming home.” You are the courier. The lighthouse bell has fallen silent, so the islanders have put their replies into three smaller bells. Find them in any order and carry the sound home.

信使洛羽带来一封在海上漂了七年的信。收件人一栏只写着「寄给回家的人」。雾封住了航路，长明钟也哑了。港口、风车和书屋各留着一只回音铃，里面藏着岛民的回信。

## Find the bell keeper · 先去见守钟人

Open the downloaded HTML in desktop Edge or Chrome with hardware acceleration and WebGL 2. Allow a moment for the town to be built. Press **Enter**, follow the downhill path over the white bridge and enter the south gate. Look to the left and press **E** near 尤恩.

在开启硬件加速的 Edge 或 Chrome 里打开下载的 HTML，等城镇载入。按 **Enter** 启程，沿向阳坡走下去，过白鸥桥，从南门进城，向左找守钟人尤恩。岛上有 7 个地点、13 位可交谈的居民和 16 枚风笺。进度保存在浏览器中，建议固定文件位置。

| Input | Action | 操作 |
| --- | --- | --- |
| WASD · Shift · Drag | Move, sprint, turn the camera | 移动、加速、拖动视角 |
| Space · Space in air | Jump, then open the glider | 跳跃、空中再按展开滑翔翼 |
| E · Q · M | Interact, switch tracked bell, open the map | 互动、切换追踪、打开海岛图 |
| G | Cycle three pairs of wings | 切换霁雪、星汐、丹霞 |
| P · T · H | Photo mode, time of day, hide the interface | 定格留影、切换时段、隐藏界面 |

<p>
<img src="../../media/windbell-isle/pier.jpg" width="49%" alt="Talking to a resident beside the boats on the pier">
<img src="../../media/windbell-isle/starlight.jpg" width="49%" alt="Blue and violet wings above the market roofs">
</p>
<p>
<img src="../../media/windbell-isle/sunset.jpg" width="49%" alt="Golden wings against the town at sunset">
<img src="../../media/windbell-isle/bell.jpg" width="49%" alt="The town clock after dark">
</p>

**Try the blue-green updrafts.** Stand in the middle, let go of the direction keys and hold Space. Aim for a roof once the town drops away.

站在蓝绿色风柱中心，松开方向键并按住空格。等屋檐落到脚下，再朝想去的方向滑翔。

## Build and inspect · 构建与源码

Use Node.js and npm in this directory. The tests use installed Edge or, with `BROWSER=chrome`, installed Chrome. The compiled `index.html` contains the entire playable game.

在当前目录运行以下命令。产出的 `index.html` 可以单独离线运行。浏览器测试使用本机 Edge 或 Chrome。

~~~sh
npm ci
npm run check
npm run build
npm test
~~~

- [Travel](src/travel.ts) · walking, clinging, jumping, swimming, gliding and updrafts.
- [Journey](src/journey.ts) and [map](src/chart.ts) · dialogue, delivery progress and places.
- [Wings](src/wing.ts) and [town clock](src/horology.ts) · feather geometry and mechanical detail.
- [Physics](tools/physics.mjs), [delivery route](tools/dry-route.mjs) and [offline tests](tools/test.mjs) · movement, navigation and save handling.

[Licenses and credits](../../THIRD_PARTY.md) · [Development notes](../../docs/DEVELOPMENT.md)
