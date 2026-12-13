@echo off
rem Installe DanCI Structural Studio pour Revit 2026 et 2027 (utilisateur courant).
rem Le point final evite que la barre oblique inverse de fin de chemin echappe le guillemet.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Installer.ps1" -Source "%~dp0."
pause
