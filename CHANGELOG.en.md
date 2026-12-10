# Changelog

Format loosely follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/); versions follow [SemVer](https://semver.org/).
Full evidence and acceptance data for each release lives in `docs/reports/` (newer) and `docs/archive/` (older), both in Chinese.

## [Unreleased]

- Stability soak test of the plugin after long idle periods plus hundreds of connections (not done yet).
- Real measurement of inventory "reload on save change" and refresh cost with dozens of items (not done yet).

## [1.5.5] - 2026-12-10

### Added

- **One-click lazy pack**: extract, double-click `一键启动.bat`. It finds the game folder (self, parent, `MDRG_GAME`, Steam libraries via `libraryfolders.vdf`, Desktop/Downloads/Documents), installs or updates the bundled components only when needed, then starts the game and the trainer in the right order. If nothing is found it waits for you to drag the folder in.
- `tools/launcher.ps1`: the implementation behind the batch file, with `-DryRun` (detect only), `-NoLaunch` (install only) and `-GameRoot` (explicit path). Runs on Windows PowerShell 5.1 as well as PowerShell 7 — the pack falls back to `powershell.exe` where `pwsh` is absent.
- Component updates are hash-compared: a different bundled plugin overwrites the installed one; while the game is running only writable parts are synced and you are told to restart the game.
- The pack keeps the manual routes too: `安装组件.bat` (components only) and copying `payload\` by hand.

## [1.5.4] - 2026-12-10

### Changed

- Inventory "location" is localised via `ItemLocationEnum`: `0/1/2` → 在家 (at home) / 随身 (carried) / 借自商店 (borrowed from shop); unknown values render as `未知(n)`. Verified on a live game for both 0 and 1 (write `itemLocation`, reload the page, then restore).
- Older documents moved to `docs/archive/`; the repo root keeps only current-version docs.
- Added `tools/fetch-bepinex.ps1`: fetches BepInEx 6 (IL2CPP / win-x64) from `builds.bepinex.dev` into `payload\`; skips `dotnet\` by default, `-WithRuntime` includes it.
- New release package `dist\MDRG修改器_v1.5.4.zip` (extract and run).

## [1.5.3] - 2026-12-10

### Fixed

- The inventory page discarded every real item because the empty-slot test was `_id < 0 && _count <= 0`, while this game always reports `_id = -1` and newly bought items have `_count = 0`. The test now only checks whether `_prefab` is valid.
- Negative ids render as `—` instead of a misleading number.
- "Set all counts / all quality" now only touches held items (`Count > 0`) instead of writing to the robot's arm and leg objects.

## [1.5.2] - 2026-12-10

### Fixed

- `_sympathy` had the wrong type (`Int32` declared as `float`), so slider values became 0; field types are now auto-corrected from `fields` on attach.
- NaN / Infinity writes rejected on both the UI and plugin side.
- Writes clamped to the field's Min/Max and the real value written back.
- `snapshot` now validates with `IsLiveObject`, so a released object's stale values are no longer shown after loading a save.
- Log rotates at 8 MB into `.log.1`.
- The three switches gained keyboard support (Space/Enter), focus highlight and accessibility semantics; dragging onto a switch no longer toggles it.
- Integer steppers advance by 1 again.
- `OnClosing` waits 1.5 s for the worker thread before disposing the socket, so closing is no longer blocked by an in-flight request.
- "Find instance" runs off the UI thread and fills in asynchronously.

## [1.5.1] - 2026-12-10

### Changed

- Full memory scans (`scan` / `scanv`) are permanently disabled: they crashed the game with CLR error `0x80131506`, and no feature depends on them.
- Hex view hard-capped at 8 KB.

### Fixed

- Every pointer dereference in the plugin now passes a `VirtualQuery` readability check first; dirty length fields are truncated to a sane bound.
- The trainer log no longer reports empty reference fields as failures.

## [1.5.0] - 2026-12-10

### Added

- Live refresh moved to a dedicated background thread: the UI repaints every 200 ms and never touches the network.
- "Live sync" switch on the overview page and a per-stat "lock" switch, both persisted to `config\mdrg.json`.
- Settings page: live sync / auto attach / poll while hidden plus 300/750/1500/3000 ms intervals, all effective immediately.
- "Last refresh 0.x s ago" indicator in the header.

### Fixed

- Plugin: requests longer than 1 MB are dropped; `il2cpp_thread_detach` on disconnect; version read from `globalgamemanagers` instead of `UnityEngine.Application`; dictionary iteration skips free slots (`hashCode < 0`); `writeaddr` rejects out-of-range 32-bit writes.
- UI: `IsConnected` probes the peer instead of trusting `TcpClient.Connected`; plugin version comparison uses SHA-256; missing hotkeys are backfilled; background polling exceptions are no longer swallowed by an empty `catch`.

## [1.4.0] - 2026-12-09

### Fixed

- Write paths validate memory (writable range + object header class pointer) instead of only checking for a non-zero address.
- Cached instance pointers are cleared by a pre-hook on unload / new game.
- Writing a number into an object-reference field is rejected.
- Static reference scanning validates the object header; collection iteration is length-capped.
- Out-of-range integer writes are rejected instead of silently wrapping; number parsing is `InvariantCulture`.
- Config writes are atomic; the connection layer is locked and timed-out requests are cleaned up.
- Installer validates the target directory, backs up an existing `winhttp.dll`, verifies four key files, and refuses to run while the game is running.
- Inventory loading moved to a background thread; bulk unlock/revoke is based on the existing save ids so unknown achievements are not dropped.

## [1.3.1] - 2026-12-09

### Fixed

- Removed the last crash path that called back into game methods: `invoke` / `achset` / `saveall` / `achdiag` now refuse those steps and report why; all data is read from memory offsets.
- Bulk inventory actions respect `ItemPrefab.IsStackable` and skip non-stackable items, with a count shown in the confirmation dialog.

## [1.3.0] - 2026-12-09

### Added

- First usable release: overview, stats, story, achievements, inventory, gallery and settings pages.
- Achievements and story flags written into the save file (timestamped backup + atomic replace).
- Save backup/rollback, runtime diagnostics, single-instance lock.

### Fixed

- "Quit the game first" no longer shows up after the game exited (PID list filters 0 MB zombie processes).
- Hardened pointer validation in the plugin; disabled the `UnlockAchievement` / `AddAchievement` / `MarkDirty` diagnostic entries.
- Auto attach moved off the UI thread; progressive gallery thumbnails; installer handles non-ASCII paths.