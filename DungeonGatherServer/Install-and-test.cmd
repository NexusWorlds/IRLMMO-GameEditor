@echo off
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Install-DungeonGather.ps1"
if errorlevel 1 echo FAILED. DO NOT DEPLOY.
pause
