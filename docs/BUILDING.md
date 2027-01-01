# Build from source · 从源码构建

[English overview](../README.md) · [中文首页](../README.zh-CN.md) · [Play without building](https://github.com/niukewyw/astra-games/releases/tag/v1.0.0)

Use a short path with ASCII characters on Windows, such as `E:\Dev\astra-games`. A non-ASCII checkout path caused an MSVC C1083 error while creating an Unreal Engine precompiled header on the release test machine. Taking the same project to an ASCII path resolved it.

Windows 建议使用简短的英文路径。实测在包含中文的目录下，虚幻引擎编译预编译头时遇到了 MSVC C1083，换到英文路径后通过。

~~~sh
git clone https://github.com/niukewyw/astra-games.git
cd astra-games
~~~

## Browser

[Tidebreak](../games/tidebreak) and [Windbell Isle](../games/windbell-isle) are independent npm projects. Both were checked using Node.js 24, npm 11 and desktop Edge. From **one** game directory, run the following.

两款网页游戏各有自己的依赖锁文件。先进入 `games/tidebreak` 或 `games/windbell-isle`，然后执行以下命令。源码和素材已在仓库中，不需要下载引擎素材包。

~~~sh
npm ci
npm run check
npm run build
npm test
~~~

Open the resulting `index.html` locally with WebGL 2 and hardware acceleration enabled. The file is self-contained. Installation of dependencies needs network access or a populated npm cache. The games run offline. Browser tests default to installed Edge. Use `$env:BROWSER = 'chrome'` in PowerShell to select installed Chrome.

构建时需要下载依赖或使用本地 npm 缓存。游玩时只需生成的 `index.html`。浏览器测试默认使用 Edge，也可在 PowerShell 设置 `$env:BROWSER = 'chrome'`。正式版与测试版的输出目录分别是游戏根目录和 `.work`。

## Assets

The two large editor projects keep their code, configuration and build inputs in Git. Data-heavy files are in separate [release archives](https://github.com/niukewyw/astra-games/releases/tag/v1.0.0). Restore the desired pack **before the first editor import**. Python 3.9+ with only the standard library is sufficient.

两个大型工程的代码、配置与构建脚本都在仓库中。请在第一次打开编辑器前，在仓库根目录运行对应命令。只需要安装 Python 3.9 或更新版本，无需安装 Python 依赖。

| Project | Data | Command from repository root |
| --- | --- | --- |
| [Iron Tide Exclusion](../games/iron-tide-exclusion) | [Core · 777 MiB](https://github.com/niukewyw/astra-games/releases/download/v1.0.0/Iron-Tide-Exclusion-Core-Assets.zip) + [Textures · 761 MiB](https://github.com/niukewyw/astra-games/releases/download/v1.0.0/Iron-Tide-Exclusion-Textures.zip) | `python tools/restore_assets.py iron-tide-exclusion` |
| [Undertow](../games/undertow) | [33 files · 341 MiB ZIP](https://github.com/niukewyw/astra-games/releases/download/v1.0.0/Undertow-Project-Assets.zip) | `python tools/restore_assets.py undertow` |

The [installer](../tools/restore_assets.py) checks the archive and each file against [versioned SHA-256 manifests](../tools/assets). It checks existing files, installs missing files and stops on modified data. A re-run needs no download when the files already match. Save your changes before replacing modified data. If automatic downloading fails, download the ZIPs above without renaming them, then run this example from the repository root.

**Iron Tide Exclusion needs both Core and Textures.** One command restores both archives. If interrupted between packs, run it again. It skips files that already match.

脚本会检查压缩包及每个文件的大小和 SHA-256。已匹配的文件会跳过，遇到本地修改会停止。请先保存自己的改动。《铁潮禁区》需要 Core 和 Textures 两个包，一条命令会依次处理两者。下载不稳定时，可手动下载所需的 ZIP，保留原文件名。下例从本地目录还原两个工程，第二行仅校验文件。只做一个项目时，将 `all` 改为对应项目名。

~~~powershell
python tools/restore_assets.py all --from-dir "E:\Downloads"
python tools/restore_assets.py all --verify
~~~

For manual extraction, unpack both Unity archives into `games/iron-tide-exclusion`, merging the `Assets` directories. Place the Unreal pack's `Content/Payload` inside `games/undertow`. Use a clean checkout to avoid overwriting local changes.

手动解压时请对准游戏工程根目录，避免多套一层文件夹。玩家只需下载试玩包，不需要工程素材包。源码 ZIP 不包含上述大型素材。

## Unity

1. Restore the Unity pack. Install **Unity 6000.6.12f1** with Windows build support. The version is pinned in [ProjectVersion.txt](../games/iron-tide-exclusion/ProjectSettings/ProjectVersion.txt).
2. In Unity Hub, open [games/iron-tide-exclusion](../games/iron-tide-exclusion). Load [Arena.unity](../games/iron-tide-exclusion/Assets/Scenes/Arena.unity) and press Play.
3. For a command-line build, close the editor for this project, then run the commands below in PowerShell from the repository root. If Unity is installed elsewhere, set `UNITY_EDITOR` to the full path to `Unity.exe`.

还原素材后，用指定版本的 Unity Hub 编辑器打开游戏目录，加载 `Assets/Scenes/Arena.unity`。使用命令行前请先关闭这一工程的编辑器窗口。非默认安装位置请通过环境变量 `UNITY_EDITOR` 指向 `Unity.exe`。

~~~powershell
Set-Location games/iron-tide-exclusion
.\Tools\Quality\Build.ps1 -Steps test,release
~~~

The [build script](../games/iron-tide-exclusion/Tools/Quality/Build.ps1) runs EditMode tests, then invokes [ProjectBuilder.BuildRelease](../games/iron-tide-exclusion/Assets/Scripts/Editor/ProjectBuilder.cs). Output is `Distribution/IronTideExclusion.exe`. Keep the surrounding data and runtime libraries with it.

构建产物在 `Distribution`。请保留同级数据目录和运行库。`Evidence/Armory` 下的小型 JSON 是装备导入所需的网格校验数据。深海场景重建时读取的 `Irradiance.gz` 在工程素材包中。

## Unreal

Restore the Undertow pack. Install **Unreal Engine 5.9** and its supported Visual Studio C++ toolchain and Windows SDK. Substitute your own installation path for `D:\UE_5.9`. Run in PowerShell from the repository root.

还原素材后安装虚幻引擎 5.9、匹配的 Visual Studio C++ 工具链和 Windows SDK。将下面的路径换成本机安装位置。从仓库根目录执行。

~~~powershell
Set-Location games/undertow
$env:UE_ROOT = 'D:\UE_5.9'
$project = (Resolve-Path -LiteralPath '.\Undertow.uproject').Path
& "$env:UE_ROOT\Engine\Build\BatchFiles\Build.bat" UndertowEditor Win64 Development "-Project=$project" -WaitMutex -NoHotReload
.\Tools\RunChecks.ps1
~~~

Open [Undertow.uproject](../games/undertow/Undertow.uproject) and press Play. An empty Entry map in the editor is expected. [TideMode](../games/undertow/Source/Undertow/TideMode.cpp) creates the stage at runtime. The [project configuration](../games/undertow/Config/DefaultGame.ini) stages the payload and cooks the surface materials.

编辑器默认地图是 `/Engine/Maps/Entry`。按 Play 后由游戏模式创建海面、港区和战斗单位。`Tools/RunChecks.ps1` 可无窗口运行六组检查，日志在 `Saved/Checks`。只需复查其中一项时可以用 `.\Tools\RunChecks.ps1 -Suites controls`。

To package the Windows game with the editor closed, use the same PowerShell session. This produces an engine archive. Include the applicable notices if you redistribute a build.

如需制作 Windows 版，关闭编辑器后在同一个 PowerShell 窗口运行以下命令。对外分发时请一并保留相应许可和声明。

~~~powershell
& "$env:UE_ROOT\Engine\Build\BatchFiles\RunUAT.bat" BuildCookRun "-project=$project" -platform=Win64 -clientconfig=Shipping -build -cook -stage -package -pak -iostore -compressed -archive "-archivedirectory=$PWD\Release" -map=/Engine/Maps/Entry -prereqs -nodebuginfo -nop4 -unattended
~~~

### Optional geometry checks · 可选检查

From the Undertow directory, the [standalone mechanics runner](../games/undertow/Evidence/Mechanics/standalone.ps1) works in a Visual Studio Developer PowerShell configured for x64 with MSVC and Windows SDK paths set. For the two geometry scripts, use a Python environment with NumPy installed.

在配置好 x64 MSVC 和 Windows SDK 环境的 Developer PowerShell 中运行。最后两项几何数据检查需要 NumPy。正常游玩无需这些工具。

~~~powershell
.\Evidence\Mechanics\standalone.ps1 -Scenario suite
python Evidence/Mechanics/AuditJoints.py --v5 --s01
python Evidence/Mechanics/BakeHarbour.py --check
~~~

[Verification notes](DEVELOPMENT.md) · [Third-party material](../THIRD_PARTY.md)
