@echo off
rem 启动 MMAutopilot（如果还没有编译，先跑 build.ps1）
cd /d "%~dp0"
if not exist "bin\MMAutopilot.exe" (
  echo 还没编译，正在编译...
  powershell -NoProfile -ExecutionPolicy Bypass -File "build.ps1"
  if errorlevel 1 goto :end
)
start "" "bin\MMAutopilot.exe" --token=mmp
:end
