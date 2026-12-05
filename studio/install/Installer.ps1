<#
.SYNOPSIS
    Installe une extension DanCI Studio (ici : 06 Change Tracker) pour l'utilisateur courant, sans droit administrateur.

.DESCRIPTION
    A lancer depuis le dossier decompresse du paquet (ETAPE1_DanCI-Studio-ChangeTracker_<version>_Revit<annee>.zip).
    L'annee de Revit est lue dans le manifeste du paquet. Copie :
      DanCI.ChangeTracker.addin  -> %AppData%\Autodesk\Revit\Addins\<annee>\
      DanCI.ChangeTracker\       -> %AppData%\Autodesk\Revit\Addins\<annee>\DanCI.ChangeTracker\
    Les fichiers telecharges sont debloques (sinon Revit refuse de charger les DLL).
    Les licences, reglages, instantanes et regles saisies ne sont jamais touches.

.PARAMETER Uninstall
    Desinstalle l'extension pour l'annee du paquet.
#>
[CmdletBinding()]
param(
    [string]$Source,
    [switch]$Uninstall
)

$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($Source)) { $Source = $PSScriptRoot }
if ([string]::IsNullOrWhiteSpace($Source) -and $MyInvocation.MyCommand.Path) { $Source = Split-Path -Parent $MyInvocation.MyCommand.Path }
if ([string]::IsNullOrWhiteSpace($Source)) { $Source = (Get-Location).Path }
$Source = $Source.TrimEnd('\', '/')

$name = 'DanCI.ChangeTracker'
$manifestSrc = Join-Path $Source "$name.addin"
$payloadSrc = Join-Path $Source $name
if (-not (Test-Path $manifestSrc)) {
    throw "$name.addin introuvable dans $Source. Decompressez d'abord le .zip, puis lancez Installer.cmd depuis le dossier obtenu."
}
$match = Select-String -LiteralPath $manifestSrc -Pattern 'manifeste pour Revit (\d{4})' | Select-Object -First 1
if (-not $match) { throw "Annee de Revit introuvable dans $manifestSrc." }
$year = $match.Matches[0].Groups[1].Value
$version = (Select-String -LiteralPath $manifestSrc -Pattern 'Change Tracker ([0-9.]+) : manifeste' | Select-Object -First 1).Matches[0].Groups[1].Value

$appData = $env:APPDATA
if ([string]::IsNullOrWhiteSpace($appData)) { $appData = [Environment]::GetFolderPath('ApplicationData') }
$addins = Join-Path $appData "Autodesk\Revit\Addins\$year"

if (Get-Process -Name 'Revit' -ErrorAction SilentlyContinue) {
    Write-Host 'Revit est ouvert : fermez-le, puis relancez l installation.' -ForegroundColor Yellow
    exit 1
}

if ($Uninstall) {
    Remove-Item (Join-Path $addins "$name.addin") -Force -ErrorAction SilentlyContinue
    Remove-Item (Join-Path $addins $name) -Recurse -Force -ErrorAction SilentlyContinue
    Write-Host "DanCI Change Tracker desinstalle pour Revit $year (licences, reglages et instantanes conserves)." -ForegroundColor Green
    exit 0
}

Write-Host "DanCI Studio - Change Tracker $version pour Revit $year"
New-Item -ItemType Directory -Path $addins -Force | Out-Null
$target = Join-Path $addins $name
if (Test-Path $target) { Remove-Item $target -Recurse -Force }
Copy-Item $payloadSrc $target -Recurse -Force
Copy-Item $manifestSrc $addins -Force
Get-ChildItem $target -Recurse -File | Unblock-File
Unblock-File (Join-Path $addins "$name.addin")

# Base commune : DanCI BOQ installe doit etre en 0.132.0 ou plus (DLL partagees chargees une seule fois par Revit).
$boqCore = Join-Path $addins 'DanCI.BOQ\DanCI.BOQ.Core.dll'
if (Test-Path $boqCore) {
    $boqVersion = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($boqCore).FileVersion
    if ([version]$boqVersion -lt [version]'0.132.0') {
        Write-Host "ATTENTION : DanCI BOQ $boqVersion est installe. Installez DanCI BOQ 0.132.0 (livre avec le Studio) avant d'ouvrir Revit." -ForegroundColor Yellow
    }
}

if (Test-Path (Join-Path $target 'DanCI.ChangeTracker.Addin.dll')) {
    Write-Host "Installe dans $addins" -ForegroundColor Green
    Write-Host "Demarrez Revit $year : onglet DanCI > panneau Change Tracker."
} else {
    throw 'Installation incomplete : DanCI.ChangeTracker.Addin.dll absent.'
}
