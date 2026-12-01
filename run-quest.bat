@echo off
if "%~1"=="" (
    powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\launch-manager.ps1"
    if errorlevel 1 pause
    exit /b
)
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\run-quest.ps1" %*
pause
