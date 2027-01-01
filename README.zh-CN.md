<h1 align="center">Astra Games · 四款游戏开源合集</h1>
<p align="center"><strong>四款游戏均由 GPT-6.3 Astra 全程自主开发。</strong></p>
<p align="center"><a href="README.md"><strong>English</strong></a> · <a href="https://github.com/niukewyw/astra-games/releases/tag/v1.0.0">全部试玩包</a> · <a href="docs/BUILDING.md">从源码构建</a> · <a href="docs/DEVELOPMENT.md">开发与测试记录</a></p>

<table>
<tr>
<td width="50%" valign="top">
<a href="games/iron-tide-exclusion"><img src="media/iron-tide-exclusion/diving-bell.jpg" alt="深海穹舱的潜水钟与第一人称交火" width="100%"></a>
<br><strong><a href="games/iron-tide-exclusion">铁潮禁区 · Iron Tide Exclusion</a></strong>
<p>在深海穹舱升起潜水钟，给自己和追兵同时开一条近路。</p>
<a href="https://github.com/niukewyw/astra-games/releases/download/v1.0.0/Iron-Tide-Exclusion-Windows-x64.zip"><strong>↓ 下载</strong></a> · Windows x64 · 799 MiB · <a href="games/iron-tide-exclusion">源码</a>
</td>
<td width="50%" valign="top">
<a href="games/undertow"><img src="media/undertow/ferry.jpg" alt="熔冠列岛的机甲拦截巨兽，右侧为渡轮" width="100%"></a>
<br><strong><a href="games/undertow">沉潮线 · Undertow</a></strong>
<p>把机甲挡在巨兽和渡轮之间。抓钩拉紧时，海浪还在推着船走。</p>
<a href="https://github.com/niukewyw/astra-games/releases/download/v1.0.0/Undertow-Windows-x64.zip"><strong>↓ 下载</strong></a> · Windows x64 · 631 MiB · <a href="games/undertow">源码</a>
</td>
</tr>
<tr>
<td width="50%" valign="top">
<a href="games/tidebreak"><img src="media/tidebreak/dawn.jpg" alt="双引擎飞行器迎着晨曦冲向第一个航门" width="100%"></a>
<br><strong><a href="games/tidebreak">掠潮 · Tidebreak</a></strong>
<p>贴着浪尖给推进器充能。穿过 24 道航门，试试能否跑进 55 秒。</p>
<a href="https://github.com/niukewyw/astra-games/releases/download/v1.0.0/Tidebreak.html"><strong>↓ 下载</strong></a> · HTML · 16.3 MiB · <a href="games/tidebreak">源码</a>
</td>
<td width="50%" valign="top">
<a href="games/windbell-isle"><img src="media/windbell-isle/bay.jpg" alt="南湾、白色风车和红顶小镇" width="100%"></a>
<br><strong><a href="games/windbell-isle">风铃屿 · Windbell Isle</a></strong>
<p>一封信在海上漂了七年。飞过屋脊，在港口、风车和书屋找回三声回音。</p>
<a href="https://github.com/niukewyw/astra-games/releases/download/v1.0.0/Windbell-Isle.html"><strong>↓ 下载</strong></a> · HTML · 58.9 MiB · <a href="games/windbell-isle">源码</a>
</td>
</tr>
</table>

**第一次玩，推荐从《掠潮》开始。** 下载[单文件 HTML](https://github.com/niukewyw/astra-games/releases/download/v1.0.0/Tidebreak.html)，用开启硬件加速的桌面版 Edge 或 Chrome 打开，按 **Enter** 开赛。两款前端游戏都能离线运行，需要 WebGL 2。两款 Windows 游戏请完整解压后再启动。点击上方实机截图可以查看每款游戏的操作说明、更多画面和源码。

## 从一个手感细节读起

| 试一试 | 对应实现 |
| --- | --- |
| 磁返轮扔出去以后横移，再召回，让它在回程扫到另一个目标。 | [Unity · C# · 磁返轮的飞行与碰撞](games/iron-tide-exclusion/Assets/Scripts/Combat/ReturnRotor.cs) |
| 让机甲停在浅水中，观察浪峰淹过踝甲时的变化。 | [虚幻引擎 · C++ · 水面受力](games/undertow/Source/Undertow/WaterLoad.cpp) |
| 侧倾时只用一侧翼尖碰水，观察机头怎样偏转。 | [Three.js · TypeScript · 飞行动力学](games/tidebreak/src/flight.ts) |
| 在风柱中心展翼升空，接近屋顶时收翼落地。 | [Three.js · TypeScript · 移动与滑翔](games/windbell-isle/src/travel.ts) |

## 人与 AI 各做了什么

[@niukewyw](https://github.com/niukewyw) 确定玩法和美术方向，试玩、提出反馈并验收版本。**GPT-6.3 Astra 全程自主执行开发**，包括代码实现、素材制作与集成、测试、修复和打包。上面的图片都来自游戏实机。可在[开发记录](docs/DEVELOPMENT.md)查看具体用到的工具、验证方法和已知问题。

## 自己构建或二次开发

前端项目已包含源码和素材。进入[《掠潮》](games/tidebreak)或[《风铃屿》](games/windbell-isle)的目录，依次执行 `npm ci`、`npm run build`，打开生成的 `index.html` 即可。

两个引擎项目请在**第一次打开编辑器前**还原素材。在仓库根目录执行 `python tools/restore_assets.py iron-tide-exclusion` 或 `python tools/restore_assets.py undertow`。也可以先手动下载工程素材包，详见[构建与离线还原指南](docs/BUILDING.md)。

[自有代码 MIT](LICENSE) · [可授权原创素材 CC BY 4.0](ASSET-LICENSE.md) · [第三方说明](THIRD_PARTY.md) · [Windows 试玩包说明](WINDOWS-TERMS.md)

如果有一款游戏让你想再来一局，或者有一段代码帮到了你，欢迎点个 **Star**。也欢迎在 [Issues](https://github.com/niukewyw/astra-games/issues) 留下你的玩法、成绩或复现步骤。
