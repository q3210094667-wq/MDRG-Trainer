# 一键构建 / 打包 / 部署（PowerShell 7）
# 用法：
#   pwsh -File tools\build.ps1                 只编译到 dist\trainer
#   pwsh -File tools\build.ps1 -Package        编译 + 刷新 dist\MDRG修改器 + 打 zip
#   pwsh -File tools\build.ps1 -Deploy -GameRoot "D:\Games\MDRG"   额外部署到游戏目录
# 说明：游戏运行时 BepInEx\plugins\MdrgBridge.dll 被占用，脚本只更新 payload，插件下次启动游戏生效。

[CmdletBinding()]
param(
    [switch]$Package,
    [switch]$Deploy,
    [string]$GameRoot = ""
)

$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
$dist = Join-Path $root "dist"
$payloadDir = Join-Path $dist "MDRG修改器"

function Write-Step($msg) { Write-Host "==> $msg" -ForegroundColor Cyan }

# ---- 找 dotnet ----
# 注意：机器上可能同时存在「只有运行时、没有 SDK」的 dotnet（如 Program Files\dotnet），
# 所以优先用带 SDK 的用户级安装，逐个验证 `dotnet --list-sdks` 是否非空。
$candidates = @("$env:USERPROFILE\.dotnet8\dotnet.exe", "$env:ProgramFiles\dotnet\dotnet.exe")
$cmd = Get-Command dotnet -ErrorAction SilentlyContinue
if ($cmd) { $candidates += $cmd.Source }
$dotnet = $null
foreach ($c in $candidates) {
    if (-not (Test-Path $c)) { continue }
    $sdks = & $c --list-sdks 2>$null
    if ($LASTEXITCODE -eq 0 -and $sdks) { $dotnet = $c; break }
}
if (-not $dotnet) { throw "找不到 dotnet，请安装 .NET 8 SDK 或把 dotnet.exe 加入 PATH" }
Write-Step "dotnet: $dotnet"

# ---- 编译 ----
$proj = Join-Path $root "src\MdrgTrainer\MdrgTrainer.csproj"
$outDir = Join-Path $dist "trainer"
Write-Step "编译修改器 -> dist\trainer"
& $dotnet publish $proj -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true -o $outDir
if ($LASTEXITCODE -ne 0) { throw "编译失败（exit $LASTEXITCODE）" }

$exe = Join-Path $outDir "MDRG_Trainer.exe"
if (-not (Test-Path $exe)) { throw "没生成 MDRG_Trainer.exe" }
# ProductVersion 形如 1.5.4+<git sha>，文件名只取前面的语义版本
$version = ((Get-Item $exe).VersionInfo.ProductVersion -split '\+')[0].TrimStart('v')
$size = (Get-Item $exe).Length
$hash = (Get-FileHash $exe -Algorithm SHA256).Hash.Substring(0, 12)
Write-Step "产物 v$version  $('{0:N0}' -f $size) B  SHA256:$hash"

# ---- 部署 ----
if ($Deploy) {
    if (-not $GameRoot) { throw "使用 -Deploy 需要同时给出 -GameRoot <游戏目录>" }
    if (-not (Test-Path (Join-Path $GameRoot "My Dystopian Robot Girlfriend.exe"))) {
        throw "$GameRoot 下没有找到游戏主程序，请检查路径"
    }
    Write-Step "结束运行中的修改器"
    Get-Process -Name MDRG_Trainer -ErrorAction SilentlyContinue | Stop-Process -Force
    Start-Sleep -Milliseconds 700

    Write-Step "部署 EXE 到游戏目录"
    Copy-Item $exe (Join-Path $GameRoot "MDRG_Trainer.exe") -Force
    if (Test-Path $payloadDir) {
        Copy-Item (Join-Path $payloadDir "MDRG_Trainer.exe") (Join-Path $payloadDir "MDRG_Trainer.exe") -Force -ErrorAction SilentlyContinue
    }

    $pluginTarget = Join-Path $GameRoot "BepInEx\plugins\MdrgBridge.dll"
    $pluginSource = Join-Path $root "payload\BepInEx\plugins\MdrgBridge.dll"
    if ((Test-Path $pluginSource) -and (Test-Path $pluginTarget)) {
        try {
            Copy-Item $pluginSource $pluginTarget -Force
            Write-Step "插件已更新（游戏未运行）"
        } catch {
            Write-Step "插件被占用（游戏在运行）：已跳过，修改器启动时会自动同步，下次启动游戏生效"
        }
    }
}

# ---- 打包 ----
if ($Package) {
    if (-not (Test-Path $payloadDir)) { throw "缺少 dist\MDRG修改器 骨架目录，无法打包" }
    Write-Step "刷新 dist\MDRG修改器 内的 EXE 与文档"
    Copy-Item $exe (Join-Path $payloadDir "MDRG_Trainer.exe") -Force
    foreach ($f in @("README.md", "README.en.md", "CHANGELOG.md", "CHANGELOG.en.md", "LICENSE", "NOTICE", "安装组件.bat", "一键启动.bat")) {
        $src = Join-Path $root $f
        if (Test-Path $src) { Copy-Item $src (Join-Path $payloadDir $f) -Force }
    }
    $toolsOut = Join-Path $payloadDir "tools"
    New-Item -ItemType Directory -Force -Path $toolsOut | Out-Null
    Copy-Item (Join-Path $root "tools\launcher.ps1") $toolsOut -Force
    $docsOut = Join-Path $payloadDir "docs"
    New-Item -ItemType Directory -Force -Path $docsOut | Out-Null
    Copy-Item (Join-Path $root "docs\*") $docsOut -Recurse -Force

    $zip = Join-Path $dist "MDRG修改器_v$version.zip"
    if (Test-Path $zip) { Remove-Item $zip -Force }
    Write-Step "压缩 -> $(Split-Path $zip -Leaf)"
    Compress-Archive -Path (Join-Path $payloadDir "*") -DestinationPath $zip -CompressionLevel Optimal
    $z = Get-Item $zip
    Write-Step ("完成：{0}  {1:N0} B" -f $z.FullName, $z.Length)
}

Write-Step "全部完成"