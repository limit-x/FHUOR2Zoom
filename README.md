# FHUOR2Zoom

作者：limit-x（GitHub：https://github.com/limit-x/FHUOR2Zoom）​‌‌​‌‌​​​‌‌​‌​​‌​‌‌​‌‌​‌​‌‌​‌​​‌​‌‌‌​‌​​​​‌​‌‌​‌​‌‌‌‌​​​

为《Five Hearts Under One Roof season 2》（中文窗口标题“阿西, 美女室友竟然…？2”，Steam AppID 3731020）做的“鼠标滚轮缩放 / 放大后左键拖拽平移 / 右键复位”Mod。

> **本项目不是通用 Mod**：它是针对这一款游戏（Unity 2022.3.62f2 **IL2CPP** + 内置 `VideoPlayer` 输出到 `RenderTexture`、再由全屏 `RawImage` 显示的链路，以及 `FrontCanvas/UIStoryOption(Clone)/TouchArea` 全屏 `Button` 呼出控制条的点击结构）专门适配并验证的。不同影游的播放器、UI 层级和输入实现各不相同，**本插件不对其他游戏做可用性承诺**。
>
> 初代《Five Hearts Under One Roof》（Unity 2022.3 Mono）请使用单独项目 [`FHUORZoom`](https://github.com/limit-x/FHUORZoom)，两个项目互不通用。

- 不改游戏原文件、不动视频文件、不改游戏脚本；只改视频显示用 `RawImage` 的采样窗口 `uvRect`。
- 缩放只作用于视频画面本身，字幕、控制栏、按钮和 UI 布局不受影响。

## 功能

- 播放视频时，鼠标滚轮放大 / 缩小（默认每格 1.15 倍，范围 1x–4x，以鼠标位置为锚点）。
- 放大后按住鼠标左键拖动，平移画面（拖到边缘自动停住）。
- **放大状态下不会触发原版“点击画面呼出/收起播放控制条”**：当前视频所在 Canvas 上覆盖全屏的 `Button`（本作命中 `Canvases/FrontCanvas/UIStoryOption(Clone)/TouchArea`）在放大期间被临时 `enabled = false`；控制栏里的小按钮不受影响；右键复位或缩回 1x 后原版点击行为恢复。
- 鼠标右键恢复 1x。
- 切换视频时自动复位 1x（按 VideoPlayer 当前 `clip` / `url` 与 `targetTexture` 变化判断，可配置关闭）。
- 自动识别开场（`UIIntro`）、大厅背景（`UILobby`）、剧情（`UIStoryVideo`）等不同来源的全屏 `RawImage`，只对当前 `VideoPlayer.targetTexture` 对应的那个 `RawImage` 生效，并自动跟随 `RawImage_1`/`RawImage_2` 这类切换。
- 全程写日志，出错只禁用自己，不影响游戏运行。

## 已验证环境

| 平台 / 硬件 | 状态 |
|---|---|
| Windows 11 x64，Intel 核显（Arc 系列） | 已实机验证：《Five Hearts Under One Roof season 2》Steam 版 FHUOR2 v1.0.0，Unity 2022.3.62f2 IL2CPP，BepInEx 6.0.0-be.738，内置 VideoPlayer + RawImage，视频 3840×2160；实测开场/剧情视频滚轮缩放 1x→4x、左键拖拽平移、右键复位、点击守卫禁用/恢复 `UIStoryOption(Clone)/TouchArea` 全屏 Button、开场→大厅→剧情视频切换自动换目标；未出现启动崩溃 |
| Windows x64，AMD CPU | 预期可用：插件是纯托管 .NET 6 程序集（无原生代码、无 CPU / 厂商判断），BepInEx 加载器为通用 win-x64。开发机没有 AMD 平台，未实机测试 |
| macOS（Intel x64） | 游戏 Steam 商店标注支持 macOS；仓库附带 BepInEx 6.0.0-be.738 `BepInEx-Unity.IL2CPP-macos-x64` 与 `scripts/install_mac.sh`，插件 DLL 是同一份跨平台托管程序集，且只引用 Unity 标准模块（`UnityEngine.UI` / `VideoModule` 等），不硬引用游戏 `Assembly-CSharp` interop。**开发机只有 Windows，macOS 路径未实机验证**；首次启动会由 BepInEx 在 mac 上本地生成 interop |
| macOS（Apple Silicon） | 未验证。BepInEx 6 IL2CPP 该版本只提供 **macos-x64** 包，没有 arm64；若游戏本体为 arm64-only 则无法使用；Apple Silicon 上需要游戏走 x64/Rosetta 且 BepInEx 同为 x64。请把实际结果附日志反馈 |
| 其他 Unity IL2CPP + VideoPlayer + RawImage 游戏 | **不保证适用（本项目非通用）**：按本作适配，未对其他游戏验证，且插件编译依赖本作生成的 interop 程序集 |
| 初代《Five Hearts Under One Roof》 | 请使用单独项目 [`FHUORZoom`](https://github.com/limit-x/FHUORZoom)（Mono + BepInEx 5），不要混用 |

游戏更新如果改了 `RawImage` / `VideoPlayer` 的接口或视频显示方式，日志会记录等待或 `eligible=False` 并自动不生效，不会让游戏崩溃。

## 安装（Windows）

1. 完全退出游戏（包括 Steam 里的进程）。
2. 双击项目根目录的 **`install.bat`**。

脚本会自动在 Steam 库（注册表 + `libraryfolders.vdf`）中查找名为 `Five Hearts Under One Roof season2` 的游戏目录（必须根目录有 `GameAssembly.dll` 且 `*_Data\il2cpp_data\Metadata\global-metadata.dat` 存在，初代 Mono 目录不会匹配）：

- 找到 1 个直接安装；找到多个时列出编号选择；
- 找不到时把游戏根目录（包含 `FHUOR2.exe`、`GameAssembly.dll` 和 `FHUOR2_Data` 文件夹）拖进窗口或粘贴路径后回车；
- 也可以直接传参：`install.bat "D:\Games\Five Hearts Under One Roof season2"`。

安装会额外添加以下文件（**不会修改或覆盖任何游戏原始文件**）：

- `winhttp.dll`、`doorstop_config.ini`、`.doorstop_version`、`changelog.txt`、`dotnet\`、`BepInEx\core\...` —— BepInEx 6.0.0-be.738 IL2CPP win-x64（取自 `third_party\BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.738+af0cba7.zip`，安装前校验 SHA256）；
- `BepInEx\unity-libs\2022.3.62.zip` —— 预置的 Unity 2022.3.62 基础库（来自 `third_party\2022.3.62.zip`，安装前校验 SHA256），BepInEx 首次生成 interop 时直接本地解压，不需要联网下载；
- `BepInEx\plugins\FHUOR2Zoom\FHUOR2Zoom.dll` —— 本插件；
- 写入 `BepInEx\config\BepInEx.cfg` 的 `[Logging] UnityLogListening = false`（与番外篇同策略，避开 Unity 2022.3 IL2CPP 上 Il2CppInterop 日志钩子崩溃）与 `[Logging.Console] Enabled = false`（不弹出 BepInEx 控制台黑窗；日志仍写入文件）。

安装后**首次启动游戏**时，BepInEx 6 会自动运行 Cpp2IL/Il2CppInterop 生成 `BepInEx\interop\*.dll`，通常需要等待约 10–60 秒（期间画面可能卡一下），之后正常进入游戏。此时 `%LOCALAPPDATA%\FHUOR2Zoom\zoom.log` 应出现插件日志与已发现的 `VideoPlayer` / `RawImage`。

> 安装脚本在复制前会校验 `dist\FHUOR2Zoom.dll` 是否包含作者水印（`limit-x` / `github.com/limit-x/FHUOR2Zoom` / `fhuor2zoom-2026`），非官方构建会被拒绝。

### 卸载

双击 **`uninstall.bat`**（或 `install.bat -Uninstall`）：删除插件与插件配置；如果 BepInEx 6 是本 Mod 安装的且没有其他插件，会连同 `BepInEx\`、`dotnet\`、`winhttp.dll`、`doorstop_config.ini`、`.doorstop_version`、`changelog.txt` 一起删除。检测到其他 BepInEx 插件时只移除本插件并保留加载器。不会动任何游戏原始文件。

## 使用

1. 启动游戏，进入任意视频（开场 CG、大厅背景、剧情视频均可）。
2. 鼠标滚轮放大 / 缩小（以鼠标位置为锚点）。
3. 放大后按住鼠标左键拖动可以平移画面。
4. 鼠标右键恢复 1x。
5. 切换视频或视频结束/返回大厅时自动恢复 1x；未放大时原版点击画面呼出/收起控制条完全不变。

### 配置

首次启动游戏后会生成 `BepInEx\config\com.limit-x.fhuor2zoom.cfg`（改完需重启游戏生效）：

```ini
[General]
Enabled = true

[Zoom]
Step = 1.15          # 每格滚轮倍率
MaxZoom = 4          # 最大放大倍率
RightClickReset = true
ResetOnMediaChange = true
LeftDragPan = true
SuppressClickWhenZoomed = true   # 放大状态临时禁用全屏点击 Button（不呼出/收起控制条）

[Log]
Verbose = true
```

## 日志

- Mod 日志：`%LOCALAPPDATA%\FHUOR2Zoom\zoom.log`（macOS：`~/Library/Logs/FHUOR2Zoom/zoom.log`；回退 `%TEMP%\FHUOR2Zoom\zoom.log` → 插件目录 `logs\zoom.log`）
- BepInEx 日志：`BepInEx\LogOutput.log`（插件的 Info/Warn/Error 会同步一份；`UnityLogListening=false` 时 Unity 自己的 Debug.Log 不会出现，属正常）

日志包含运行环境、发现的每个 `VideoPlayer` / `RawImage`（层级路径、纹理名/尺寸、`uvRect`、RectTransform、Canvas）、每次缩放 / 拖拽 / 复位 / 媒体切换 / 点击守卫禁用与恢复。反馈问题请附 `zoom.log` 与 `LogOutput.log`。

## macOS 注意事项

`scripts/install_mac.sh` 会：

- 找到/接受 `.app` 路径（默认搜索 `~/Library/Application Support/Steam/steamapps/common/Five Hearts Under One Roof season2` 下的 `.app`）；
- 校验 `.app` 内存在 `il2cpp_data/Metadata/global-metadata.dat` 且不是 Mono 版；
- 解压 BepInEx 6.0.0-be.738 `macos-x64` 到 `.app` 所在目录，安装插件，预置 `BepInEx/unity-libs/2022.3.62.zip`；
- 写入 `UnityLogListening = false` 与 `Logging.Console.Enabled = false`；
- 把 `run_bepinex.sh` 的 `executable_name` 设为该 `.app`；
- 打印通过 `./run_bepinex.sh` 或 Steam 启动选项启动的方法。

**未实机验证**，且：

- 上游该版本只提供 **macos-x64**，没有 arm64 包；Apple Silicon 玩家需要游戏本体以 x64 运行（Rosetta），若游戏是 arm64-only 则该 BepInEx 无法注入；
- macOS 对已签名 Notarized 应用的 DYLD 注入有系统级限制，可能需要 `xattr -dr com.apple.quarantine`、ad-hoc 重新签名等操作；
- 首次启动会在本机重新生成 `BepInEx/interop`（约 10–60 秒），插件只引用 Unity 标准模块，不硬引用本作 `Assembly-CSharp` interop；若本机生成的 interop 与 Windows 构建时存在接口差异，日志会报错，请附日志反馈。

## 从源码构建（Windows）

前置：`.NET SDK 8`（首次构建 net6.0 需要联网还原 `Microsoft.NETCore.App.Ref 6.0`）；游戏目录已安装 BepInEx 6 并至少启动过一次（生成 `BepInEx\interop`）。

1. 双击 **`build.bat`**（自动定位游戏目录；把 `BepInEx\core` 与 `BepInEx\interop` 作为编译引用；`dotnet build` → `dist\FHUOR2Zoom.dll`；校验水印并打印 SHA256）。
2. 或者手动执行：

```powershell
dotnet build src\FHUOR2Zoom.csproj -c Release -o dist "-p:RefsDir=D:\Games\Five Hearts Under One Roof season2\BepInEx"
```

> 注意：`BepInEx\interop` 是用游戏自己的 `global-metadata.dat` 生成的，构建必须指向安装了本游戏的 BepInEx 目录。

## 工作原理

- 本作视频由 `VideoPlayerManager` 里的 `VideoPlayer` 解码到 `VideoRenderTexture` / `VideoRenderTexture 2`（3840×2160），再由 `UIIntro`、`UILobby`、`UIStoryVideo` 等界面中的全屏 `UnityEngine.UI.RawImage` 绘制。`RawImage.uvRect` 决定采样纹理的哪一块区域，且 setter 会自动 `SetVerticesDirty()`。
- 插件在 `Load()` 里用 Harmony 给 `EventSystem.Update` 加 Postfix，每帧调用 Tick；每 0.25 秒扫描场景：找出活动的 `VideoPlayer.targetTexture`，再按纹理 `GetInstanceID()` 匹配 `RawImage.texture`，只把当前真正在显示视频的那个 `RawImage` 作为可缩放目标。
- 收到滚轮 / 左键拖拽 / 右键时，按鼠标在 `RawImage` 本地矩形中的归一化位置换算新的 `uvRect` 采样窗口并写回；只改 UV，不改 RectTransform / Canvas / 遮罩，所以字幕、控制栏和其他 UI 完全不动。
- 视频切换通过 `VideoPlayer.clip`（含实例 ID）/ `url` 与 `targetTexture` 组成 `mediaKey` 判断；变化、视频结束、`RawImage` 失活或插件卸载时恢复初始 `uvRect`。
- 放大期间（任意缩放状态 > 1x）在当前视频所在 `Canvas` 上查找活动的 `Button`，把锚点全拉伸或矩形尺寸 ≥ 画布 85% 的全屏按钮临时 `enabled = false`（本作命中 `Canvases/FrontCanvas/UIStoryOption(Clone)/TouchArea`）；控制栏按钮尺寸较小，不受影响；缩回 1x / 右键复位 / 禁用插件时恢复。
- 没有硬编码游戏类名，只依赖 Unity 标准组件（`VideoPlayer` / `RawImage` / `Button` / `Canvas`）；输入使用旧版 `UnityEngine.Input`。

## 许可与第三方

- 本插件源码与 `dist/FHUOR2Zoom.dll`：MIT，见 `LICENSE`。
- `third_party/BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.738+af0cba7.zip` / `third_party/BepInEx-Unity.IL2CPP-macos-x64-6.0.0-be.738+af0cba7.zip` 为 BepInEx 官方 bleeding-edge 构建原样分发，许可证 LGPL-2.1，见 `third_party/BepInEx-LICENSE.txt`。
  - SHA256：Windows `fad35df35209ff667512962bbf7874495ba124e4c1b5cd12096fc09b5b9b34b3`
  - SHA256：macOS `a685704d79b9fcd6cfc509af8d38a2274c48c547cfb5ee964fca3c3a9df1e7c6`
- `third_party/2022.3.62.zip` 为 BepInEx 官方 Unity 基础库（https://unity.bepinex.dev/libraries/2022.3.62.zip）原样分发。
  - SHA256：`575e7d600f69de8200ccf4db700b3ae6252366c22e8c3434c860e428974518d1`
- 水印：`FHUOR2Zoom.dll` 内包含 `limit-x|github.com/limit-x/FHUOR2Zoom|fhuor2zoom-2026`，日志头部与插件启动日志也会输出 `build=limit-x|...`。
