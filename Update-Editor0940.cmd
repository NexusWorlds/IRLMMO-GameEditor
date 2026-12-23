@echo off
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Update-Editor0940.ps1"
if errorlevel 1 pause
