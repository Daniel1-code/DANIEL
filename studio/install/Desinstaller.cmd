@echo off
rem DanCI Studio - Change Tracker : desinstallation (double-cliquer).
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Installer.ps1" -Uninstall
echo.
pause
