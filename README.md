# MDRG 修改器 / MDRG Trainer

**中文** | [English](README.en.md)

面向《My Dystopian Robot Girlfriend》0.97.12（Unity 6000.3.8f1 / IL2CPP）的实时内存修改器。
形态是「独立单文件 WPF 程序 + 游戏内 BepInEx 插件」，两者通过 `127.0.0.1:49517` 上的本地 TCP 通信，全程不注入游戏主线程、不调用会崩的反射接口。

- 当前版本：**v1.5.4**（[变更记录](CHANGELOG.md)）
- 交付形态：`MDRG_Trainer.exe`（自带 .NET 8 运行时，免安装，约 63 MB）+ `payload\`（BepInEx 运行时与桥接插件）
- 平台：Windows 10/11 x64

---

## 功能

| 页面 | 能力 |
| --- | --- |
| 总览 | 金钱、体力 / 健康 / 饱食 / 精神 / 心情，粉丝与订阅，时间线快进；一键「体力拉满 / 吃饱喝足 / 状态恢复 / 金钱 +10000 / 粉丝 +10000 / 解锁全部成就」 |
| 属性 | 完整 `GameVariables` 字段表，滑杆、范围钳制、风险标记、实时回读 |
| 剧情 | 主线阶段、游戏时间跳转、存档 flags 的搜索 / 增加 / 删除 / 清空 |
| 成就 | 47 条本体成就，单条或全部解锁 / 取消，写存档层 |
| 背包 | 按真实内存列出物品实例（名称、数量、品质、位置、收藏、单价、估值），逐件改数值或批量操作 |
| 画廊 | 120 张 CG 本地浏览，缩略图渐进解码 |
| 设置 | 游戏目录、组件安装 / 修复、存档备份与回滚、运行诊断、实时刷新开关与间隔、热键 |

**实时性**：默认 750 ms 从内存刷新一次，可关（关掉后后台彻底停止访问游戏内存）；每个状态卡片可单独「锁定」，低于满值自动补满；隐藏 / 最小化时可选择继续刷新。

**安全性取向**：写入前校验目标区间可写 + 对象头类指针有效；拒绝 NaN / 无穷大；按字段范围钳制；一切会让游戏 `AccessViolation` 的调用（`il2cpp_runtime_invoke`、`SaveContainer.UnlockAchievement`、`SaveAllChanges`、全内存扫描）在插件层直接禁用。

---

## 安装

> 仓库只放源码，**不含 `payload\`**（BepInEx 运行库与编译好的插件）。普通用户请直接用 Release 里的发布包 `MDRG-Trainer_vX.Y.Z_windows-x64.zip`（本地打包时叫 `dist\MDRG修改器_vX.Y.Z.zip`，内容一致），解压后就是一个完整可用的修改器文件夹；从源码自己装的步骤见下方「从源码装配」。

**懒人版：解压 → 双击 `一键启动.bat`，就这一步。**

`一键启动.bat` 会自己找游戏目录（当前文件夹、上级目录、Steam 库、桌面/下载/文档里带 `My Dystopian Robot Girlfriend.exe` 的文件夹都查），缺组件就装、组件旧了就更新，然后按正确顺序启动游戏和修改器。找不到游戏时它会把窗口留给你拖目录进去。只想检查不动手时：`pwsh -File tools\launcher.ps1 -DryRun`；只装不启动：`-NoLaunch`。

**手动安装（三步）**

1. `payload\` 的全部内容复制到游戏根目录（`winhttp.dll`、`doorstop_config.ini`、`.doorstop_version`、`BepInEx\`）；
2. 确认 `游戏目录\BepInEx\plugins\MdrgBridge.dll` 存在；
3. 双击 `MDRG_Trainer.exe`。

也可以双击 `安装组件.bat`，把游戏目录拖进黑窗口，效果与手动复制相同（只装组件，不启动游戏）。

首次启动游戏要生成 IL2CPP 互操作程序集，约 20~40 秒，这期间显示「游戏已运行，但还没接管」是正常的。修改器启动时若发现内置插件比游戏里的新，会自动同步（下次启动游戏生效）。

**从源码装配**（仓库里没有 `payload\`）

1. `pwsh -File tools\fetch-bepinex.ps1` —— 从官方构建站 <https://builds.bepinex.dev> 下载 BepInEx 6（IL2CPP / win-x64，默认最新 bleeding-edge，可 `-Version 793` 指定），解压后铺成 `payload\`（`winhttp.dll`、`doorstop_config.ini`、`.doorstop_version`、`BepInEx\`，约 33 MB 下载 / 6.3 MB 落盘）。本作游戏根目录自带 `dotnet\`，所以脚本默认不复制运行时；换没有自带运行时的游戏再加 `-WithRuntime`（+66 MB）;
2. 按「构建」一节编出 `MDRG_Trainer.exe` 和 `MdrgBridge.dll`，把 `MdrgBridge.dll` 放进 `payload\BepInEx\plugins\`、`MDRG_Trainer.exe` 放进 `payload\`；
3. 双击 `安装组件.bat`（把整个文件夹复制到游戏根目录），完成后从游戏根目录启动 `MDRG_Trainer.exe`。

## 使用要点

- 修改器通过 `127.0.0.1:49517` 接管**唯一一个**游戏进程，多开只有一个能被接管；本作退出后常残留若干 0 MB 同名进程，修改器已按 0 MB 过滤。
- 修改器自身有单实例锁，重复双击只提示「已经在运行了」。
- 必须进入存档后数值才有意义；标题界面下显示 `—` 属正常。
- 成就与剧情标记改为**写存档**：需先完全退出游戏，写完后重进生效。改动前自动备份到 `Saves\TrainerBackup\`（保留最近 10 份），写入走「临时文件 + 原子替换」。

## 为什么成就走存档层

`SaveContainer.UnlockAchievement`、`SaveAchievementHandler.AddAchievement`、`SaveSingleton.SaveAllChanges` 一旦被外部线程调用，实测三种上下文（TCP 线程、Hook 主线程、补 `il2cpp_thread_attach` 后）全部 100% 触发 `AccessViolationException` 闪退。只读接口正常。所以成就与 flags 直接改写 `save.mdrg`：成就写 `achievements.values`，剧情写 `flags.keys` / `flags.values`，游戏启动时由自身 `OnAfterDeserialize` 载入，效果等价于正常打出来。

存档真实路径：`%USERPROFILE%\AppData\LocalLow\IncontinentCell\My Dystopian Robot Girlfriend\Saves\save.mdrg`（不是游戏目录里的 `Saves`）。

---

## 构建

需要 .NET 8 SDK。

```powershell
# 修改器：单文件、自包含、压缩
dotnet publish src\MdrgTrainer\MdrgTrainer.csproj -c Release -r win-x64 `
  --self-contained true -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true `
  -o dist\trainer
```

桥接插件要用游戏目录里 BepInEx 6（IL2CPP）的引用编译，所以必须先让游戏跑过一次 BepInEx（生成 `BepInEx\interop`）：

```powershell
dotnet build plugin\MdrgBridge\MdrgBridge.csproj -c Release -p:GameDir="D:\Games\factorial-omega-win-64"
# 或者设环境变量 MDRG_GAME，默认值是 %USERPROFILE%\Desktop\factorial-omega-win-64
```

产物 `MdrgBridge.dll`（`net6.0`）输出到 `plugin\MdrgBridge\bin\Release\`，拷进 `BepInEx\plugins\` 即可。

一键脚本：

```powershell
pwsh -File tools\build.ps1                              # 只编译修改器到 dist\trainer
pwsh -File tools\build.ps1 -Package                     # 编译 + 刷新 dist\MDRG修改器 + 打 zip
pwsh -File tools\build.ps1 -Deploy -GameRoot "D:\Games\factorial-omega-win-64"   # 部署到游戏目录
```

> 部署前必须结束 `MDRG_Trainer`，且游戏运行时 `BepInEx\plugins\MdrgBridge.dll` 被占用，只能更新 `payload`，等下次启动游戏自动同步。

## 目录结构

```
.
├─ src/MdrgTrainer/        修改器源码（WPF，net8.0-windows）
│  ├─ Core/                配置、桥接客户端、写后台队列
│  ├─ Ui/                  自绘控件（开关、滑杆、Toast）
│  └─ Views/               总览、属性、剧情、成就、背包、画廊、设置
├─ plugin/MdrgBridge/      游戏内插件源码（BepInEx 6 IL2CPP）
│  ├─ Engine.cs            类/字段枚举、按偏移读、指针与对象图
│  ├─ Bridge.cs            TCP 服务端与命令分发
│  ├─ Features.cs          snapshot、集合、静态字段、十六进制
│  ├─ Hooks.cs             卸载 / 新游戏时清缓存指针
│  └─ Il2.cs               il2cpp 导出函数封装
├─ payload/                发布包里的 BepInEx 运行时（第三方，**不入库**，见 docs/THIRD_PARTY.md）
├─ tools/                  构建、打包、探针与转储脚本（tools/legacy 为一次性调试脚本，不入库）
├─ config/mdrg.example.json 默认配置样例（真实配置在游戏目录 config\mdrg.json）
├─ docs/
│  ├─ PROTOCOL.md          桥接命令协议
│  ├─ THIRD_PARTY.md       第三方组件与许可
│  ├─ reports/             各版本修复与验收报告
│  └─ archive/             早期（v1.3.x / v1.4.0 / v1.5.0）报告
├─ CHANGELOG.md            变更记录（中文）/ CHANGELOG.en.md（English）
└─ README.md / README.en.md
```

## 桥接协议

请求与响应都是单行 JSON：`{"id":1,"cmd":"read","args":{...}}` → `{"id":1,"ok":true,"data":...}`。
常用命令：`ping` `gv` `snapshot` `read` `write` `readaddr` `writeaddr` `collection` `statics` `find` `fields` `classes` `achstate` `hex` `env`。
会崩游戏或已无用途的命令（`invoke` `scan` `scanv` `achset` `saveall`）统一返回「已禁用」。详见 [docs/PROTOCOL.md](docs/PROTOCOL.md)。

## 排错

| 现象 | 原因 | 处理 |
| --- | --- | --- |
| 一直「尚未进入存档」 | 还停在标题界面 | 新游戏或读档后自动接管 |
| 「已连接」但数值全 `—` | `GameVariables` 未创建 | 进入存档 |
| 连接失败 + 多开提示 | 多个游戏进程抢端口 | 只留一个进程 |
| 背包页空白 | 未进存档或没有物品 | 进游戏拿 / 买点东西后点「刷新背包」 |
| 成就页提示「请先退出游戏」 | 游戏进程还在 | 完全退出游戏再解锁 |
| 插件日志出现「引擎线程挂接失败」 | `il2cpp_thread_attach` 返回 0 | 重启游戏（重置插件状态） |

日志位置：插件 `%USERPROFILE%\AppData\LocalLow\IncontinentCell\My Dystopian Robot Girlfriend\mdrg_bridge.log`；BepInEx `游戏目录\BepInEx\ErrorLog.log`；修改器 `程序目录\logs\`。

## 已知边界

- 成就与 flags 只能退出游戏后从存档层写入，运行中写入会闪退——引擎层限制，无法绕过。
- 修改器不注入游戏主线程，不做「立刻重绘界面」类操作，只保证内存与存档两层正确。
- 背包物品卡片只在进入页面时重建，实时同步只刷数值卡片；外部改内存后要切一次页面才看得到。
- `SortedDictionary` 字段不支持展开（协议返回「不支持」），其余常见集合正常。

## 许可

代码以 MIT 许可发布，见 [LICENSE](LICENSE)。BepInEx / Doorstop / Harmony / Il2CppInterop 属第三方，只出现在发布包的 `payload\` 里，按原许可分发，见 [docs/THIRD_PARTY.md](docs/THIRD_PARTY.md)。
本仓库不含任何游戏本体资源，不提供游戏下载；使用风险自负，建议先备份存档。