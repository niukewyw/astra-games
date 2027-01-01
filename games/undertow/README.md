# Undertow · 沉潮线

**Unreal Engine 5.9 · C++ · Single-player mech combat · R210**  
[Download for Windows x64](https://github.com/niukewyw/astra-games/releases/download/v1.0.0/Undertow-Windows-x64.zip) · [Build](../../docs/BUILDING.md#unreal) · [All four games](../../README.md)

![An escort mech intercepts a charging creature on a volcanic coast](../../media/undertow/ferry.jpg)

Keep the ferry afloat. Meet the first monster out in the channel so that when it pushes you back, you still have room to recover. You can move from the cockpit to an overhead view while the fight is happening.

先看渡轮，再看巨兽。尽量从两者之间迎上去，给自己留出被撞退后的起身距离。风暴港、白昼冰峡和熔冠列岛都支持单机迎击、孤舰突围和联合防卫。联合防卫中另外两台机甲由电脑驾驶。

## Leave the dock · 第一次出击

Extract the full ZIP and launch `Undertow/Undertow.exe`. Keep the adjacent Engine and Undertow directories together. There is an illustrated Chinese manual, `驾驶手册.html`, beside the executable.

Select **出动**. For the first sortie, pick **破潮 / 葬礁 / 风暴港 / 单机迎击 / 近海**. Use **W/S** to select a row and **A/D** to change it. Press **F** to deploy. Switch to the sword with **2**, hold right click to charge and release at close range.

完整解压，双击外层 `Undertow.exe`。推荐先选「破潮、葬礁、风暴港、单机迎击、近海」。按 **F** 驶离船坞，按 **2** 换重剑，按住右键蓄力，逼近后松开。

| Input | Action | 操作 |
| --- | --- | --- |
| 1 · 2 · 3 | Tether, melee weapon, ranged weapon | 索具、近战、远程 |
| R | Cycle targets | 切换目标 |
| Space · Shift | Counter a frontal attack, recover after a knockdown | 反制、倒地后辅助起身 |
| C · Z | Cockpit and overhead views | 驾驶舱、俯瞰 |
| Esc | Pause and open the manual | 暂停查看手册 |

<p>
<img src="../../media/undertow/storm.jpg" width="49%" alt="A horned monster closes on the ferry in Storm Harbor">
<img src="../../media/undertow/fjord.jpg" width="49%" alt="A mech meets a winged creature under the fjord bridge">
</p>
<p>
<img src="../../media/undertow/formation.jpg" width="49%" alt="Overhead view of a fleet battle">
<img src="../../media/undertow/cockpit.jpg" width="49%" alt="A monster framed in the cockpit windshield">
</p>

## Three ways to intercept · 三台机甲

**破潮** · Lunge cable, heavy sword and triple-barrel shotgun. Close the gap before the creature reaches the ferry.  
突进钉索、破舰重剑、三管霰炮。抢先拦在渡轮前方。

<p>
<img src="../../media/undertow/breaker.jpg" width="49%" alt="破潮 and its heavy sword in the hangar">
<img src="../../media/undertow/blade.jpg" width="49%" alt="Sword strike against an armored sea monster">
</p>

**沉岳** · Grappling winch, hydraulic hammer and twin depth cannons. Pull an opening into hammer range.  
抓钩绞盘、液压重锤、双联深弹炮。先拉近距离，再举锤。

<p>
<img src="../../media/undertow/anchor.jpg" width="49%" alt="沉岳 and its yellow hydraulic hammer">
<img src="../../media/undertow/hammer.jpg" width="49%" alt="A raised hammer in the icy channel">
</p>

**掠星** · Pulse chain, twin arc blades and a railgun. Swap from a broadside shot to a close cut.  
脉冲锁链、双弧刃、潮汐电磁炮。远处开火，贴身换刃。

<p>
<img src="../../media/undertow/comet.jpg" width="49%" alt="掠星 with both blades drawn">
<img src="../../media/undertow/dual-blades.jpg" width="49%" alt="Close-range interception beside the volcanic shore">
</p>

## Code paths · 工程入口

- [Game mode](Source/Undertow/TideMode.cpp), [combat logic](Source/Undertow/Melee.cpp) and [task groups](Source/Undertow/TaskGroup.cpp)
- [Hull contact](Source/Undertow/HullContact.inl), [ferry flow](Source/Undertow/HarbourHullFlow.h) and [wave spectrum](Source/Undertow/SeaSpectrum.inl)
- [Shaders](Tools/Shaders), [engine checks](Tools/RunChecks.ps1) and [standalone mechanics checks](Evidence/Mechanics)

The 1v1, 1v3 and 3v3 modes all run locally. Close contact may briefly stall a unit or obscure the camera. [Test scope and limits](../../docs/DEVELOPMENT.md) · [Credits](../../THIRD_PARTY.md)

首次打开工程前先[还原素材](../../docs/BUILDING.md#assets)。密集交战时偶尔会短暂停步或出现局部穿插。视野被遮挡时可以按 **C** 或 **Z** 调整观察角度。
