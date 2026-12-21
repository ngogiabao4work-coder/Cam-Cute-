@echo off
rem Build Cam Usage v2 and run the offline self-test. Results: build-log.txt, src\test-result.txt
cd /d "%~dp0src"
echo [%date% %time%] build > ..\build-log.txt
powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1 >> ..\build-log.txt 2>&1
if errorlevel 1 exit /b 1
echo build exit %ERRORLEVEL% >> ..\build-log.txt
if not exist Cam-Usage-v2.exe goto end
start "" /wait Cam-Usage-v2.exe --check
if errorlevel 1 exit /b 1
echo check exit %ERRORLEVEL% >> ..\build-log.txt
:end
echo done >> ..\build-log.txt
