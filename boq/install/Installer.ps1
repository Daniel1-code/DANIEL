<#
.SYNOPSIS
    Installe DanCI - Metre & BOQ pour l'utilisateur courant (aucun droit administrateur).

.DESCRIPTION
    A lancer depuis le dossier decompresse du paquet (DanCI-BOQ-<version>-Revit<annee>.zip).
    L'annee de Revit est lue dans le manifeste DanCI.BOQ.addin du paquet. Copie :
      DanCI.BOQ.addin  -> %AppData%\Autodesk\Revit\Addins\<annee>\
      DanCI.BOQ\       -> %AppData%\Autodesk\Revit\Addins\<annee>\DanCI.BOQ\
    Les fichiers telecharges sont debloques (sinon Revit refuse de charger les DLL).

    Installateur UNIQUE : en un double-clic il
      - verifie que la version de Revit du paquet est installee sur ce poste (sinon : arret, avec le
        nom du bon fichier a telecharger) ;
      - affiche la version deja installee et la nouvelle, et demande confirmation avant un retour
        a une version plus ancienne ;
      - installe aussi les composants PDF (ETAPE2, ETAPE3) et le paquet des AUTRES versions de Revit
        installees, s'ils se trouvent a cote du paquet ou dans le dossier Telechargements
        (inutile de les decompresser) ;
      - controle le resultat (version reellement en place, composants PDF).

.PARAMETER Uninstall
    Desinstalle l'extension pour l'annee du paquet (pour l'utilisateur et, en administrateur, pour tous).

.PARAMETER NoPrompt
    Aucune question (installation automatisee) : un retour en arriere de version est refuse.
    Alias : -Silencieux.

.PARAMETER TousUtilisateurs
    Deploiement par le service informatique (administrateur) : installe dans
    %ProgramData%\Autodesk\Revit\Addins\<annee> pour TOUS les utilisateurs du poste.

.PARAMETER Licence
    Fichier .danci-licence a installer (tous utilisateurs : %ProgramData%\DanCI\BOQ ; sinon %AppData%\DanCI\BOQ).
    Un fichier activation.json place a cote (nom + e-mail de la licence) est copie avec lui.

.PARAMETER BibliothequeEntreprise
    Chemin de la bibliotheque de prix partagee de l'entreprise (dossier reseau...), configure pour le poste.

.EXAMPLE
    Double-cliquer sur Installer.cmd
.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\Installer.ps1 -Uninstall
.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\Installer.ps1 -TousUtilisateurs -Silencieux -Licence \\serveur\danci\licence.danci-licence -BibliothequeEntreprise \\serveur\prix\bibliotheque.json
#>
[CmdletBinding()]
param(
    [string]$Source,
    [switch]$Uninstall,
    [Alias('Silencieux')][switch]$NoPrompt,
    [switch]$TousUtilisateurs,
    [string]$Licence,
    [string]$BibliothequeEntreprise
)

$ErrorActionPreference = 'Stop'

# Dossier du paquet. $PSScriptRoot n'est pas fiable en valeur par defaut d'un parametre sous
# Windows PowerShell 5.1 (il peut y etre vide) : on le resout ici, avec deux replis.
if ([string]::IsNullOrWhiteSpace($Source)) { $Source = $PSScriptRoot }
if ([string]::IsNullOrWhiteSpace($Source) -and $MyInvocation.MyCommand.Path) {
    $Source = Split-Path -Parent $MyInvocation.MyCommand.Path
}
if ([string]::IsNullOrWhiteSpace($Source)) { $Source = (Get-Location).Path }
$Source = $Source.TrimEnd('\', '/')
Write-Host "Paquet : $Source"

$manifestSrc = Join-Path -Path $Source -ChildPath 'DanCI.BOQ.addin'
$payloadSrc  = Join-Path -Path $Source -ChildPath 'DanCI.BOQ'
if (-not (Test-Path $manifestSrc)) {
    throw "DanCI.BOQ.addin introuvable dans $Source. Decompressez d'abord le .zip, puis lancez l'installeur depuis le dossier obtenu."
}

$match = Select-String -LiteralPath $manifestSrc -Pattern 'manifeste pour Revit (\d{4})' | Select-Object -First 1
if (-not $match) { throw "Annee de Revit introuvable dans $manifestSrc." }
$year = $match.Matches[0].Groups[1].Value

$appData = $env:APPDATA
if ([string]::IsNullOrWhiteSpace($appData)) { $appData = [Environment]::GetFolderPath('ApplicationData') }
if ([string]::IsNullOrWhiteSpace($appData)) { throw "Dossier AppData de l'utilisateur introuvable." }

# ---------------------------------------------------------------- fonctions
function Get-DllVersion([string]$dll) {
    if (-not (Test-Path -LiteralPath $dll)) { return $null }
    $v = (Get-Item -LiteralPath $dll).VersionInfo.FileVersion
    if ([string]::IsNullOrWhiteSpace($v)) { return $null }
    try { return [Version]$v } catch { return $null }
}
function Format-Version($v) { if ($v -eq $null) { return '(aucune)' } return ('{0}.{1}.{2}' -f $v.Major, $v.Minor, $v.Build) }

# Versions de Revit presentes sur le poste (dossier d'installation ou registre).
function Get-RevitYears {
    $years = @()
    foreach ($y in @('2023', '2024', '2025', '2026', '2027', '2028')) {
        $exe = Join-Path $env:ProgramFiles "Autodesk\Revit $y\Revit.exe"
        if ((Test-Path -LiteralPath $exe) -or (Test-Path -LiteralPath "HKLM:\SOFTWARE\Autodesk\Revit\$y") -or
            (Test-Path -LiteralPath "HKLM:\SOFTWARE\Autodesk\Revit\Autodesk Revit $y")) { $years += $y }
    }
    return $years
}

# Dossiers ou chercher les autres fichiers telecharges : a cote du paquet, et Telechargements.
function Get-SearchFolders {
    $list = @($Source, (Split-Path -Parent $Source))
    $dl = Join-Path $env:USERPROFILE 'Downloads'
    try {
        $reg = (Get-ItemProperty -Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders' -ErrorAction Stop).'{374DE290-123F-4565-9164-39C4925E467B}'
        if ($reg) { $dl = [Environment]::ExpandEnvironmentVariables($reg) }
    } catch { }
    $list += $dl
    return @($list | Where-Object { $_ -and (Test-Path -LiteralPath $_) } | Select-Object -Unique)
}

# Le fichier le plus recent qui correspond au motif, dans les dossiers de recherche.
function Find-Download([string]$pattern) {
    $found = foreach ($d in (Get-SearchFolders)) { Get-ChildItem -LiteralPath $d -Filter $pattern -File -ErrorAction SilentlyContinue }
    return $found | Sort-Object LastWriteTime -Descending | Select-Object -First 1
}

function Expand-ToTemp($zip) {
    $dir = Join-Path ([IO.Path]::GetTempPath()) ('DanCI-BOQ-' + [Guid]::NewGuid().ToString('N'))
    Unblock-File -LiteralPath $zip.FullName
    Expand-Archive -LiteralPath $zip.FullName -DestinationPath $dir -Force
    return $dir
}

function Confirm-Step([string]$question) {
    if ($NoPrompt) { return $false }
    $a = Read-Host "$question (O/N)"
    return ($a -match '^[oOyY]')
}

$packageVersion = Get-DllVersion (Join-Path $payloadSrc 'DanCI.BOQ.Addin.dll')
$revitYears = @(Get-RevitYears)

# ---------------------------------------------------------------- bonne version de Revit ?
if (-not $Uninstall -and $revitYears.Count -gt 0 -and ($revitYears -notcontains $year)) {
    Write-Host ''
    Write-Host "Ce paquet est pour Revit $year, qui n'est PAS installe sur ce poste." -ForegroundColor Red
    Write-Host ("Revit installe : " + ($revitYears -join ', ')) -ForegroundColor Yellow
    foreach ($y in $revitYears) {
        Write-Host ("  -> telechargez ETAPE1_Extension_DanCI-BOQ_" + (Format-Version $packageVersion) + "_Revit$y.zip") -ForegroundColor Yellow
    }
    if (-not (Confirm-Step "Installer quand meme pour Revit $year ?")) { throw "Installation annulee : mauvaise version de Revit." }
}

# Emplacements : utilisateur courant (defaut) ou tous les utilisateurs du poste (administrateur).
$userRoot    = Join-Path -Path $appData -ChildPath "Autodesk\Revit\Addins\$year"
$machineRoot = Join-Path -Path $env:ProgramData -ChildPath "Autodesk\Revit\Addins\$year"
$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if ($TousUtilisateurs -and -not $isAdmin) {
    throw "L'option -TousUtilisateurs demande les droits administrateur : lancez PowerShell en tant qu'administrateur."
}
$addinsRoot  = if ($TousUtilisateurs) { $machineRoot } else { $userRoot }
$manifestDst = Join-Path $addinsRoot 'DanCI.BOQ.addin'
$payloadDst  = Join-Path $addinsRoot 'DanCI.BOQ'
$dataRoot    = if ($TousUtilisateurs) { Join-Path $env:ProgramData 'DanCI\BOQ' } else { Join-Path $appData 'DanCI\BOQ' }

if (Get-Process -Name 'Revit' -ErrorAction SilentlyContinue) {
    throw "Revit est ouvert : fermez Revit (toutes les versions) puis relancez l'installeur."
}

if ($Uninstall) {
    foreach ($root in @($userRoot, $machineRoot)) {
        $m = Join-Path $root 'DanCI.BOQ.addin'; $p = Join-Path $root 'DanCI.BOQ'
        if (-not ((Test-Path $m) -or (Test-Path $p))) { continue }
        if ($root -eq $machineRoot -and -not $isAdmin) {
            Write-Host "Installation pour tous les utilisateurs trouvee ($root) : relancez en administrateur pour la retirer." -ForegroundColor Yellow
            continue
        }
        if (Test-Path $m) { Remove-Item $m -Force }
        if (Test-Path $p) { Remove-Item $p -Recurse -Force }
        Write-Host "DanCI - Metre & BOQ desinstalle de Revit $year ($root)." -ForegroundColor Green
    }
    return
}

# Une seule installation par poste : Revit chargerait deux fois l'extension (erreur au demarrage).
if ($TousUtilisateurs) {
    if (Test-Path (Join-Path $userRoot 'DanCI.BOQ.addin')) {
        Remove-Item (Join-Path $userRoot 'DanCI.BOQ.addin') -Force
        if (Test-Path (Join-Path $userRoot 'DanCI.BOQ')) { Remove-Item (Join-Path $userRoot 'DanCI.BOQ') -Recurse -Force }
        Write-Host "Ancienne installation de l'utilisateur courant retiree (remplacee par celle de tous les utilisateurs)." -ForegroundColor Yellow
    }
    Write-Host "Autres comptes du poste : s'ils avaient installe DanCI eux-memes, lancez Desinstaller.cmd sous leur compte." -ForegroundColor Yellow
} elseif (Test-Path (Join-Path $machineRoot 'DanCI.BOQ.addin')) {
    throw "DanCI est deja installe pour TOUS les utilisateurs de ce poste ($machineRoot) par le service informatique : la mise a jour se fait de la meme facon (option -TousUtilisateurs, en administrateur)."
}

if (-not (Test-Path (Join-Path $payloadSrc 'DanCI.BOQ.Addin.dll'))) {
    throw "Paquet incomplet : DanCI.BOQ\DanCI.BOQ.Addin.dll manquant."
}

# Version deja installee : un retour en arriere est demande explicitement (cause d'erreur deja vue).
$installedVersion = Get-DllVersion (Join-Path $payloadDst 'DanCI.BOQ.Addin.dll')
Write-Host ("Revit $year : version installee " + (Format-Version $installedVersion) + "  ->  nouvelle version " + (Format-Version $packageVersion))
if ($installedVersion -ne $null -and $packageVersion -ne $null -and $packageVersion -lt $installedVersion) {
    Write-Host "ATTENTION : ce paquet est PLUS ANCIEN que la version installee." -ForegroundColor Red
    Write-Host "Verifiez le nom du fichier : le plus recent porte le numero de version le plus grand." -ForegroundColor Yellow
    if (-not (Confirm-Step "Revenir quand meme a la version $(Format-Version $packageVersion) ?")) { throw "Installation annulee : version plus ancienne." }
}

# Fichiers venant d'Internet : Windows les marque, et Revit refuse alors de charger les DLL.
Get-ChildItem -LiteralPath $Source -Recurse -File | Unblock-File

# Composants PDF distribues a part : conserves s'ils sont deja installes et absents du paquet.
$pdfComponents = @('questpdf_skia.dll', 'questpdf_fonts_lato.br')
$keep = Join-Path ([IO.Path]::GetTempPath()) ('DanCI-BOQ-pdf-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $keep -Force | Out-Null
foreach ($f in $pdfComponents) {
    $installed = Join-Path $payloadDst $f
    if ((Test-Path -LiteralPath $installed) -and -not (Test-Path -LiteralPath (Join-Path $payloadSrc $f))) {
        Copy-Item -LiteralPath $installed $keep -Force
    }
}

# Configuration de l'installation precedente : sauvegardee en entier, puis on garde ce qui
# appartient a l'utilisateur (logo, prix saisis). Les regles et parametres sont ceux de la
# nouvelle version (sauvegarde disponible pour comparer).
$oldConfig = Join-Path $payloadDst 'config'
$keepConfig = Join-Path $keep 'config'
New-Item -ItemType Directory -Path $keepConfig -Force | Out-Null
if (Test-Path -LiteralPath $oldConfig) {
    $backup = Join-Path $appData ('DanCI\BOQ\sauvegardes\config_Revit' + $year + '_' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
    New-Item -ItemType Directory -Path $backup -Force | Out-Null
    Copy-Item -Path (Join-Path $oldConfig '*') -Destination $backup -Recurse -Force
    Write-Host "Ancienne configuration sauvegardee : $backup"
    foreach ($f in @('logo.png', 'logo.jpg')) {
        $p = Join-Path $oldConfig $f
        if (Test-Path -LiteralPath $p) { Copy-Item -LiteralPath $p $keepConfig -Force }
    }
    # Prix : la bibliotheque livree est vide ("prix": []) ; une liste non vide est donc a vous.
    $prices = Join-Path $oldConfig 'prix_unitaires.json'
    if ((Test-Path -LiteralPath $prices) -and ((Get-Content -LiteralPath $prices -Raw -Encoding UTF8) -match '"prix"\s*:\s*\[\s*\{')) {
        Copy-Item -LiteralPath $prices $keepConfig -Force
        Write-Host 'Vos prix de config\prix_unitaires.json sont conserves.'
    }
}

New-Item -ItemType Directory -Path $addinsRoot -Force | Out-Null
if (Test-Path $payloadDst) { Remove-Item $payloadDst -Recurse -Force }
Copy-Item $payloadSrc $payloadDst -Recurse -Force
Copy-Item $manifestSrc $manifestDst -Force
Get-ChildItem -LiteralPath $keep -File | Copy-Item -Destination $payloadDst -Force
Get-ChildItem -LiteralPath $keepConfig -File | Copy-Item -Destination (Join-Path $payloadDst 'config') -Force
Remove-Item -LiteralPath $keep -Recurse -Force

Write-Host ''
Write-Host "DanCI - Metre & BOQ installe pour Revit $year :" -ForegroundColor Green
Write-Host "  $manifestDst"
Write-Host "  $payloadDst"
Write-Host ''
# Composants PDF : installes depuis ETAPE2 / ETAPE3 s'ils sont a cote du paquet ou dans Telechargements.
function Install-PdfParts([string]$target) {
    foreach ($part in @('ETAPE2_Composants-PDF*.zip', 'ETAPE3_Composants-PDF*.zip')) {
        $zip = Find-Download $part
        if ($zip -eq $null) { continue }
        $dir = Expand-ToTemp $zip
        foreach ($f in $pdfComponents) {
            $file = Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $f -ErrorAction SilentlyContinue | Select-Object -First 1
            if ($file) { Copy-Item -LiteralPath $file.FullName $target -Force; Write-Host "  composant PDF $f installe (depuis $($zip.Name))" }
        }
        Remove-Item -LiteralPath $dir -Recurse -Force -ErrorAction SilentlyContinue
    }
}
if (@($pdfComponents | Where-Object { -not (Test-Path -LiteralPath (Join-Path $payloadDst $_)) }).Count -gt 0) { Install-PdfParts $payloadDst }

# Controle : la version en place est bien celle du paquet.
$now = Get-DllVersion (Join-Path $payloadDst 'DanCI.BOQ.Addin.dll')
if ($packageVersion -ne $null -and $now -ne $packageVersion) {
    throw ("Controle echoue : Revit $year a la version " + (Format-Version $now) + " au lieu de " + (Format-Version $packageVersion) + ".")
}
Write-Host ("Controle : version " + (Format-Version $now) + " en place pour Revit $year.") -ForegroundColor Green

$absent = @($pdfComponents | Where-Object { -not (Test-Path -LiteralPath (Join-Path $payloadDst $_)) })
if ($absent.Count -gt 0) {
    Write-Host ('Composants PDF absents (' + ($absent -join ', ') + ') : export PDF indisponible (Excel et CSV fonctionnent).') -ForegroundColor Yellow
    Write-Host 'Telechargez ETAPE2 et ETAPE3 dans le MEME dossier que ce paquet (ou dans Telechargements), puis relancez Installer.cmd.' -ForegroundColor Yellow
    Write-Host ''
} else {
    Write-Host 'Composants PDF COMPLETS : l''export PDF est disponible.' -ForegroundColor Green
}

# Autres versions de Revit installees : leur paquet de la MEME version est installe s'il est telecharge.
if (-not $env:DANCI_BOQ_CHILD) {
    foreach ($y in ($revitYears | Where-Object { $_ -ne $year })) {
        $other = Find-Download ("ETAPE1_Extension_DanCI-BOQ_" + (Format-Version $packageVersion) + "_Revit$y.zip")
        if ($other -eq $null) {
            $otherDll = Join-Path $appData "Autodesk\Revit\Addins\$y\DanCI.BOQ\DanCI.BOQ.Addin.dll"
            if (Test-Path -LiteralPath $otherDll) {
                Write-Host ("Revit $y : version " + (Format-Version (Get-DllVersion $otherDll)) + " installee ; pour la mettre a jour, telechargez aussi ETAPE1_Extension_DanCI-BOQ_" + (Format-Version $packageVersion) + "_Revit$y.zip.") -ForegroundColor Yellow
            }
            continue
        }
        Write-Host ''
        Write-Host "Revit $y : installation depuis $($other.Name)..." -ForegroundColor Cyan
        $dir = Expand-ToTemp $other
        $script = Get-ChildItem -LiteralPath $dir -Recurse -File -Filter 'Installer.ps1' | Select-Object -First 1
        $env:DANCI_BOQ_CHILD = '1'
        try { & $script.FullName -Source $script.DirectoryName -NoPrompt:$NoPrompt -TousUtilisateurs:$TousUtilisateurs } finally { Remove-Item Env:\DANCI_BOQ_CHILD -ErrorAction SilentlyContinue }
        Remove-Item -LiteralPath $dir -Recurse -Force -ErrorAction SilentlyContinue
    }
}

# Licence et bibliotheque de prix de l'entreprise (deploiement).
if ($Licence) {
    if (-not (Test-Path -LiteralPath $Licence)) { throw "Fichier de licence introuvable : $Licence" }
    New-Item -ItemType Directory -Path $dataRoot -Force | Out-Null
    Copy-Item -LiteralPath $Licence (Join-Path $dataRoot 'licence.danci-licence') -Force
    Write-Host "Licence installee : $(Join-Path $dataRoot 'licence.danci-licence') (verifiee par DanCI au demarrage)." -ForegroundColor Green
    # Licence nominative (0.112.0) : activation.json (nom + e-mail) place a cote du fichier de licence.
    $activation = Join-Path (Split-Path -Parent (Resolve-Path -LiteralPath $Licence)) 'activation.json'
    if (Test-Path -LiteralPath $activation) {
        Copy-Item -LiteralPath $activation (Join-Path $dataRoot 'activation.json') -Force
        Write-Host "Identite de la licence installee : $(Join-Path $dataRoot 'activation.json')." -ForegroundColor Green
    }
}
if ($BibliothequeEntreprise) {
    New-Item -ItemType Directory -Path $dataRoot -Force | Out-Null
    $json = '{ "chemin": ' + (ConvertTo-Json $BibliothequeEntreprise) + ' }'
    [IO.File]::WriteAllText((Join-Path $dataRoot 'bibliotheque_entreprise.json'), $json, (New-Object Text.UTF8Encoding $false))
    if (-not (Test-Path -LiteralPath $BibliothequeEntreprise)) {
        Write-Host "Bibliotheque de l'entreprise configuree, mais introuvable depuis ce compte pour l'instant : $BibliothequeEntreprise" -ForegroundColor Yellow
    } else {
        Write-Host "Bibliotheque de prix de l'entreprise configuree : $BibliothequeEntreprise" -ForegroundColor Green
    }
}

# Signature numerique de l'extension (editeur verifie par Windows).
$sig = Get-AuthenticodeSignature -LiteralPath (Join-Path $payloadDst 'DanCI.BOQ.Addin.dll')
if ($sig.Status -eq 'Valid') {
    Write-Host ("Signature numerique : valide (" + $sig.SignerCertificate.Subject + ").") -ForegroundColor Green
} elseif ($sig.SignerCertificate) {
    Write-Host ("Signature numerique : presente mais non reconnue sur ce poste (" + $sig.Status + ") : certificat interne a approuver par le service informatique.") -ForegroundColor Yellow
} else {
    Write-Host "Signature numerique : extension non signee (Revit demandera s'il faut la charger)." -ForegroundColor Yellow
}

Write-Host "Demarrez Revit $year : onglet DanCI > panneau Metre & BOQ > A propos."
Write-Host "Si Revit demande s'il faut charger l'extension, choisissez 'Toujours charger'."
