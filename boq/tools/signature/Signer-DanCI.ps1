<#
.SYNOPSIS
    Signe numeriquement les DLL de DanCI (signature de code Authenticode, SHA-256, horodatee).

.DESCRIPTION
    Outil de l'EDITEUR, a lancer sur un poste Windows avec le Windows SDK (signtool.exe) avant de
    publier les paquets. Signe toutes les DLL DanCI.* des dossiers deploy\Revit<annee>\DanCI.BOQ,
    puis verifie chaque signature. Les DLL de tiers (ClosedXML, QuestPDF...) sont deja signees
    par leurs editeurs ou laissees telles quelles.

    Certificat :
      -Pfx fichier.pfx [-MotDePasse ...]      certificat dans un fichier ;
      -Empreinte <SHA1>                       certificat installe dans le magasin Windows
                                              (cle sur jeton USB ou HSM : cas des certificats
                                              recents, la cle ne peut plus etre exportee).
    Horodatage : la signature reste valide apres l'expiration du certificat.

.EXAMPLE
    .\Signer-DanCI.ps1 -Empreinte 0123456789ABCDEF0123456789ABCDEF01234567
.EXAMPLE
    .\Signer-DanCI.ps1 -Pfx C:\cles\danci.pfx -MotDePasse (Read-Host -AsSecureString)
.EXAMPLE
    .\Signer-DanCI.ps1 -CreerCertificatInterne
    Cree un certificat de signature AUTO-SIGNE (usage interne a une entreprise seulement : il
    doit etre approuve sur chaque poste par le service informatique), puis l'utilise.
#>
[CmdletBinding()]
param(
    [string]$Pfx,
    [Security.SecureString]$MotDePasse,
    [string]$Empreinte,
    [switch]$CreerCertificatInterne,
    [string]$Racine = (Join-Path $PSScriptRoot '..\..\deploy'),
    [string]$Horodatage = 'http://timestamp.digicert.com'
)
$ErrorActionPreference = 'Stop'

function Find-SignTool {
    $cmd = Get-Command signtool.exe -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    $kits = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin'
    $found = Get-ChildItem -LiteralPath $kits -Recurse -Filter signtool.exe -ErrorAction SilentlyContinue |
             Where-Object { $_.FullName -match '\\x64\\' } | Sort-Object FullName -Descending | Select-Object -First 1
    if (-not $found) { throw "signtool.exe introuvable : installez le Windows SDK (composant « Signing Tools »)." }
    return $found.FullName
}

if ($CreerCertificatInterne) {
    $cert = New-SelfSignedCertificate -Type CodeSigningCert -Subject 'CN=DanCI - Metre & BOQ (interne)' `
            -CertStoreLocation Cert:\CurrentUser\My -KeyExportPolicy Exportable -NotAfter (Get-Date).AddYears(3)
    $cer = Join-Path $PSScriptRoot 'DanCI_certificat_interne.cer'
    Export-Certificate -Cert $cert -FilePath $cer | Out-Null
    $Empreinte = $cert.Thumbprint
    Write-Host "Certificat interne cree ($Empreinte) ; a deployer sur les postes : $cer" -ForegroundColor Yellow
}

if (-not $Pfx -and -not $Empreinte) { throw 'Indiquez -Pfx ou -Empreinte (ou -CreerCertificatInterne).' }
$signtool = Find-SignTool
$files = Get-ChildItem -LiteralPath $Racine -Recurse -File -Filter 'DanCI.*.dll'
if ($files.Count -eq 0) { throw "Aucune DLL DanCI.* sous $Racine : compilez d'abord les configurations R2025, R2026, R2027." }

$signArgs = @('sign', '/fd', 'SHA256', '/tr', $Horodatage, '/td', 'SHA256', '/d', 'DanCI - Metre & BOQ')
if ($Pfx) {
    $signArgs += @('/f', $Pfx)
    if ($MotDePasse) { $signArgs += @('/p', [Runtime.InteropServices.Marshal]::PtrToStringBSTR([Runtime.InteropServices.Marshal]::SecureStringToBSTR($MotDePasse))) }
} else {
    $signArgs += @('/sha1', $Empreinte)
}

foreach ($f in $files) {
    & $signtool @signArgs $f.FullName | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "Signature echouee : $($f.FullName)" }
    & $signtool verify /pa /q $f.FullName | Out-Null
    if ($LASTEXITCODE -eq 0) {
        Write-Host ('signee et verifiee : ' + $f.FullName) -ForegroundColor Green
    } else {
        Write-Host ('signee (certificat non reconnu sur ce poste) : ' + $f.FullName) -ForegroundColor Yellow
    }
}
Write-Host "$($files.Count) DLL signee(s). Refaites ensuite les paquets ETAPE1 (zip)." -ForegroundColor Green
