@echo off
setlocal
title NetGuard - установка с паролем Veyon Master

powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Install-NetGuardAll.ps1" -IncludeMasterLock %*

echo.
pause
endlocal
