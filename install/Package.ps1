<#
.SYNOPSIS
    Assemble le paquet d'installation a partir d'une compilation deja faite.

.DESCRIPTION
    Produit :
        <Output>\Revit2026\   assemblies compilees pour Revit 2026 (net8.0-windows)
        <Output>\Revit2027\   assemblies compilees pour Revit 2027 (net10.0-windows)
        <Output>\DanCI.Structural.addin
        <Output>\Installer.ps1
        <Output>\README.md

    Utilise par la CI et utilisable en local apres « dotnet build -c Release ».
#>
[CmdletBinding()]
param(
    [string]$Configuration = 'Release',
    [string]$Output = 'artifacts/DanCI-Structural-Studio'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$app  = Join-Path $root "src/DanCI.Structural.App/bin/$Configuration"

$targets = [ordered]@{ '2026' = 'net8.0-windows'; '2027' = 'net10.0-windows' }

if (Test-Path $Output) { Remove-Item $Output -Recurse -Force }
New-Item -ItemType Directory -Path $Output -Force | Out-Null

foreach ($version in $targets.Keys) {
    $bin = Join-Path $app $targets[$version]
    if (-not (Test-Path (Join-Path $bin 'DanCI.Structural.App.dll'))) {
        throw "Compilation Revit $version introuvable dans $bin. Lancez d'abord dotnet build -c $Configuration."
    }
    $dst = Join-Path $Output "Revit$version"
    New-Item -ItemType Directory -Path $dst -Force | Out-Null
    Get-ChildItem $bin -File | Where-Object { $_.Extension -in '.dll', '.json' } |
        ForEach-Object { Copy-Item $_.FullName $dst }
}

Copy-Item (Join-Path $root 'install/DanCI.Structural.addin') $Output
Copy-Item (Join-Path $root 'install/Installer.ps1') $Output
Copy-Item (Join-Path $root 'install/INSTALLER.cmd') $Output
Copy-Item (Join-Path $root 'README.md') $Output

Get-ChildItem $Output -Recurse -File | Select-Object FullName, Length | Format-Table -AutoSize
