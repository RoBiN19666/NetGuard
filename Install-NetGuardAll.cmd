@echo off
setlocal
title NetGuard - установка плагинов Veyon

powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Install-NetGuardAll.ps1" %*

echo.
pause
endlocal
