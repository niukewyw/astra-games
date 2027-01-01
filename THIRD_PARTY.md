# Credits and third-party material · 第三方说明

[niukewyw](https://github.com/niukewyw) set the design goals and visual direction, played the games and reviewed the results. GPT-6.3 Astra carried out the development and automated testing. The projects use existing engines, libraries, art tools, generative tools and the material listed below.

| Where | Material | Terms and source |
| --- | --- | --- |
| Iron Tide Exclusion | Unity 6000.6.12f1, built-in modules and packages resolved by the editor | [Unity software terms](https://unity.com/legal/editor-terms-of-service/software) and individual package licenses. See the [package manifest](games/iron-tide-exclusion/Packages/manifest.json). |
| Iron Tide Exclusion | Noto Sans CJK SC Regular 2.004, © 2014–2021 Adobe. Font file in the Unity asset pack. | [SIL Open Font License 1.1 and original source](games/iron-tide-exclusion/Documentation/NotoSansCJK-LICENSE.txt) |
| Undertow | Unreal Engine 5.9, including its runtime and Procedural Mesh Component | [Unreal Engine EULA](https://www.unrealengine.com/eula/unreal). Install the engine separately to build this project. |
| Undertow | FreeType in the Windows distribution | Portions of this software are copyright © The FreeType Project (https://freetype.org). All rights reserved. [FreeType Project License](licenses/FreeType-FTL.txt) |
| Undertow | Rasterized HUD glyphs from Noto Sans SC and Noto Serif SC. The source fonts are not bundled. | [Noto Sans SC](https://github.com/google/fonts/tree/main/ofl/notosanssc) and [Noto Serif SC](https://github.com/google/fonts/tree/main/ofl/notoserifsc), SIL OFL 1.1 |
| Tidebreak and Windbell Isle | Three.js r180 | [MIT notice](licenses/Three.js-LICENSE.txt), also embedded in both HTML builds. Development packages are resolved from each lockfile. |
| Tidebreak | Color and normal maps from [Rock Face 03](https://polyhaven.com/a/rock_face_03) | Poly Haven [CC0](https://polyhaven.com/license). See the [asset notes](games/tidebreak/docs/掠潮素材.md). |
| Windbell Isle | Photographic surface textures and sky in `assets/surfaces/*.jpg` | Poly Haven [CC0](https://polyhaven.com/license). [Individual sources and art notes](games/windbell-isle/docs/风铃屿素材.md) include the sky and twelve material sets. |
| Windbell Isle | Google MediaPipe [canonical face model](https://github.com/google-ai-edge/mediapipe/blob/master/mediapipe/modules/face_geometry/data/canonical_face_model.obj), preserved in [the project](games/windbell-isle/assets/cast/canonical_face_model.obj) | [Apache 2.0](games/windbell-isle/docs/licenses/MediaPipe-LICENSE.txt). The [conversion script](games/windbell-isle/tools/faces.mjs) registers and reshapes the face for the portraits, converts its topology and UVs, and emits [mesh data](games/windbell-isle/src/meshdata.ts). The game also subdivides the surface. Notice and changes are embedded in the HTML. |

Undertow uses Unreal® Engine. Unreal® is a trademark or registered trademark of Epic Games, Inc. in the United States of America and elsewhere.

Unreal® Engine, Copyright 1998 – 2027, Epic Games, Inc. All rights reserved.

The engines, SDKs and development tools must be obtained from their respective providers. The Windows archives include the runtime components required to run each game, along with their notices. [Windows player terms](WINDOWS-TERMS.md) concern those builds. The [MIT grant](LICENSE) and [asset license](ASSET-LICENSE.md) apply to the project's own contributions.

## 制作与署名

项目使用了 Blender、ImageGen、Sound 等工具。上表列出第三方素材和组件的来源、用途与许可。Unity、虚幻引擎、运行库、字体以及第三方模型和贴图均保留原有许可。开发者需要自行安装相应引擎。Windows 试玩包随附运行库使用说明。两个单文件网页游戏在 HTML 中保留第三方许可与必要的修改说明。
