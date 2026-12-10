# MDRG Trainer

[中文](README.md) | **English**

A live memory trainer for *My Dystopian Robot Girlfriend* 0.97.12 (Unity 6000.3.8f1 / IL2CPP).
It ships as a self-contained single-file WPF app plus an in-game BepInEx plugin; the two talk over a local TCP socket at `127.0.0.1:49517`. Nothing is injected into the game's main thread and no crash-prone reflection API is called.

- Version: **v1.5.4** ([changelog](CHANGELOG.en.md))
- Deliverable: `MDRG_Trainer.exe` (bundles the .NET 8 runtime, ~63 MB, no install) + `payload\` (BepInEx runtime and bridge plugin)
- Platform: Windows 10/11 x64

---

## Features

| Page | What it does |
| --- | --- |
| Overview | Money, stamina / health / satiation / mental health / mood, followers & subs, time skip; one-click "stamina full / feed / restore / +10000 money / +10000 followers / unlock all achievements" |
| Stats | Full `GameVariables` table with sliders, range clamping, risk flags and live readback |
| Story | Main stage, in-game time jump, save-slot flags (search / add / delete / clear) |
| Achievements | All 47 achievements, unlock or revoke one by one or in bulk, written at the save layer |
| Inventory | Real in-memory item instances (name, count, quality, location, favourite, unit price, total value), per-item edits and bulk actions |
| Gallery | 120 CG images, progressive thumbnail decoding |
| Settings | Game path, install / repair components, save backup & rollback, diagnostics, live-refresh switch and interval, hotkeys |

**Live updates**: polls memory every 750 ms by default and can be switched off entirely; each stat card can be locked so it is topped up automatically; polling can continue while the window is minimised.

**Safety posture**: every write validates that the target range is writable and that the object header still points to a known class; NaN / Infinity are rejected; values are clamped to the field range. Every call known to trigger `AccessViolation` in this build (`il2cpp_runtime_invoke`, `SaveContainer.UnlockAchievement`, `SaveAllChanges`, full memory scans) is disabled inside the plugin.

---

## Install

> This repository holds source only — **no `payload\`** (BepInEx runtime + compiled plugin). End users should grab the release package `MDRG-Trainer_vX.Y.Z_windows-x64.zip` (named `dist\MDRG修改器_vX.Y.Z.zip` when built locally; same content) — it is a ready-to-run trainer folder. Building it yourself is covered under "From source" below.

**Lazy path: extract, double-click `一键启动.bat`. That's it.**

The launcher locates the game by itself (current folder, parent folder, Steam libraries, Desktop/Downloads/Documents folders containing `My Dystopian Robot Girlfriend.exe`), installs or updates the bundled components when needed, then starts the game and the trainer in the right order. If it cannot find the game it keeps the window open so you can drag the folder in. Dry run: `pwsh -File tools\launcher.ps1 -DryRun`; install only: `-NoLaunch`.

**Manual (three steps)**

1. Copy everything in `payload\` into the game root (`winhttp.dll`, `doorstop_config.ini`, `.doorstop_version`, `BepInEx\`).
2. Make sure `BepInEx\plugins\MdrgBridge.dll` exists.
3. Run `MDRG_Trainer.exe`.

You can also run `安装组件.bat` and drag the game folder onto it — same effect as the manual copy, components only (no launching).

The first launch after installing takes 20–40 s while IL2CPP interop assemblies are generated; "game is running but not attached yet" during that window is expected. If the bundled plugin is newer than the installed one, the trainer syncs it automatically (effective on the next game launch).

**From source** (there is no `payload\` in the repo)

1. Run `pwsh -File tools\fetch-bepinex.ps1`. It pulls BepInEx 6 (IL2CPP / win-x64, latest bleeding-edge by default, pin with `-Version 793`) from the official build server <https://builds.bepinex.dev> and lays it out as `payload\` (`winhttp.dll`, `doorstop_config.ini`, `.doorstop_version`, `BepInEx\`: ~33 MB download, ~6.3 MB on disk). This game already ships a `dotnet\` runtime, so the script skips it by default; add `-WithRuntime` (+66 MB) for games that don't.
2. Build `MDRG_Trainer.exe` and `MdrgBridge.dll` as described under Build, then put `MdrgBridge.dll` into `payload\BepInEx\plugins\` and `MDRG_Trainer.exe` into `payload\`.
3. Double-click `安装组件.bat` (it copies the whole folder into the game root), then launch `MDRG_Trainer.exe` from the game root.

## Usage notes

- The trainer attaches to exactly one game process over `127.0.0.1:49517`. Multiple instances can run, but only one can own the port. This game leaves several 0 MB zombie processes behind after exit; the trainer filters those out.
- The trainer is single-instance itself: launching it twice only shows "already running".
- Values are only meaningful after a save is loaded; `—` on the title screen is normal.
- Achievements and story flags are written **into the save file**, so the game must be fully closed first. A timestamped backup goes to `Saves\TrainerBackup\` (latest 10 kept) and writes are atomic (temp file + replace).

## Why achievements go through the save file

`SaveContainer.UnlockAchievement`, `SaveAchievementHandler.AddAchievement` and `SaveSingleton.SaveAllChanges` crash the game with `AccessViolationException` 100% of the time when called externally — tested from the TCP thread, the hooked main thread, and after adding `il2cpp_thread_attach`. Read-only APIs are fine. So the trainer rewrites `save.mdrg` instead: achievements into `achievements.values`, flags into `flags.keys` / `flags.values`, and the game's own `OnAfterDeserialize` loads them on startup.

Real save path: `%USERPROFILE%\AppData\LocalLow\IncontinentCell\My Dystopian Robot Girlfriend\Saves\save.mdrg` (not the `Saves` folder inside the game directory).

---

## Build

Requires the .NET 8 SDK.

```powershell
dotnet publish src\MdrgTrainer\MdrgTrainer.csproj -c Release -r win-x64 `
  --self-contained true -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true `
  -o dist\trainer
```

The bridge plugin is compiled against the BepInEx 6 (IL2CPP) assemblies in your game folder, so the game must have run with BepInEx once (`BepInEx\interop` must exist):

```powershell
dotnet build plugin\MdrgBridge\MdrgBridge.csproj -c Release -p:GameDir="D:\Games\factorial-omega-win-64"
# or set MDRG_GAME; the default is %USERPROFILE%\Desktop\factorial-omega-win-64
```

`MdrgBridge.dll` (`net6.0`) lands in `plugin\MdrgBridge\bin\Release\`; copy it into `BepInEx\plugins\`.

Convenience script:

```powershell
pwsh -File tools\build.ps1                              # build the trainer into dist\trainer
pwsh -File tools\build.ps1 -Package                     # build + refresh dist\MDRG修改器 + zip
pwsh -File tools\build.ps1 -Deploy -GameRoot "D:\Games\factorial-omega-win-64"   # deploy to the game folder
```

> Stop `MDRG_Trainer` before deploying. While the game is running, `BepInEx\plugins\MdrgBridge.dll` is locked; only `payload` can be refreshed, and the game picks it up on its next launch.

## Layout

```
.
├─ src/MdrgTrainer/        trainer source (WPF, net8.0-windows)
│  ├─ Core/                config, bridge client, write queue
│  ├─ Ui/                  custom controls (switch, slider, toast)
│  └─ Views/               overview, stats, story, achievements, inventory, gallery, settings
├─ plugin/MdrgBridge/      in-game plugin source (BepInEx 6 IL2CPP)
│  ├─ Engine.cs            class/field enumeration, offset reads, object graph
│  ├─ Bridge.cs            TCP server and command dispatch
│  ├─ Features.cs          snapshot, collections, statics, hex dump
│  ├─ Hooks.cs             clears cached pointers on unload / new game
│  └─ Il2.cs               il2cpp export wrappers
├─ payload/                BepInEx runtime shipped in the release zip (third-party, **not in git**)
├─ tools/                  build, packaging, probe and dump scripts (tools/legacy = one-off debug, not in git)
├─ config/mdrg.example.json default config sample (the live one lives in the game folder)
├─ docs/                   PROTOCOL.md, THIRD_PARTY.md, reports/, archive/
├─ CHANGELOG.md / CHANGELOG.en.md
└─ README.md / README.en.md
```

## Bridge protocol

One JSON object per line in both directions: `{"id":1,"cmd":"read","args":{...}}` → `{"id":1,"ok":true,"data":...}`.
Common commands: `ping` `gv` `snapshot` `read` `write` `readaddr` `writeaddr` `collection` `statics` `find` `fields` `classes` `achstate` `hex` `env`.
Commands that crash the game or serve no purpose anymore (`invoke` `scan` `scanv` `achset` `saveall`) answer with "disabled". See [docs/PROTOCOL.md](docs/PROTOCOL.md).

## Troubleshooting

| Symptom | Cause | Fix |
| --- | --- | --- |
| Stuck on "no save loaded" | Still on the title screen | Load or start a save |
| Connected but every value is `—` | `GameVariables` not created yet | Load a save |
| Connection fails with a multi-instance warning | Several game processes competing for the port | Keep only one |
| Empty inventory page | No save loaded, or no items yet | Buy/pick up something, then hit refresh |
| Achievements page asks you to quit the game | Game process still alive | Fully quit the game |
| Plugin log shows "engine thread attach failed" | `il2cpp_thread_attach` returned 0 | Restart the game |

Logs: plugin `%USERPROFILE%\AppData\LocalLow\IncontinentCell\My Dystopian Robot Girlfriend\mdrg_bridge.log`; BepInEx `BepInEx\ErrorLog.log`; trainer `logs\` next to the executable.

## Known limits

- Achievements and flags can only be written while the game is closed; writing at runtime crashes the game. Engine-level limitation.
- The trainer never touches the game's main thread, so it does not force a UI redraw; it only guarantees correct memory and save data.
- Inventory cards are rebuilt when you enter the page; live refresh only updates stat cards, so external memory edits need a page switch to show up.
- `SortedDictionary` fields cannot be expanded (the protocol reports "unsupported"); other common collections work.

## License

Code is MIT licensed, see [LICENSE](LICENSE). BepInEx / Doorstop / Harmony / Il2CppInterop only ship inside the release zip's `payload\` and stay under their own licenses, see [docs/THIRD_PARTY.md](docs/THIRD_PARTY.md).
No game assets are included or distributed. Use at your own risk; back up your save first.