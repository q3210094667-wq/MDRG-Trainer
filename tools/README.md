# tools

维护中的脚本放这里，一次性排查脚本归档在 `legacy/`。

| 脚本 | 用途 |
| --- | --- |
| `fetch-bepinex.ps1` | 从 <https://builds.bepinex.dev> 抓 BepInEx 6（IL2CPP / win-x64）并铺成 `payload\`：默认最新 bleeding-edge，`-Version 793` 指定构建，`-WithRuntime` 连 `dotnet\` 一起放，`-OutDir` 改输出目录 |
| `build.ps1` | 编译单文件 EXE；`-Package` 刷新 `dist\MDRG修改器` 并打 zip；`-Deploy -GameRoot <路径>` 部署到游戏目录 |
| `probe3.ps1` | 桥接探针，直接发一条命令看原始 JSON 回复：`pwsh -File tools\probe3.ps1 -cmd gv -argsJson '{}'` |
| `stress.ps1` | 连续请求压测，用于观察插件在大量连接后的表现 |
| `ach.ps1` | 存档层成就操作（备份、写入、校验） |
| `relaunch.ps1` | 结束并重新启动修改器，便于快速迭代 |
| `mdump.py` / `mdump2.py` | IL2CPP 类型转储与字段清单生成（`dump/` 目录的内容来源） |
| `scan_assets.py` | 扫描游戏资源包，产出 CG 清单 |
| `extract_gallery.py` | 按清单提取 CG 到 `gallery/`（游戏资源，不入库） |
| `gallery_probe.py` | 画廊清单校验 |

约定：

- 游戏目录默认取环境变量 `MDRG_GAME`，没有则用 `%USERPROFILE%\Desktop\factorial-omega-win-64`；插件编译也可以 `-p:GameDir=...` 覆盖。
- 探针连上 `127.0.0.1:49517` 会把正在运行的修改器顶下线，修改器 0.4 s 内自动重连，属正常现象。
- `probe3.ps1` 参数键：`cls` `obj` `field` `value` `addr` `type` `root` `max` `nodes` `depth` `len`。
- 任何会反调游戏方法或做全内存扫描的脚本都不要恢复，原因见 `../docs/PROTOCOL.md` 末尾。

`legacy/`（一次性排查脚本）与 `dotnet-install.ps1` 只在本地保留，已列入 `.gitignore`，不随仓库公开。