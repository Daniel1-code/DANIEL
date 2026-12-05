<#
.SYNOPSIS
    Compile DanCI Studio (base commune + extensions livrees) pour Revit 2025, 2026 et 2027, lance les tests
    et produit un paquet .zip par extension et par annee.

.DESCRIPTION
    Pour chaque configuration (R2025, R2026, R2027) :
      1. dotnet build DanCI.Studio.sln -c <config>
      2. dotnet test  (tests du Studio sur le framework de cette annee : net8.0 ou net10.0)
      3. paquet assemble par la compilation dans studio\deploy\Revit<annee>\
      4. studio\artifacts\ETAPE1_DanCI-Studio-ChangeTracker_<version>_Revit<annee>.zip
    S'arrete a la premiere erreur : un paquet n'est jamais produit a partir d'un build rouge.
    Les tests du BOQ (base commune) se lancent avec boq\build-all.ps1.

.PARAMETER Versions
    Annees a compiler. Par defaut : 2025, 2026, 2027.
.PARAMETER NoDeploy
    Ne copie pas dans %AppData%\Autodesk\Revit\Addins\<annee>\ (CI, poste sans Revit).
#>
[CmdletBinding()]
param(
    [ValidateSet('2025', '2026', '2027')]
    [string[]]$Versions = @('2025', '2026', '2027'),
    [switch]$NoDeploy,
    [switch]$SkipTests
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$solution = Join-Path $root 'DanCI.Studio.sln'
$tests = Join-Path $root 'tests\DanCI.Studio.Tests\DanCI.Studio.Tests.csproj'
$artifacts = Join-Path $root 'artifacts'

function Invoke-Step([string]$label, [scriptblock]$action) {
    Write-Host ''
    Write-Host "==> $label" -ForegroundColor Cyan
    & $action
    if ($LASTEXITCODE -ne 0) { throw "Echec : $label (code $LASTEXITCODE)." }
}

Push-Location $root
try {
    $props = [xml](Get-Content (Join-Path $root 'Directory.Build.props'))
    $version = ($props.Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1)
    New-Item -ItemType Directory -Path $artifacts -Force | Out-Null
    $deployFlag = if ($NoDeploy) { 'false' } else { 'true' }
    $summary = @()

    foreach ($year in $Versions) {
        $config = "R$year"
        Invoke-Step "Compilation $config" { dotnet build $solution -c $config -nologo "-p:DanCIDeploy=$deployFlag" }
        if (-not $SkipTests) {
            Invoke-Step "Tests $config" { dotnet test $tests -c $config --no-build -nologo --verbosity normal }
        }
        $stage = Join-Path $root "deploy\Revit$year"
        foreach ($required in @('DanCI.ChangeTracker.addin', 'DanCI.ChangeTracker\DanCI.ChangeTracker.Addin.dll', 'DanCI.ChangeTracker\DanCI.Studio.Common.dll',
                                'DanCI.ChangeTracker\DanCI.BOQ.Core.dll', 'DanCI.ChangeTracker\ClosedXML.dll', 'DanCI.ChangeTracker\config\pays.json',
                                'DanCI.ChangeTracker\config\langues\en.json', 'DanCI.ChangeTracker\config\boq\regles_mapping.json', 'Installer.cmd')) {
            if (-not (Test-Path (Join-Path $stage $required))) { throw "Paquet $config incomplet : $required manquant dans $stage." }
        }
        if (Get-ChildItem $stage -Recurse -Filter 'RevitAPI*.dll') { throw "Paquet $config invalide : RevitAPI ne doit pas etre embarquee." }
        if (Get-ChildItem $stage -Recurse -Include '*.pem', '*.danci-licence') { throw "Paquet $config invalide : cle ou licence dans le paquet." }
        $zip = Join-Path $artifacts "ETAPE1_DanCI-Studio-ChangeTracker_$($version)_Revit$year.zip"
        if (Test-Path $zip) { Remove-Item $zip -Force }
        Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip -CompressionLevel Optimal
        $summary += [pscustomobject]@{ Revit = $year; Zip = $zip }
    }
    Write-Host ''
    Write-Host 'Termine.' -ForegroundColor Green
    $summary | Format-Table -AutoSize
}
finally {
    Pop-Location
}
