# MDRG 修改器 · 一键启动 / 自动安装
# 由 一键启动.bat 调用；也可直接：
#   pwsh -File tools\launcher.ps1              自动找游戏 -> 装组件 -> 启动游戏和修改器
#   pwsh -File tools\launcher.ps1 -DryRun      只检测，不动任何文件、不启动任何程序
#   pwsh -File tools\launcher.ps1 -GameRoot "D:\Games\factorial-omega-win-64"
#   pwsh -File tools\launcher.ps1 -NoLaunch    只装组件，不启动

[CmdletBinding()]
param(
    [string]$GameRoot = "",
    [switch]$DryRun,
    [switch]$NoLaunch
)

$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
$trainer = Join-Path $root "MDRG_Trainer.exe"
$payload = Join-Path $root "payload"
$gameExeName = "My Dystopian Robot Girlfriend.exe"
$bridgePort = 49517

function Say($msg, $color = "Gray") { Write-Host $msg -ForegroundColor $color }

function Test-GameDir($path) {
    if (-not $path) { return $false }
    return (Test-Path (Join-Path $path $gameExeName))
}

# ---- 1. 找游戏目录 ----
function Find-Game {
    $probe = @()
    if ($GameRoot) { $probe += $GameRoot }
    if ($env:MDRG_GAME) { $probe += $env:MDRG_GAME }
    $probe += $root
    $probe += (Split-Path $root -Parent)
    $probe += (Join-Path $root "game")

    foreach ($p in $probe) {
        if (Test-GameDir $p) { return (Resolve-Path $p).Path }
    }

    # Steam：读库目录，找带游戏主程序的文件夹
    $steamRoots = @()
    foreach ($key in @("HKCU:\Software\Valve\Steam", "HKLM:\SOFTWARE\WOW6432Node\Valve\Steam")) {
        $item = Get-ItemProperty $key -ErrorAction SilentlyContinue
        if ($item) {
            if ($item.SteamPath) { $steamRoots += $item.SteamPath }
            if ($item.InstallPath) { $steamRoots += $item.InstallPath }
        }
    }
    $libraries = @()
    foreach ($s in $steamRoots) {
        if (-not $s) { continue }
        $libraries += $s
        $vdf = Join-Path $s "steamapps\libraryfolders.vdf"
        if (Test-Path $vdf) {
            $text = Get-Content $vdf -Raw -ErrorAction SilentlyContinue
            foreach ($m in [regex]::Matches($text, '"path"\s+"([^"]+)"')) {
                $libraries += ($m.Groups[1].Value -replace '\\\\', '\')
            }
        }
    }
    foreach ($lib in ($libraries | Select-Object -Unique)) {
        $common = Join-Path $lib "steamapps\common"
        if (-not (Test-Path $common)) { continue }
        foreach ($dir in (Get-ChildItem $common -Directory -ErrorAction SilentlyContinue)) {
            if (Test-Path (Join-Path $dir.FullName $gameExeName)) { return $dir.FullName }
            foreach ($sub in (Get-ChildItem $dir.FullName -Directory -ErrorAction SilentlyContinue)) {
                if (Test-Path (Join-Path $sub.FullName $gameExeName)) { return $sub.FullName }
            }
        }
    }

    # 常见位置
    foreach ($base in @([Environment]::GetFolderPath("Desktop"), (Join-Path $env:USERPROFILE "Downloads"), (Join-Path $env:USERPROFILE "Documents"))) {
        if (-not $base) { continue }
        foreach ($name in @("factorial-omega-win-64", "My Dystopian Robot Girlfriend", "MDRG")) {
            $p = Join-Path $base $name
            if (Test-GameDir $p) { return $p }
        }
        foreach ($dir in (Get-ChildItem $base -Directory -ErrorAction SilentlyContinue)) {
            if (Test-GameDir $dir.FullName) { return $dir.FullName }
        }
    }
    return $null
}

Say ""
Say "============================================" "DarkCyan"
Say "  My Dystopian Robot Girlfriend 修改器 · 一键启动" "White"
Say "============================================" "DarkCyan"
Say ""

Say "1/3 查找游戏目录……"
$game = Find-Game
while (-not $game) {
    Say "  没自动找到游戏。请把游戏根目录（含 $gameExeName 的文件夹）拖到本窗口后回车：" "Yellow"
    $answer = Read-Host "  路径"
    if (-not $answer) { Say "  没有输入，退出。" "Red"; exit 1 }
    $answer = $answer.Trim('"', " ")
    if (Test-GameDir $answer) { $game = (Resolve-Path $answer).Path }
    else { Say "  这个目录里没有 $gameExeName，再试一次。" "Red" }
}
Say "  游戏目录：$game" "Green"

if ($DryRun) {
    Say ""
    Say "[DryRun] 检测结果：" "Cyan"
    Say ("  payload 存在：{0}" -f (Test-Path (Join-Path $payload "BepInEx\core\BepInEx.Core.dll")))
    Say ("  修改器 EXE：{0}" -f (Test-Path $trainer))
    Say ("  游戏已装组件：{0}" -f (Test-Path (Join-Path $game "BepInEx\plugins\MdrgBridge.dll")))
    Say ("  游戏在运行：{0}" -f [bool](Get-Process -Name "My Dystopian Robot Girlfriend" -ErrorAction SilentlyContinue))
    Say ("  修改器在运行：{0}" -f [bool](Get-Process -Name "MDRG_Trainer" -ErrorAction SilentlyContinue))
    exit 0
}

# ---- 2. 安装 / 更新组件 ----
Say "2/3 检查并安装组件……"
$gameRunning = [bool](Get-Process -Name "My Dystopian Robot Girlfriend" -ErrorAction SilentlyContinue)
$needInstall = $false
$haveCore = Test-Path (Join-Path $payload "BepInEx\core\BepInEx.Core.dll")
$targetCore = Join-Path $game "BepInEx\core\BepInEx.Core.dll"
$targetPlugin = Join-Path $game "BepInEx\plugins\MdrgBridge.dll"
$sourcePlugin = Join-Path $payload "BepInEx\plugins\MdrgBridge.dll"

if (-not $haveCore) {
    Say "  手上没有组件包（payload 缺失）。先启动一次修改器试试；或从 Release 重新解压完整包。" "Yellow"
} elseif (-not (Test-Path $targetCore) -or -not (Test-Path $targetPlugin)) {
    $needInstall = $true
} elseif ((Get-FileHash $sourcePlugin).Hash -ne (Get-FileHash $targetPlugin).Hash) {
    $needInstall = $true
    Say "  检测到插件版本不同，需要更新。" "Yellow"
} else {
    Say "  组件已是最新，跳过复制。" "Green"
}

if ($needInstall) {
    $conflict = @(Get-Process -Name "MDRG_Trainer" -ErrorAction SilentlyContinue)
    if ($conflict) {
        Say "  修改器正在运行，先关闭再装组件（组件文件会被占用）。" "Yellow"
        $conflict | Stop-Process -Force -ErrorAction SilentlyContinue
        Start-Sleep -Milliseconds 800
    }
    # 游戏运行时「已存在」的插件 dll 会被占用：跳过它，其余照常同步；
    # 目标里本来就没有插件时不跳过（新文件不受句柄影响）。
    $args = @($payload, $game, "/E", "/NFL", "/NDL", "/NJH", "/NJS", "/NP")
    $pluginLocked = $gameRunning -and (Test-Path $targetPlugin)
    if ($pluginLocked) { $args += @("/XF", "MdrgBridge.dll") }
    robocopy @args | Out-Null
    if ($LASTEXITCODE -ge 8) { Say "  复制失败（robocopy $LASTEXITCODE）：检查游戏是否在运行、是否有写权限。" "Red"; exit 1 }
    if ($pluginLocked) {
        Say "  游戏正在运行：插件本体下次启动游戏才更新，其余组件已同步。" "Yellow"
    } else {
        Say "  组件安装完成。" "Green"
    }

    if (-not (Test-Path $targetPlugin)) {
        Say "  插件 MdrgBridge.dll 没到位，请检查杀毒软件是否拦截。" "Red"
        Say "  （游戏运行中无法替换已存在的插件，请退出游戏后再次运行本脚本）" "Yellow"
        exit 1
    }
}

# ---- 3. 启动 ----
if ($NoLaunch) { Say ""; Say "已按要求只安装，不启动。"; exit 0 }

Say "3/3 启动游戏与修改器……"
if ($gameRunning) {
    Say "  游戏已在运行，跳过启动。" "Green"
} else {
    Start-Process -FilePath (Join-Path $game $gameExeName) -WorkingDirectory $game
    Say "  游戏已启动。首次启动要生成互操作程序集，约 20~40 秒。" "Green"
}

if (Get-Process -Name "MDRG_Trainer" -ErrorAction SilentlyContinue) {
    Say "  修改器已在运行，跳过启动。" "Green"
} elseif (Test-Path $trainer) {
    Start-Process -FilePath $trainer -WorkingDirectory $root
    Say "  修改器已启动。" "Green"
} else {
    Say "  没找到 MDRG_Trainer.exe，请确认整个文件夹完整。" "Red"
}

Say ""
Say "接下来：进入存档后数值才会显示；标题栏显示「已连接」即接管成功。" "Cyan"
Say "（本窗口可以直接关闭）" "DarkGray"