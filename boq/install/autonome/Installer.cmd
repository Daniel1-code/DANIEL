@echo off
rem DanCI autonome : installation pour l'utilisateur courant (aucun droit administrateur).
chcp 65001 >nul
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Installer.ps1"
pause
