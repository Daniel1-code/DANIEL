# DanCI autonome - installation pour l'utilisateur courant, sans droit administrateur.
# Copie le programme dans %LOCALAPPDATA%\Programs\DanCI, cree les raccourcis (Bureau, menu Demarrer)
# et ajoute « Ouvrir avec DanCI » pour les fichiers .ifc. L'extension Revit n'est pas touchee.
$ErrorActionPreference = 'Stop'
$src = Join-Path $PSScriptRoot 'DanCI'
$dest = Join-Path $env:LOCALAPPDATA 'Programs\DanCI'
if (-not (Test-Path (Join-Path $src 'DanCI.exe'))) { Write-Host 'Dossier DanCI introuvable a cote de Installer.cmd : decompressez tout le zip.' -ForegroundColor Red; exit 1 }
if (Get-Process -Name 'DanCI' -ErrorAction SilentlyContinue) { Write-Host 'Fermez DanCI puis relancez Installer.cmd.' -ForegroundColor Yellow; exit 1 }
Write-Host "Installation de DanCI dans $dest ..."
if (Test-Path $dest) {
    # Mise a jour : on garde une copie du dossier config (prix ou regles modifies a la main).
    $bak = Join-Path $env:LOCALAPPDATA ('Programs\DanCI_config_' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
    if (Test-Path (Join-Path $dest 'config')) { Copy-Item (Join-Path $dest 'config') $bak -Recurse }
    Remove-Item -LiteralPath $dest -Recurse -Force
}
New-Item -ItemType Directory -Force -Path $dest | Out-Null
Copy-Item (Join-Path $src '*') $dest -Recurse -Force
Get-ChildItem $dest -Recurse | Unblock-File -ErrorAction SilentlyContinue
$exe = Join-Path $dest 'DanCI.exe'
$shell = New-Object -ComObject WScript.Shell
foreach ($lnkDir in @([Environment]::GetFolderPath('Desktop'), (Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs'))) {
    $lnk = $shell.CreateShortcut((Join-Path $lnkDir 'DanCI.lnk'))
    $lnk.TargetPath = $exe; $lnk.WorkingDirectory = $dest; $lnk.Description = 'DanCI - Metre & BOQ (fichiers IFC)'
    $lnk.Save()
}
# « Ouvrir avec DanCI » pour les .ifc (utilisateur courant ; le programme par defaut n'est PAS change).
$cls = 'HKCU:\Software\Classes'
New-Item -Force "$cls\DanCI.ifc\shell\open\command" | Out-Null
Set-ItemProperty "$cls\DanCI.ifc" -Name '(default)' -Value 'Maquette IFC (DanCI)'
Set-ItemProperty "$cls\DanCI.ifc\shell\open\command" -Name '(default)' -Value ('"' + $exe + '" "%1"')
New-Item -Force "$cls\.ifc\OpenWithProgids" | Out-Null
New-ItemProperty -Force -Path "$cls\.ifc\OpenWithProgids" -Name 'DanCI.ifc' -Value '' -PropertyType String | Out-Null
Write-Host ''
Write-Host 'DanCI est installe. Raccourci « DanCI » sur le Bureau et dans le menu Demarrer.' -ForegroundColor Green
Write-Host 'Clic droit sur un fichier .ifc > Ouvrir avec > DanCI.'
