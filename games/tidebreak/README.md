# Tidebreak · 掠潮

**Three.js · TypeScript · Offline time trial**  
[Download Tidebreak.html · 16.3 MiB](https://github.com/niukewyw/astra-games/releases/download/v1.0.0/Tidebreak.html) · [Art and sound](docs/掠潮素材.md) · [All four games](../../README.md)

![The VX-07 in the morning light over the first stretch of the strait](../../media/tidebreak/dawn.jpg)

Fly the VX-07 through **24 gates in 6.24 km**. Dropping to roughly two to five metres above the water charges the boost. Bank too hard and a wingtip can touch a crest, dragging the nose off course. An S run takes **55 seconds or less**, including penalties.

驾驶 VX-07 雨燕，从晨曦海湾穿过裂谷回廊，飞向天际海峡。贴水约 2 至 5 米能快速充能。转弯压得太低，一侧翼尖就会先碰到浪，机头也随之偏转。含罚时不超过 **55 秒** 即可拿到 S。

## One lap · 第一圈

Open the downloaded HTML in desktop Edge or Chrome with WebGL 2 and hardware acceleration enabled. Press **Enter**. Follow the cyan rings and look for a yellow finish gate. Try an unboosted pass first, then race your saved ghost.

下载 HTML 后用开启硬件加速的 Edge 或 Chrome 打开，按 **Enter** 开赛。青色航门是当前目标，黄色航门是终点。普通穿门回充 22%，穿过中心回充 33%。漏门加 2 秒，撞岩壁加 1 秒。个人最佳和影子机存放在浏览器中，建议固定文件位置。

| Input | Action | 操作 |
| --- | --- | --- |
| A / D · W / S | Turn and change altitude | 转向、升降 |
| Space · Shift | Boost and brake | 推进、减速 |
| C · H | Change camera, hide instruments | 换镜头、隐藏仪表 |
| P · J | Enter photo mode and save a shot | 定格留影、保存照片 |

<p>
<img src="../../media/tidebreak/engine.jpg" width="49%" alt="Close view of the VX-07 and its two engines">
<img src="../../media/tidebreak/nose.jpg" width="49%" alt="Forward camera approaching a ring above the channel">
</p>
<p>
<img src="../../media/tidebreak/gates.jpg" width="49%" alt="The race HUD during a high-speed bank">
<img src="../../media/tidebreak/finish.jpg" width="49%" alt="Finish screen with an S rating and a split time">
</p>

## Build and inspect · 构建与源码

From this directory, use Node.js and npm. Run the build before testing. The browser checks use locally installed Edge by default, or set `BROWSER=chrome` to use Chrome.

在当前目录运行以下命令。正式版生成在 `index.html`，可以单独复制到别处。测试默认使用本机 Edge，可将环境变量 `BROWSER` 设为 `chrome`。

~~~sh
npm ci
npm run check
npm run build
npm test
~~~

- [Flight dynamics](src/flight.ts) · 120 Hz simulation and contact points on the fuselage and wings.
- [Course](src/course.ts) and [race rules](src/race.ts) · gates, penalties, boost and ghost replay.
- [Flight checks](tools/flight-check.mjs) and [browser tests](tools/test.mjs) · physics, input, offline startup and photo export.

[Licenses and credits](../../THIRD_PARTY.md) · [Development notes](../../docs/DEVELOPMENT.md)
