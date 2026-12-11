@echo off
setlocal enableextensions
chcp 437 >nul
cd /d "%~dp0"

title MMAutopilot Packet Capture

echo ==================================================
echo   MMAutopilot packet capture (needs Administrator)
echo ==================================================
echo.

rem --- check elevation ---
whoami /groups 2>nul | findstr /c:"S-1-16-12288" >nul
if errorlevel 1 goto :need_admin

echo [OK] Running as Administrator.
echo.
echo Capturing for 60 seconds.
echo The script will open the currency panel 3 times by itself.
echo.
echo Requirements:
echo   - Game is on the main screen (not inside a menu)
echo   - MMAutopilot.exe is running and bound
echo.
echo Starting in 3 seconds...
timeout /t 3 /nobreak >nul

if exist "capture1.txt" del /q "capture1.txt"
if exist "markers.txt" del /q "markers.txt"

start "" /b powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0trigger.ps1"

powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0sniff.ps1" -Out "%~dp0capture1.txt" -Seconds 60

echo.
if exist "capture1.txt" (
  for %%A in (capture1.txt) do echo [DONE] capture1.txt  size=%%~zA bytes
) else (
  echo [FAIL] capture1.txt was not created.
)
echo.
pause
exit /b 0

:need_admin
echo [INFO] Not running as Administrator.
echo [INFO] Asking for elevation (click YES on the UAC dialog)...
echo.
powershell -NoProfile -Command "try { Start-Process -FilePath '%~f0' -Verb RunAs } catch { Write-Host 'Elevation cancelled or failed.'; Start-Sleep -Seconds 3 }"
exit /b 0
