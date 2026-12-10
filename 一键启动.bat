@echo off
chcp 65001 >nul
title MDRG 修改器 · 一键启动
setlocal
cd /d "%~dp0"

set "PS=pwsh"
where pwsh >nul 2>nul
if errorlevel 1 set "PS=powershell"

"%PS%" -NoProfile -ExecutionPolicy Bypass -File "%~dp0tools\launcher.ps1" %*
set "RC=%ERRORLEVEL%"
if not "%RC%"=="0" (
    echo.
    echo 启动过程出错（错误码 %RC%），把上面的提示发给我。
)
echo.
pause
exit /b %RC%