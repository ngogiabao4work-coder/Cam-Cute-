@echo off
setlocal
cd /d "%~dp0"
powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File "%~dp0update-cam.ps1" > "%~dp0update-log.txt" 2>&1
exit /b %ERRORLEVEL%
