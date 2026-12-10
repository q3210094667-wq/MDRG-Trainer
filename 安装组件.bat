@echo off
chcp 65001 >nul
setlocal enabledelayedexpansion
title MDRG 修改器 · 组件安装
color 0D

echo ============================================
echo   MDRG 修改器 组件安装 / 修复
echo ============================================
echo.

set "SRC=%~dp0payload"
set "GAME="

rem ---- 1. 定位游戏目录：拖入参数 > 当前目录 > 上级目录 > 手动输入 ----
if not "%~1"=="" set "GAME=%~1"
if not defined GAME if exist "%~dp0My Dystopian Robot Girlfriend.exe" set "GAME=%~dp0"
if not defined GAME if exist "%~dp0..\My Dystopian Robot Girlfriend.exe" set "GAME=%~dp0..\"

if not defined GAME (
    echo 没找到游戏主程序 My Dystopian Robot Girlfriend.exe
    echo 请把游戏根目录（含该 exe 的文件夹）拖到本窗口后回车：
    set /p "GAME="
)
rem 去掉拖拽带进来的引号和首尾空格
if defined GAME set "GAME=%GAME:"=%"
if defined GAME if "!GAME:~-1!"=="\" set "GAME=!GAME:~0,-1!"
if not defined GAME goto :fail

if not exist "%GAME%\My Dystopian Robot Girlfriend.exe" (
    echo [失败] 这个目录里没有 My Dystopian Robot Girlfriend.exe：
    echo        %GAME%
    echo        请指向游戏根目录，例如 ...\factorial-omega-win-64
    goto :fail
)
echo 游戏目录：%GAME%
echo.

rem ---- 2. 找组件来源：脚本旁 payload，其次游戏目录自身 payload ----
if not exist "%SRC%\BepInEx\core\BepInEx.Core.dll" (
    if exist "%GAME%\payload\BepInEx\core\BepInEx.Core.dll" set "SRC=%GAME%\payload"
)
if not exist "%SRC%\BepInEx\core\BepInEx.Core.dll" (
    echo [提示] 手上没有组件包，但先检查游戏里是否已经装好：
    if exist "%GAME%\winhttp.dll" if exist "%GAME%\BepInEx\plugins\MdrgBridge.dll" (
        echo [通过] 组件已经装好了，不需要再装。
        echo        直接双击 MDRG_Trainer.exe 即可使用；
        echo        要彻底重装，请从修改器文件夹（含 payload）运行本脚本。
        goto :done
    )
    echo [失败] 缺少组件目录 payload，且游戏里也没有装好的组件。
    echo        请把整个修改器文件夹（含 payload）保持完整后再运行本脚本。
    goto :fail
)

rem ---- 3. 复制组件 ----
rem 游戏在跑时 dll 被占用，复制必然失败甚至写出半个文件，直接拦下来
tasklist /fi "imagename eq My Dystopian Robot Girlfriend.exe" /nh 2>nul | find /i "My Dystopian" >nul
if not errorlevel 1 (
    echo [停止] 检测到游戏正在运行。
    echo        请先完全退出游戏（任务管理器里确认没有 My Dystopian Robot Girlfriend.exe），
    echo        然后重新运行本脚本。现在退出可避免复制出损坏的插件。
    goto :fail
)

echo 正在复制组件，请稍等...
robocopy "%SRC%" "%GAME%" /E /NFL /NDL /NJH /NJS /NP >nul
set "RC=%ERRORLEVEL%"
if %RC% GEQ 8 (
    echo [失败] 复制出错（错误码 %RC%，多为文件被占用或无写入权限）
    echo        请完全退出游戏 / 关掉杀毒软件拦截后重新运行本脚本。
    goto :fail
)

if not exist "%GAME%\winhttp.dll" (
    echo [失败] winhttp.dll 没有到位，请检查杀毒软件是否拦截。
    goto :fail
)
if not exist "%GAME%\BepInEx\plugins\MdrgBridge.dll" (
    echo [失败] BepInEx\plugins\MdrgBridge.dll 没有到位，请检查杀毒软件是否拦截。
    goto :fail
)

echo.
echo [成功] 组件已安装到游戏目录
:done
echo.
echo 接下来：
echo   1. 双击 MDRG_Trainer.exe 打开修改器
echo   2. 双击游戏主程序启动游戏（首次启动要生成互操作程序集，约 20~40 秒）
echo   3. 修改器标题栏变成「已连接」即接管成功
echo.
echo 注意：同时只能开一个游戏进程，多开会导致修改器接管失败。
echo.
pause
exit /b 0

:fail
echo.
echo 安装未完成，请按上面的提示处理后重试。
pause
exit /b 1