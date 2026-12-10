# 第三方组件与版权 / Third-party components

本仓库**只包含修改器自身的源码与文档**，不包含任何游戏资源，也不包含 BepInEx 运行库。
This repository contains only the trainer's own source and documentation. No game assets and no BepInEx runtime binaries are committed.

## 运行时依赖（需要你自己装，或用发布包）

| 组件 | 版本 | 许可证 | 用途 |
| --- | --- | --- | --- |
| BepInEx (Unity IL2CPP build) | 6.0.0-be.793+dbc82f05 | LGPL-2.1 | 游戏内插件加载器 |
| Unity Doorstop | 4.6.0 | LGPL-2.1 | 通过 `winhttp.dll` 引导 BepInEx |
| HarmonyX (`0Harmony.dll`) | BepInEx 6 附带 | MIT | 钩子（前置钩子清缓存指针） |
| Il2CppInterop | BepInEx 6 附带 | MIT | IL2CPP 互操作程序集生成 |
| MonoMod / Cpp2IL / AsmResolver | BepInEx 6 附带 | MIT / LGPL-2.1 | BepInEx 运行依赖 |

获取方式二选一：

1. 用本项目的**发布包**（Release 里的 `MDRG-Trainer_vX.Y.Z_windows-x64.zip`），里面已经带好 `payload/`（BepInEx 运行库 + 编译好的 `MdrgBridge.dll`），解压后双击 `安装组件.bat` 即可；
2. 跑 `pwsh -File tools\fetch-bepinex.ps1`，它会从官方构建站 <https://builds.bepinex.dev> 取 BepInEx 6（IL2CPP / win-x64，默认 be.793 之后的最新 bleeding-edge）并铺成 `payload\`；再把编译好的 `MdrgBridge.dll` 放进 `payload\BepInEx\plugins\`，用 `安装组件.bat` 装进游戏。也可以手动从同一站点下载 zip 解压到游戏根目录。

若你重新分发带 `payload/` 的整包，请保留 BepInEx 原始文件与许可证声明，并遵守 LGPL-2.1 对动态链接库的要求。

## 不包含的内容

- **不含游戏本体**，也不含任何从游戏中提取的资源。`gallery/`（120 张 CG）与 `dump/`（IL2CPP 类型转储）都在 `.gitignore` 里，需要时用 `tools/` 下的脚本在**你自己机器上**从游戏目录生成。
- 不含游戏存档；存档与备份始终留在 `%LOCALAPPDATA%Low\IncontinentCell\...` 与修改器目录 `backups\`。

## 本项目许可

修改器源码以 MIT 许可发布，见根目录 [LICENSE](../LICENSE)。

---

## English

Only trainer source and docs are versioned here. The runtime dependencies — BepInEx 6.0.0-be.793 (LGPL-2.1), Unity Doorstop 4.6.0 (LGPL-2.1), HarmonyX / Il2CppInterop / MonoMod / Cpp2IL / AsmResolver — are **not** in the repo. Either use the release zip, which bundles them under `payload/`, or install the BepInEx 6 IL2CPP build yourself and drop the compiled `MdrgBridge.dll` into `BepInEx\plugins\`.

No game assets are included: `gallery/` and `dump/` are gitignored and must be generated locally from your own copy of the game. Project source is MIT licensed.