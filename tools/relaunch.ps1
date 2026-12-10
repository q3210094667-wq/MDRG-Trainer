# 重新编译插件并重启游戏（调试用）
# 用法：pwsh -File tools\relaunch.ps1 [-Game "<游戏目录>"] [-Wait 40]
param(
    [string]$Game = "",
    [int]$Wait = 40
)

$root = Split-Path $PSScriptRoot -Parent
if (-not $Game) {
    $Game = $env:MDRG_GAME
    if (-not $Game) { $Game = Join-Path $env:USERPROFILE "Desktop\factorial-omega-win-64" }
}
if (-not (Test-Path (Join-Path $Game "My Dystopian Robot Girlfriend.exe"))) {
    throw "找不到游戏目录，请用 -Game 指定（当前：$Game）"
}

$dotnet = (Get-Command dotnet -ErrorAction SilentlyContinue).Source
if (-not $dotnet) { $dotnet = Join-Path $env:USERPROFILE ".dotnet8\dotnet.exe" }

Write-Host "==> 结束游戏进程"
Get-Process -Name "My Dystopian Robot Girlfriend" -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep 3

Write-Host "==> 编译插件"
& $dotnet build (Join-Path $root "plugin\MdrgBridge\MdrgBridge.csproj") -c Release -v q `
    -p:GameDir="$Game" 2>&1 | Select-String -Pattern "error|警告|已成功" | Select-Object -First 10

Write-Host "==> 部署插件"
Copy-Item (Join-Path $root "plugin\MdrgBridge\bin\Release\MdrgBridge.dll") `
          (Join-Path $Game "BepInEx\plugins\MdrgBridge.dll") -Force

$log = Join-Path $env:USERPROFILE "AppData\LocalLow\IncontinentCell\My Dystopian Robot Girlfriend\mdrg_bridge.log"
Remove-Item $log -ErrorAction SilentlyContinue

Write-Host "==> 启动游戏，等待 $Wait 秒"
Start-Process explorer.exe -ArgumentList "`"$(Join-Path $Game 'My Dystopian Robot Girlfriend.exe')`""
Start-Sleep -Seconds $Wait
Get-Content -LiteralPath $log -Tail 6 -ErrorAction SilentlyContinue