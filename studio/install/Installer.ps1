<#
.SYNOPSIS
    Installe une extension DanCI Studio (celle du paquet) pour l'utilisateur courant, sans droit administrateur.

.DESCRIPTION
    A lancer depuis le dossier decompresse du paquet (ETAPE1_DanCI-Studio-<Extension>_<version>_Revit<annee>.zip).
    L'extension, sa version et l'annee de Revit sont lues dans le manifeste du paquet. Copie :
      DanCI.<Nom>.addin  -> %AppData%\Autodesk\Revit\Addins\<annee>\
      DanCI.<Nom>\       -> %AppData%\Autodesk\Revit\Addins\<annee>\DanCI.<Nom>\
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

# Le paquet contient UNE extension : DanCI.<Nom>.addin + dossier DanCI.<Nom>\.
$manifests = @(Get-ChildItem -LiteralPath $Source -Filter 'DanCI.*.addin' -File -ErrorAction SilentlyContinue)
if ($manifests.Count -ne 1) {
    throw "Manifeste DanCI.*.addin introuvable (ou plusieurs) dans $Source. Decompressez d'abord le .zip, puis lancez Installer.cmd depuis le dossier obtenu."
}
$manifestSrc = $manifests[0].FullName
$name = [System.IO.Path]::GetFileNameWithoutExtension($manifestSrc)
$payloadSrc = Join-Path $Source $name
if (-not (Test-Path $payloadSrc)) { throw "Dossier $name absent a cote du manifeste : paquet incomplet." }
$match = Select-String -LiteralPath $manifestSrc -Pattern 'DanCI Studio - (\d\d) (.+?) ([0-9.]+) : manifeste pour Revit (\d{4})' | Select-Object -First 1
if (-not $match) { throw "En-tete du manifeste illisible dans $manifestSrc." }
$title = $match.Matches[0].Groups[2].Value
$version = $match.Matches[0].Groups[3].Value
$year = $match.Matches[0].Groups[4].Value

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
    Write-Host "DanCI $title desinstalle pour Revit $year (licences, reglages, instantanes et historiques conserves)." -ForegroundColor Green
    exit 0
}

Write-Host "DanCI Studio - $title $version pour Revit $year"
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

# Base du Studio : les autres extensions installees doivent etre de la meme livraison (DLL partagees).
$mine = Join-Path $target 'DanCI.Studio.RevitCommon.dll'
if (Test-Path $mine) {
    $mineVersion = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($mine).FileVersion
    Get-ChildItem $addins -Directory -Filter 'DanCI.*' | Where-Object { $_.Name -ne $name } | ForEach-Object {
        $other = Join-Path $_.FullName 'DanCI.Studio.RevitCommon.dll'
        if (Test-Path $other) {
            $otherVersion = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($other).FileVersion
            if ($otherVersion -ne $mineVersion) {
                Write-Host "ATTENTION : $($_.Name) est en version $otherVersion. Installez aussi sa version $mineVersion (meme livraison) avant d'ouvrir Revit." -ForegroundColor Yellow
            }
        }
    }
}

$addinDll = Join-Path $target "$name.Addin.dll"
if (Test-Path $addinDll) {
    Write-Host "Installe dans $addins" -ForegroundColor Green
    Write-Host "Demarrez Revit $year : onglet DanCI > panneau $title."
} else {
    throw "Installation incomplete : $name.Addin.dll absent."
}
