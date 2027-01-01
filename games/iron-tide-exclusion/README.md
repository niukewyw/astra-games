# Iron Tide Exclusion · 铁潮禁区

**Unity 6 · C# · Single-player PvE**  
[Download for Windows x64](https://github.com/niukewyw/astra-games/releases/download/v1.0.0/Iron-Tide-Exclusion-Windows-x64.zip) · [中文操作手册](Documentation/PlayerGuide.txt) · [Build](../../docs/BUILDING.md#unity) · [All four games](../../README.md)

![First-person rifle fire on the seafloor, with the bell suspended over a crossing](../../media/iron-tide-exclusion/diving-bell.jpg)

In the deep-sea dome, press **E** at the arrow panel to lift the diving bell. The opening lets you flank a patrol. The same opening gives a charging enemy a straight line to you. Drop the bell again for cover.

在深海穹舱，中央圆台旁的箭头台能控制潜水钟。升起它，敌我双方都能抄近道。放下它，钟体就是掩体。切换视角，再看一次刚刚走过的路线。

## First sortie · 第一局

Extract the complete archive and run `IronTideExclusion.exe`. Choose **选择战区**, press **5** for 云海阵列 and start with 全域清剿 / 休闲. Shoot the blue core in the collector ring three times with your rifle. Watch what happens when enemies move into view.

完整解压后运行 `IronTideExclusion.exe`。推荐从「云海阵列 / 全域清剿 / 休闲」开始。向集电环里的蓝色球芯连开三枪，等敌人进入视野。六张地图、三种玩法、三档难度，一共 54 种组合。也可以撑过五波进攻，或按顺序争夺三个据点。

| Input | Action | 操作 |
| --- | --- | --- |
| WASD · Mouse | Move, aim with right click and shoot with left click | 移动、右键瞄准、左键开火 |
| V · B | Switch first person / over the shoulder, swap shoulders | 切换视角、换肩 |
| 1 · 2 · 3 | Rifle, shotgun, railgun | 步枪、霰弹枪、电磁炮 |
| X · G | Cycle equipment and throw. Press G again to recall the R8 | 切换投掷物、投出或提前召回磁返轮 |
| 5 · T | Equip the D8 hammer or hold the T6 shield | 取出振击锤、按住举盾 |
| Q · E | Pulse, interact or resupply | 战术脉冲、互动或补给 |

<p>
<img src="../../media/iron-tide-exclusion/stratus.jpg" width="49%" alt="Over-the-shoulder view of the chargeable ring">
<img src="../../media/iron-tide-exclusion/moonport.jpg" width="49%" alt="A moon port firefight under a ringed planet">
</p>
<p>
<img src="../../media/iron-tide-exclusion/forge.jpg" width="49%" alt="Inside the lit control zone in the foundry">
<img src="../../media/iron-tide-exclusion/deployment.jpg" width="49%" alt="Map selection and mission setup">
</p>

## Three things to try · 装备与敌人

**D8** · Hold the right mouse button and release to slam. The wave starts at surface contact. [Strike logic](Assets/Scripts/Combat/D8Strike.cs) · [Weapon motion](Assets/Scripts/Player/D8Motion.cs)  
按住右键蓄力后松开。锤头接触地面才会产生冲击波。

<p>
<img src="../../media/iron-tide-exclusion/hammer.jpg" width="49%" alt="D8 hammer in the inspection viewer">
<img src="../../media/iron-tide-exclusion/impact.jpg" width="49%" alt="D8 at the instant of ground contact">
</p>

**T6** · Face an incoming shot, hold **T**, then release to counter. A 0.4-second timing window rewards a late block. [Guard](Assets/Scripts/Combat/T6Guard.cs) · [Counter](Assets/Scripts/Combat/T6Counter.cs)  
正面接住攻击，松开 T 反击。看准时机格挡可以多攒两格能量。

<p>
<img src="../../media/iron-tide-exclusion/shield.jpg" width="49%" alt="T6 emitter face and rim">
<img src="../../media/iron-tide-exclusion/discharge.jpg" width="49%" alt="T6 raised in first person">
</p>

**盾鳐** · Step sideways when the fan-shaped warning appears. Use **Q** to open the armor, then aim at the vertical pupil or the pink tail fins. [Enemy behavior](Assets/Scripts/AI/MantleHunt.cs) · [Attack telegraph](Assets/Scripts/Presentation/MantleWarning.cs)  
盾鳐蓄力时横移避开扇形压波。用战术脉冲开甲，瞄准竖瞳或粉色尾鳍。

<p>
<img src="../../media/iron-tide-exclusion/manta.jpg" width="49%" alt="Manta enemy with its central pupil exposed">
<img src="../../media/iron-tide-exclusion/warning.jpg" width="49%" alt="Combat view as the player approaches a manta">
</p>

## Code paths · 工程入口

- [Arena scene](Assets/Scenes/Arena.unity) and [editor build entry](Assets/Scripts/Editor/ProjectBuilder.cs)
- [Diving bell mechanism](Assets/Scripts/Environment/BathyalWinch.cs) and [control panel](Assets/Scripts/Environment/BathyalConsole.cs)
- [Mission rules](Assets/Scripts/Mission/ArenaRules.cs), [returning disc](Assets/Scripts/Combat/ReturnRotor.cs) and [EditMode tests](Assets/Tests/EditMode)

Restore the Unity asset pack before opening the editor. **首次导入前请先[还原素材](../../docs/BUILDING.md#assets)。** [Credits and licenses](../../THIRD_PARTY.md)
