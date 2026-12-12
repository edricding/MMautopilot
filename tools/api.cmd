@echo off
rem ============================================================
rem  MMAutopilot API helper (ASCII only: cmd.exe reads ANSI)
rem  Usage:  api.cmd <command> [arg] [token]
rem  Examples:
rem     api.cmd bind
rem     api.cmd key tab
rem     api.cmd probe attack,1100,900,516,339
rem     api.cmd verify
rem     api.cmd scan
rem     api.cmd queue "script-id|3|0|2|seq"
rem  Token defaults to mmp (same as run.cmd).
rem ============================================================
setlocal
if "%~1"=="" goto usage

set CMD=%~1
set ARG=%~2
set TOK=%~3
if "%TOK%"=="" set TOK=mmp

if "%ARG%"=="" (
  set URL=http://127.0.0.1:8737/api/cmd?c=%CMD%^&k=%TOK%
) else (
  set URL=http://127.0.0.1:8737/api/cmd?c=%CMD%^&task=%ARG%^&k=%TOK%
)

echo SEND: %CMD% %ARG%
curl -s "%URL%"
echo.
exit /b 0

:usage
echo Usage: api.cmd ^<command^> [arg] [token]
echo Example: api.cmd key tab
echo          api.cmd probe attack,1100,900,516,339
echo          api.cmd verify
exit /b 1
