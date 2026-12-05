@echo off
rem DanCI Studio (extension du paquet) : desinstallation (double-cliquer).
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Installer.ps1" -Uninstall
echo.
pause
