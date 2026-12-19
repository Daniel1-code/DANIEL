@echo off
rem DanCI autonome : desinstallation (utilisateur courant). Vos fichiers projet et exports ne sont pas supprimes.
chcp 65001 >nul
powershell -NoProfile -ExecutionPolicy Bypass -Command ^
 "$d = Join-Path $env:LOCALAPPDATA 'Programs\DanCI'; if (Test-Path $d) { Remove-Item -LiteralPath $d -Recurse -Force };" ^
 "Remove-Item -ErrorAction SilentlyContinue (Join-Path ([Environment]::GetFolderPath('Desktop')) 'DanCI.lnk');" ^
 "Remove-Item -ErrorAction SilentlyContinue (Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs\DanCI.lnk');" ^
 "Remove-Item -ErrorAction SilentlyContinue -Recurse 'HKCU:\Software\Classes\DanCI.ifc';" ^
 "Remove-ItemProperty -ErrorAction SilentlyContinue -Path 'HKCU:\Software\Classes\.ifc\OpenWithProgids' -Name 'DanCI.ifc';" ^
 "Write-Host 'DanCI autonome desinstalle. Licence, projets et exports conserves.'"
pause
