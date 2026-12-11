@echo off
setlocal
cd /d "%~dp0driver"
echo Installing Interception driver...
echo.
install-interception.exe /install
echo.
echo Done. If it says SUCCESS, reboot, then run MMautopilot.exe
pause
