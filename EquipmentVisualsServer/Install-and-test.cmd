@echo off
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Install-EquipmentVisuals.ps1"
set "result=%errorlevel%"
if not "%result%"=="0" echo FAILED. DO NOT DEPLOY.
pause
exit /b %result%
