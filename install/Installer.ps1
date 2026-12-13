<#
.SYNOPSIS
    Installe DanCI Structural Studio pour Revit 2026 et/ou Revit 2027 (utilisateur courant).

.DESCRIPTION
    Le paquet contient une compilation par version de Revit :

        Revit2026\   (assemblies .NET 8)
        Revit2027\   (assemblies .NET 10)
        DanCI.Structural.addin
        Installer.ps1

    Pour chaque version retenue, le script copie les assemblies et le manifeste .addin dans
    %APPDATA%\Autodesk\Revit\Addins\<version>. Aucun droit administrateur n'est necessaire.
    L'ancien plugin "Armatures de poteaux" est desinstalle automatiquement s'il est present.

    Sans -RevitVersion, le script installe pour chaque version de Revit detectee sur le
    poste ; si aucune n'est detectee, il installe pour toutes les versions du paquet.

.PARAMETER Source
    Dossier du paquet decompresse. Par defaut : le dossier du script.

.PARAMETER RevitVersion
    Versions a traiter (2026, 2027). Par defaut : detection automatique.

.PARAMETER Uninstall
    Supprime le plugin au lieu de l'installer.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\Installer.ps1

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\Installer.ps1 -RevitVersion 2027

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\Installer.ps1 -Uninstall
#>

[CmdletBinding()]
param(
    [string]$Source = $PSScriptRoot,
    [ValidateSet('2026', '2027')]
    [string[]]$RevitVersion,
    [switch]$Uninstall
)

$ErrorActionPreference = 'Stop'

# Dossier du paquet. $PSScriptRoot peut etre vide selon la facon dont le script est lance
# (Windows PowerShell 5.1) : on retombe sur le chemin du script, puis sur le dossier courant.
if ([string]::IsNullOrWhiteSpace($Source)) { $Source = $PSScriptRoot }
if ([string]::IsNullOrWhiteSpace($Source) -and $MyInvocation.MyCommand.Path) {
    $Source = Split-Path -Parent $MyInvocation.MyCommand.Path
}
if ([string]::IsNullOrWhiteSpace($Source)) { $Source = (Get-Location).Path }
$Source = $Source.Trim().Trim('"').TrimEnd('\', '/')
if (-not (Test-Path -LiteralPath $Source)) { throw "Dossier du paquet introuvable : $Source" }
Write-Host "Paquet : $Source"

$SupportedVersions = @('2026', '2027')
$ProductFolder     = 'DanCI Structural Studio'
$ManifestName      = 'DanCI.Structural.addin'

function Get-AddinsRoot([string]$version) {
    Join-Path $env:APPDATA "Autodesk\Revit\Addins\$version"
}

function Test-RevitInstalled([string]$version) {
    $paths = @(
        "HKLM:\SOFTWARE\Autodesk\Revit\$version",
        "HKLM:\SOFTWARE\Autodesk\Revit\Autodesk Revit $version"
    )
    foreach ($p in $paths) { if (Test-Path $p) { return $true } }
    return Test-Path (Join-Path $env:ProgramFiles "Autodesk\Revit $version\Revit.exe")
}

# Dossier des assemblies d'une version. Compatibilite : un ancien paquet 2026 posait les
# DLL a la racine.
function Get-BinariesFolder([string]$version) {
    $folder = Join-Path $Source "Revit$version"
    if (Test-Path (Join-Path $folder 'DanCI.Structural.App.dll')) { return $folder }
    if ($version -eq '2026' -and (Test-Path (Join-Path $Source 'DanCI.Structural.App.dll'))) {
        return $Source
    }
    return $null
}

function Remove-Legacy([string]$addinsRoot) {
    $legacyManifest = Join-Path $addinsRoot 'ArmaturesPoteaux.addin'
    $legacyDir      = Join-Path $addinsRoot 'ArmaturesPoteaux'
    if (Test-Path $legacyManifest) {
        Remove-Item $legacyManifest -Force
        Write-Host '  Ancien plugin "Armatures de poteaux" desinstalle.' -ForegroundColor Yellow
    }
    if (Test-Path $legacyDir) { Remove-Item $legacyDir -Recurse -Force }
}

function Uninstall-Version([string]$version) {
    $root = Get-AddinsRoot $version
    $manifest = Join-Path $root $ManifestName
    $dir = Join-Path $root $ProductFolder
    $found = (Test-Path $manifest) -or (Test-Path $dir)
    if (Test-Path $manifest) { Remove-Item $manifest -Force }
    if (Test-Path $dir)      { Remove-Item $dir -Recurse -Force }
    Remove-Legacy $root
    if ($found) { Write-Host "Revit $version : desinstalle." -ForegroundColor Green }
}

function Install-Version([string]$version) {
    $binaries = Get-BinariesFolder $version
    if (-not $binaries) {
        Write-Warning "Revit $version : le paquet ne contient pas cette version, ignoree."
        return $false
    }
    $manifestSrc = Join-Path $Source $ManifestName
    if (-not (Test-Path $manifestSrc)) { $manifestSrc = Join-Path $binaries $ManifestName }
    if (-not (Test-Path $manifestSrc)) {
        throw "Manifeste $ManifestName introuvable dans $Source."
    }

    $root = Get-AddinsRoot $version
    $dir  = Join-Path $root $ProductFolder
    Remove-Legacy $root

    # Une installation propre : les assemblies d'une version precedente ne doivent pas
    # survivre a cote des nouvelles.
    if (Test-Path $dir) { Remove-Item $dir -Recurse -Force }
    New-Item -ItemType Directory -Path $dir -Force | Out-Null

    Copy-Item $manifestSrc (Join-Path $root $ManifestName) -Force
    Get-ChildItem -Path $binaries -File |
        Where-Object { $_.Extension -in '.dll', '.json', '.pdb' } |
        ForEach-Object { Copy-Item $_.FullName (Join-Path $dir $_.Name) -Force }

    Write-Host "Revit $version : installe dans $dir" -ForegroundColor Green
    return $true
}

# Les fichiers telecharges depuis Internet sont bloques par Windows : Revit refuserait les DLL.
try { Get-ChildItem -LiteralPath $Source -Recurse -File | Unblock-File -ErrorAction SilentlyContinue }
catch { Write-Warning "Deblocage des fichiers impossible : $($_.Exception.Message)" }

if (-not $RevitVersion) {
    if ($Uninstall) {
        $RevitVersion = $SupportedVersions
    }
    else {
        $RevitVersion = @($SupportedVersions | Where-Object { Test-RevitInstalled $_ })
        if ($RevitVersion.Count -eq 0) {
            Write-Warning 'Aucune version de Revit detectee : installation pour toutes les versions du paquet.'
            $RevitVersion = $SupportedVersions
        }
    }
}

if ($Uninstall) {
    foreach ($v in $RevitVersion) { Uninstall-Version $v }
    Write-Host 'Redemarrez Revit.' -ForegroundColor Green
    return
}

$installed = @()
foreach ($v in $RevitVersion) {
    if (Install-Version $v) { $installed += $v }
}

if ($installed.Count -eq 0) {
    throw 'Rien n''a ete installe : verifiez que vous lancez le script depuis le paquet decompresse.'
}

Write-Host ''
Write-Host ("Redemarrez Revit " + ($installed -join ' / ') +
            ' : l onglet "DanCI Structural Studio" apparaitra dans le ruban.') -ForegroundColor Green
