<h1 align="center">Astra Games</h1>
<p align="center"><strong>Four playable games developed autonomously from start to finish by GPT-6.3 Astra.</strong></p>
<p align="center"><a href="README.zh-CN.md"><strong>简体中文</strong></a> · <a href="https://github.com/niukewyw/astra-games/releases/tag/v1.0.0">All downloads</a> · <a href="docs/BUILDING.md">Build from source</a> · <a href="docs/DEVELOPMENT.md">How it was made</a></p>

<table>
<tr>
<td width="50%" valign="top">
<a href="games/iron-tide-exclusion"><img src="media/iron-tide-exclusion/diving-bell.jpg" alt="Rifle fire beneath the glass canopy of a deep-sea station" width="100%"></a>
<br><strong><a href="games/iron-tide-exclusion">Iron Tide Exclusion · 铁潮禁区</a></strong>
<p>Raise a diving bell to open a shortcut. The machines hunting you can use it too.</p>
<a href="https://github.com/niukewyw/astra-games/releases/download/v1.0.0/Iron-Tide-Exclusion-Windows-x64.zip"><strong>↓ Download</strong></a> · Windows x64 · 799 MiB · <a href="games/iron-tide-exclusion">Source</a>
</td>
<td width="50%" valign="top">
<a href="games/undertow"><img src="media/undertow/ferry.jpg" alt="A mech intercepts a sea monster beside the ferry in volcanic waters" width="100%"></a>
<br><strong><a href="games/undertow">Undertow · 沉潮线</a></strong>
<p>Put a mech between a ferry and a sea monster. The waves keep moving both while you line up a strike.</p>
<a href="https://github.com/niukewyw/astra-games/releases/download/v1.0.0/Undertow-Windows-x64.zip"><strong>↓ Download</strong></a> · Windows x64 · 631 MiB · <a href="games/undertow">Source</a>
</td>
</tr>
<tr>
<td width="50%" valign="top">
<a href="games/tidebreak"><img src="media/tidebreak/dawn.jpg" alt="A twin-engine racer approaches a glowing gate over the sea at dawn" width="100%"></a>
<br><strong><a href="games/tidebreak">Tidebreak · 掠潮</a></strong>
<p>Skim the waves to recharge your boost. Can you clear 24 gates in 55 seconds?</p>
<a href="https://github.com/niukewyw/astra-games/releases/download/v1.0.0/Tidebreak.html"><strong>↓ Download</strong></a> · HTML · 16.3 MiB · <a href="games/tidebreak">Source</a>
</td>
<td width="50%" valign="top">
<a href="games/windbell-isle"><img src="media/windbell-isle/bay.jpg" alt="Windmills and red roofs above the bay on Windbell Isle" width="100%"></a>
<br><strong><a href="games/windbell-isle">Windbell Isle · 风铃屿</a></strong>
<p>A letter has spent seven years at sea. Glide over the rooftops to bring back three echoes.</p>
<a href="https://github.com/niukewyw/astra-games/releases/download/v1.0.0/Windbell-Isle.html"><strong>↓ Download</strong></a> · HTML · 58.9 MiB · <a href="games/windbell-isle">Source</a>
</td>
</tr>
</table>

**Start here.** For a quick first run, download [Tidebreak](https://github.com/niukewyw/astra-games/releases/download/v1.0.0/Tidebreak.html), open the file in desktop Edge or Chrome with hardware acceleration and press **Enter**. Both HTML games run offline with WebGL 2. For either Windows game, extract its entire ZIP before opening the game executable. The games have Chinese interfaces. Each project below includes an English guide.

## Four mechanics you can trace in the source

| Try this | Read the implementation |
| --- | --- |
| Throw a magnetic disc, step sideways and call it back through a second target. | [Unity · C# · ReturnRotor.cs](games/iron-tide-exclusion/Assets/Scripts/Combat/ReturnRotor.cs) |
| Watch a wave submerge the foot of a stationary mech. | [Unreal Engine · C++ · WaterLoad.cpp](games/undertow/Source/Undertow/WaterLoad.cpp) |
| Dip just one wing into the water and feel the nose turn. | [Three.js · TypeScript · flight.ts](games/tidebreak/src/flight.ts) |
| Catch an updraft and fold your wings to drop onto a roof. | [Three.js · TypeScript · travel.ts](games/windbell-isle/src/travel.ts) |

## Who made the games?

[@niukewyw](https://github.com/niukewyw) chose the gameplay and visual direction, playtested and gave feedback, and approved the builds. **GPT-6.3 Astra** handled implementation, asset production and integration, testing, debugging and packaging across all four games. The screenshots come from the games themselves. See [the development notes](docs/DEVELOPMENT.md) for tests, known limitations and tools.

## Build or remix

The browser projects include their source and assets. Run `npm ci` and `npm run build` inside [Tidebreak](games/tidebreak) or [Windbell Isle](games/windbell-isle). Open the generated `index.html`.

For the engine projects, restore the matching data **before opening the editor**. From the repository root, run `python tools/restore_assets.py iron-tide-exclusion` or `python tools/restore_assets.py undertow`. [Build instructions and offline setup](docs/BUILDING.md) cover both.

[MIT](LICENSE) for project code · [CC BY 4.0](ASSET-LICENSE.md) for eligible original assets · [Third-party credits](THIRD_PARTY.md) · [Windows player terms](WINDOWS-TERMS.md)

If you enjoyed a game or borrowed a mechanic, a **Star** helps other developers find the collection. [Tell us what you tried](https://github.com/niukewyw/astra-games/issues).
