@echo off
rem ============================================================
rem  截取游戏窗口的一块区域，存成模板图
rem  用法:  capture-template.cmd <名字> <x> <y> <宽> <高>
rem  例:    capture-template.cmd attack 1483 1112 100 110
rem  结果:  bin\templates\detect\<名字>.png
rem  说明:  坐标是游戏窗口内的像素坐标，左上角为 0,0
rem ============================================================
setlocal
if "%~1"=="" goto usage

set NAME=%~1
set X=%~2
set Y=%~3
set W=%~4
set H=%~5
if "%W%"=="" set W=0
if "%H%"=="" set H=0

where curl >nul 2>nul
if errorlevel 1 (
  echo [错误] 没找到 curl，需要 Windows 10 1803 以上
  exit /b 1
)

curl -s "http://127.0.0.1:8737/api/cmd?c=capture&task=%NAME%,%X%,%Y%,%W%,%H%" >nul
if errorlevel 1 (
  echo [错误] 调用失败，确认 MMAutopilot 正在运行并已绑定游戏窗口
  exit /b 1
)
echo 已截图: bin\templates\detect\%NAME%.png
exit /b 0

:usage
echo 用法: capture-template.cmd ^<名字^> ^<x^> ^<y^> ^<宽^> ^<高^>
echo 例:   capture-template.cmd attack 1483 1112 100 110
exit /b 1
