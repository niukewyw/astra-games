# Inside Astra Games · 开发记录

[Games](../README.md) · [中文首页](../README.zh-CN.md) · [Reproduce the checks](BUILDING.md)

**All four games were developed autonomously from start to finish by GPT-6.3 Astra.** [niukewyw](https://github.com/niukewyw) defined the gameplay and art direction, provided feedback from playtests and accepted the builds. Astra wrote and revised code, made and integrated content, ran automated checks, investigated failures and packaged the demos.

**四款游戏均由 GPT-6.3 Astra 全程自主开发。** niukewyw 负责玩法和美术方向、试玩反馈与验收。Astra 负责具体实现、素材制作与集成、自动化测试、问题定位和版本打包。开发中用到了 Unity、虚幻引擎、Three.js、Blender、ImageGen 和 Sound 等工具。第三方素材来源列在[署名页](../THIRD_PARTY.md)。

## Four implementation notes · 四个实现细节

### The moving shortcut · 会改变路线的掩体

In Iron Tide Exclusion, a single mechanism changes which routes are open to both sides. Start with the [console](../games/iron-tide-exclusion/Assets/Scripts/Environment/BathyalConsole.cs) and follow the [winch](../games/iron-tide-exclusion/Assets/Scripts/Environment/BathyalWinch.cs). The player can also change a projectile’s return path by walking. See how the [returning disc](../games/iron-tide-exclusion/Assets/Scripts/Combat/ReturnRotor.cs) updates after the operator moves, independently of its [visual model](../games/iron-tide-exclusion/Assets/Scripts/Presentation/RotorFlightView.cs).

在《铁潮禁区》里，同一个位置可以是掩体，也可以是敌人接近玩家的路线。另一个例子是磁返轮。玩家横移改变了接取点，回程扫过的目标也会改变。飞行判定与画面表现分别由两个脚本处理。

### Keeping the ferry in play · 渡轮如何参与战斗

Undertow samples each pontoon at the bow, stern and outer edge. This lets the water respond differently on the two sides as the hull turns. The [hull flow data](../games/undertow/Source/Undertow/HarbourHullFlow.h), [harbor motion](../games/undertow/Source/Undertow/HarbourKinetics.cpp) and [water interaction](../games/undertow/Source/Undertow/WaterLoad.cpp) provide three starting points.

《沉潮线》把浮筒的艏、艉、外缘分开采样。渡轮挨撞转向时，两舷相对水流随船体改变。下面这张图来自发布源码重新编译后，在引擎内运行的自动演练。

![Undertow running from the restored project, with the ferry behind the mech](../media/undertow/build-check.png)

*Captured during a scripted run of the rebuilt UndertowEditor project. The remaining screenshots in the collection also come from the games. Some use inspection or photo modes.*

### The last metre above the water · 距离浪尖还有多远

Tidebreak simulates flight at 120 Hz. Sixteen contact points span the fuselage and wings. The lowest point relative to the waves matters for boost, so a bank can take away your safety margin even when the fuselage stays high. Compare [flight](../games/tidebreak/src/flight.ts), [water](../games/tidebreak/src/ocean.ts) and [input replays](../games/tidebreak/tools/flight-check.mjs).

《掠潮》用 16 个接触点检查机身和机翼与浪面的距离。侧倾时，机身还有高度，翼尖可能已经碰水。回放测试覆盖两侧翼尖先后触水产生的不同反应。

### One island, several routes · 同一封信的不同走法

Windbell Isle tracks the three bells independently. The [quest](../games/windbell-isle/src/journey.ts) can accept any collection order while the [movement system](../games/windbell-isle/src/travel.ts) handles gliding, climbing and swimming. A [scripted route](../games/windbell-isle/tools/dry-route.mjs) exercises the journey and checks the result without rendering the town.

《风铃屿》的三只铃可以按任意顺序收取。任务进度与移动状态分别记录。沿街走、从屋顶落下，或者先游到码头，都可以继续同一封信的投递。

## What was checked for v1.0.0 · 发布复测

| Project | Checks run from the publication copy |
| --- | --- |
| Iron Tide Exclusion | Unity 6000.6.12f1 passed 1,222 of 1,222 EditMode tests and built a Windows release player. |
| Undertow | Unreal 5.9 built the Win64 editor target. Six engine suites passed 1,145 checks. The game rendered six scripted views. Joint registration and the regenerated harbor collision data passed separate checks. |
| Tidebreak | Clean npm install, type check, offline build, flight replay, desktop and touch controls, restart, sound controls and 3840 × 2160 photo export passed. |
| Windbell Isle | Clean npm install, type check, offline build, movement and collision checks, 56,400 walking steps, delivery route, saves, photo export, eight viewport layouts and multitouch passed. |

The Unreal suites cover contact and combat (346), water (32), controls (520), movement (45), opponent behavior (111) and formations (91). The standalone C++ runner repeated the 346 combat checks. Those repeated checks are counted once. Browser tests on desktop Edge reported no remote requests or page errors for either HTML game. Simulated touch input does not establish compatibility with every phone or tablet.

两款网页游戏在 Edge 离线测试中都没有远程请求或页面错误。触屏测试采用模拟输入。Unity 通过 1,222 项编辑器测试并重新构建了 Windows 版。虚幻引擎工程通过 1,145 项检查，并渲染了六个自动演练视图。独立 C++ 检查里重复执行的 346 项没有重复计数。

The Windows downloads preserve the game files from the completed builds, with license and credit files added for publication. The two HTML downloads were rebuilt from the published sources. The archive installer was also tested by restoring and checking 1,079 files from three ZIPs, including the bundled font license.

Windows 试玩包保留原交付版本中的游戏文件，补充随包许可与署名。两款 HTML 试玩包由本次公开源码重新构建。两个工程的三个素材压缩包共 1,079 个文件，含随包字体许可，均在本地完成还原与校验。

## Limits and scope · 已知限制

- **Undertow** — In the original R210 stress runs, 26 of 243 routes included an active unit holding a pose for more than 0.15 seconds. The longest recorded hold was about 0.77 seconds. Dense contact can also obscure the camera or cause armor and weapons on the same rig to overlap.
- **Browser games** — First launch includes texture decoding and shader compilation. Save data is local to the browser and may depend on the location of the HTML file. Keep the same browser and path for a continuing save.
- **Repository scope** — This collection contains game projects, runtime assets, selected production tools and tests. The original development chats, local SDKs, scratch work, editor caches, raw recordings and intermediate art revisions are excluded.

《沉潮线》原 R210 版本的 243 条压力路线中，有 26 条出现存活单位连续停步超过 0.15 秒，最长约 0.77 秒。密集接触时可能遮挡镜头，机甲自身部分装甲与武器偶尔会穿插。两款网页游戏首次加载需要解码贴图和编译着色器，存档与浏览器和文件位置有关。

仓库提供游戏工程、运行素材、部分制作工具与测试。开发会话、本机 SDK、缓存、原始录像和美术中间版本不在发布范围内。
