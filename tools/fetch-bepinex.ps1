# 抓取 BepInEx 6（IL2CPP，Windows x64）并铺成 payload/ 结构
# 用法：
#   pwsh -File tools\fetch-bepinex.ps1                取最新 bleeding-edge 构建
#   pwsh -File tools\fetch-bepinex.ps1 -Version 793   指定构建号
#   pwsh -File tools\fetch-bepinex.ps1 -WithRuntime   连 dotnet 运行时一起放进 payload
#   pwsh -File tools\fetch-bepinex.ps1 -Url <zip直链>  直连下载（不走构建列表）
# 说明：默认不复制 dotnet/（约 66 MB）：本作游戏根目录自带 dotnet\coreclr.dll，
#       doorstop_config.ini 指向的就是它；换成没有自带运行时的游戏时才加 -WithRuntime。

[CmdletBinding()]
param(
    [string]$Version = "",
    [switch]$WithRuntime,
    [string]$Url = "",
    [string]$OutDir = ""
)

$ErrorActionPreference = "Stop"
$ProgressPreference = "SilentlyContinue"
$root = Split-Path $PSScriptRoot -Parent
if (-not $OutDir) { $OutDir = Join-Path $root "payload" }

$index = "https://builds.bepinex.dev/projects/bepinex_be"
$ua = @{ "User-Agent" = "MDRG-Trainer-fetch" }

if (-not $Url) {
    Write-Host "==> 读取构建列表 $index"
    $page = (Invoke-WebRequest $index -Headers $ua -TimeoutSec 60).Content
    $re = '/projects/bepinex_be/(\d+)/(BepInEx-Unity\.IL2CPP-win-x64-[^"]+\.zip)'
    $hits = [regex]::Matches($page, $re) | ForEach-Object {
        [pscustomobject]@{ Build = [int]$_.Groups[1].Value; Rel = $_.Value }
    } | Sort-Object Build -Unique

    if (-not $hits) { throw "构建列表里没有找到 IL2CPP win-x64 包，请改用 -Url 指定直链" }

    if ($Version) {
        $pick = $hits | Where-Object { $_.Build -eq [int]$Version } | Select-Object -Last 1
        if (-not $pick) { throw "构建列表里没有 be.$Version，可选最新的是 be.$($hits[-1].Build)" }
    } else {
        $pick = $hits[-1]
    }
    $Url = "https://builds.bepinex.dev" + $pick.Rel
    Write-Host "==> 选中构建 be.$($pick.Build)"
}

$tmp = Join-Path ([System.IO.Path]::GetTempPath()) ("bep6_" + [guid]::NewGuid().ToString("N").Substring(0, 8))
New-Item -ItemType Directory -Force $tmp | Out-Null
try {
    $zip = Join-Path $tmp "bepinex.zip"
    Write-Host "==> 下载 $Url"
    Invoke-WebRequest $Url -OutFile $zip -Headers $ua -TimeoutSec 600
    Write-Host ("    完成 {0:N1} MB" -f ((Get-Item $zip).Length / 1MB))

    $x = Join-Path $tmp "x"
    Expand-Archive $zip -DestinationPath $x -Force
    $srcRoot = $x
    if (-not (Test-Path (Join-Path $x "winhttp.dll"))) {
        $inner = Get-ChildItem $x -Directory | Select-Object -First 1
        if ($inner) { $srcRoot = $inner.FullName }
    }
    if (-not (Test-Path (Join-Path $srcRoot "winhttp.dll"))) {
        throw "压缩包里没找到 winhttp.dll，结构可能已经变化，请手动解压后按 README 复制"
    }

    Write-Host "==> 铺到 $OutDir"
    New-Item -ItemType Directory -Force $OutDir | Out-Null
    foreach ($f in @("winhttp.dll", "doorstop_config.ini", ".doorstop_version")) {
        $s = Join-Path $srcRoot $f
        if (Test-Path $s) { Copy-Item $s (Join-Path $OutDir $f) -Force }
    }
    $bep = Join-Path $srcRoot "BepInEx"
    if (Test-Path $bep) {
        $bepDest = Join-Path $OutDir "BepInEx"
        New-Item -ItemType Directory -Force $bepDest | Out-Null
        robocopy $bep $bepDest /E /NFL /NDL /NJH /NJS /NP | Out-Null
        if ($LASTEXITCODE -ge 8) { throw "复制 BepInEx 失败（robocopy $LASTEXITCODE）" }
    }

    if ($WithRuntime) {
        $rt = Join-Path $srcRoot "dotnet"
        if (Test-Path $rt) {
            Write-Host "==> 同时复制 dotnet 运行时（约 66 MB）"
            $rtDest = Join-Path $OutDir "dotnet"
            New-Item -ItemType Directory -Force $rtDest | Out-Null
            robocopy $rt $rtDest /E /NFL /NDL /NJH /NJS /NP | Out-Null
            if ($LASTEXITCODE -ge 8) { throw "复制 dotnet 失败（robocopy $LASTEXITCODE）" }
        } else {
            Write-Host "    这个包里没有 dotnet 目录，跳过"
        }
    }

    # ---- 校验 ----
    $need = @(
        (Join-Path $OutDir "winhttp.dll"),
        (Join-Path $OutDir "BepInEx\core\BepInEx.Core.dll"),
        (Join-Path $OutDir "doorstop_config.ini")
    )
    foreach ($p in $need) {
        if (-not (Test-Path $p)) { throw "缺少关键文件：$p" }
    }
    $ver = (Get-Item (Join-Path $OutDir "BepInEx\core\BepInEx.Core.dll")).VersionInfo.ProductVersion
    $plugin = Join-Path $OutDir "BepInEx\plugins\MdrgBridge.dll"
    Write-Host ""
    Write-Host "==> 完成" -ForegroundColor Green
    Write-Host "    BepInEx 版本：$ver"
    Write-Host "    payload：$OutDir"
    if (Test-Path $plugin) {
        Write-Host "    已有桥接插件：保留（$(Get-FileHash $plugin -Algorithm SHA256).Hash.Substring(0,12)）"
    } else {
        Write-Host "    还没有桥接插件：先编译 plugin\MdrgBridge，再把 MdrgBridge.dll 放进 payload\BepInEx\plugins" -ForegroundColor Yellow
    }
    Write-Host ""
    Write-Host "接下来：把修改器文件夹放进游戏根目录，双击 安装组件.bat；或直接 robocopy payload 到游戏目录。"
}
finally {
    Remove-Item $tmp -Recurse -Force -ErrorAction SilentlyContinue
}