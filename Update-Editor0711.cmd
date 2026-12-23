@echo off
setlocal
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Update-Editor0711.ps1" %*
if errorlevel 1 (
  echo Install stopped. Save your draft and close the Game Editor before retrying.
  pause
  exit /b 1
)
if /I "%~1"=="-CheckOnly" exit /b 0
echo Open the Game Editor as usual. Your drafts and cache have been preserved.
pause
