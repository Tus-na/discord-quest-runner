@echo off
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\run-quest.ps1" %*
pause
