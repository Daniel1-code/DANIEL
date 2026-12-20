; DanCI autonome — installateur Windows classique (Setup.exe), etape 4.
; Construit par tools/package-standalone.sh avec NSIS (makensis), sous Linux ou Windows :
;   makensis -DVERSION=0.254.0 -DSRCDIR=<dossier publie DanCI> -DOUTFILE=<Setup.exe> -DASSETS=<dossier images> DanCI-Setup.nsi
; Meme installation que Installer.cmd : pour l'utilisateur courant, SANS droit administrateur,
; dans %LOCALAPPDATA%\Programs\DanCI. L'extension Revit n'est pas touchee.
; La desinstallation garde la licence, les projets et les exports (ils ne sont pas dans ce dossier).

Unicode true
Target amd64-unicode   ; installateur 64 bits : DanCI demande de toute facon Windows 64 bits
SetCompressor /SOLID lzma
ManifestDPIAware true
RequestExecutionLevel user

!ifndef VERSION
  !error "Definir VERSION (ex. -DVERSION=0.254.0)"
!endif
!ifndef SRCDIR
  !error "Definir SRCDIR (dossier publie qui contient DanCI.exe)"
!endif
!ifndef OUTFILE
  !define OUTFILE "DanCI_Autonome_${VERSION}_Setup.exe"
!endif
!ifndef ASSETS
  !define ASSETS "."
!endif

!define APPNAME "DanCI"
!define APPFULL "DanCI — Métré & BOQ (autonome)"
!define PUBLISHER "DanCI"
!define UNINSTKEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\DanCI"
!define UNINSTEXE "Desinstaller DanCI.exe"

Name "${APPFULL}"
Caption "Installation de ${APPFULL} ${VERSION}"
OutFile "${OUTFILE}"
; Dossier fixe (comme Installer.cmd) : pas de choix de dossier, donc aucun risque d'installer
; puis de supprimer dans un dossier personnel.
InstallDir "$LOCALAPPDATA\Programs\DanCI"
BrandingText "DanCI ${VERSION}"
ShowInstDetails nevershow
ShowUninstDetails nevershow

VIProductVersion "${VERSION}.0"
VIAddVersionKey /LANG=1036 "ProductName" "${APPFULL}"
VIAddVersionKey /LANG=1036 "FileDescription" "Installation de DanCI (version autonome, sans Revit)"
VIAddVersionKey /LANG=1036 "FileVersion" "${VERSION}"
VIAddVersionKey /LANG=1036 "ProductVersion" "${VERSION}"
VIAddVersionKey /LANG=1036 "CompanyName" "${PUBLISHER}"
VIAddVersionKey /LANG=1036 "LegalCopyright" "© DanCI"

!include "MUI2.nsh"
!include "x64.nsh"
!include "WinVer.nsh"
!include "FileFunc.nsh"

!define MUI_ICON "${ASSETS}\DanCI.ico"
!define MUI_UNICON "${ASSETS}\DanCI.ico"
!define MUI_WELCOMEFINISHPAGE_BITMAP "${ASSETS}\setup-side.bmp"
!define MUI_UNWELCOMEFINISHPAGE_BITMAP "${ASSETS}\setup-side.bmp"
!define MUI_HEADERIMAGE
!define MUI_HEADERIMAGE_RIGHT
!define MUI_HEADERIMAGE_BITMAP "${ASSETS}\setup-header.bmp"
!define MUI_ABORTWARNING
!define MUI_ABORTWARNING_TEXT "Arrêter l'installation de DanCI ?"

!define MUI_WELCOMEPAGE_TITLE "DanCI — Métré & BOQ$\r$\nversion autonome ${VERSION}"
!define MUI_WELCOMEPAGE_TEXT "DanCI ouvre vos maquettes IFC et vos plans DXF ou PDF, sans Revit, et en tire le métré, le BOQ, les prix, le planning et les exports.$\r$\n$\r$\nInstallation pour votre compte Windows seulement : aucun droit administrateur n'est demandé.$\r$\n$\r$\nSi DanCI est déjà installé, il est mis à jour. Votre licence, vos projets et vos exports sont conservés.$\r$\n$\r$\nCliquez sur Suivant pour continuer."
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_INSTFILES
!define MUI_FINISHPAGE_TITLE "DanCI est installé"
!define MUI_FINISHPAGE_TEXT "Un raccourci « DanCI » est sur le Bureau et dans le menu Démarrer.$\r$\n$\r$\nPour ouvrir une maquette : clic droit sur un fichier .ifc > Ouvrir avec > DanCI."
!define MUI_FINISHPAGE_RUN "$INSTDIR\DanCI.exe"
!define MUI_FINISHPAGE_RUN_TEXT "Lancer DanCI maintenant"
!define MUI_FINISHPAGE_SHOWREADME "$INSTDIR\LISEZ-MOI.txt"
!define MUI_FINISHPAGE_SHOWREADME_TEXT "Lire le mode d'emploi (LISEZ-MOI)"
!define MUI_FINISHPAGE_SHOWREADME_NOTCHECKED
!insertmacro MUI_PAGE_FINISH

!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES

!insertmacro MUI_LANGUAGE "French"

; ---------------------------------------------------------------- controles au demarrage
Function .onInit
  ${IfNot} ${RunningX64}
    MessageBox MB_ICONSTOP "DanCI demande Windows 64 bits (Windows 10 ou 11)."
    Abort
  ${EndIf}
  ${IfNot} ${AtLeastWin10}
    MessageBox MB_ICONSTOP "DanCI demande Windows 10 ou Windows 11."
    Abort
  ${EndIf}
FunctionEnd

; DanCI ouvert ? Un programme en cours ne peut pas etre remplace : on demande de le fermer.
!macro CheckNotRunning UN
Function ${UN}CheckNotRunning
  retry:
  IfFileExists "$INSTDIR\DanCI.exe" 0 done
  ClearErrors
  FileOpen $0 "$INSTDIR\DanCI.exe" a
  IfErrors 0 closeit
  MessageBox MB_RETRYCANCEL|MB_ICONEXCLAMATION "DanCI est ouvert. Fermez-le, puis cliquez sur Réessayer." IDRETRY retry
  Abort
  closeit:
  FileClose $0
  done:
FunctionEnd
!macroend
!insertmacro CheckNotRunning ""
!insertmacro CheckNotRunning "un."

; ---------------------------------------------------------------- installation
Section "DanCI" SecMain
  SectionIn RO
  Call CheckNotRunning
  SetShellVarContext current

  ; Mise a jour : copie du dossier config (prix ou regles modifies a la main), puis ancien programme retire.
  ; On ne supprime le dossier que s'il contient bien DanCI (DanCI.exe et DanCI.dll).
  ${If} ${FileExists} "$INSTDIR\DanCI.exe"
  ${AndIf} ${FileExists} "$INSTDIR\DanCI.dll"
    ${If} ${FileExists} "$INSTDIR\config\*.*"
      ${GetTime} "" "L" $0 $1 $2 $3 $4 $5 $6
      StrCpy $7 "$LOCALAPPDATA\Programs\DanCI_config_$2$1$0-$4$5$6"
      CreateDirectory "$7"
      CopyFiles /SILENT "$INSTDIR\config\*.*" "$7"
    ${EndIf}
    RMDir /r "$INSTDIR"
  ${EndIf}

  SetOutPath "$INSTDIR"
  File /r "${SRCDIR}\*.*"
  File "/oname=LISEZ-MOI.txt" "${ASSETS}\LISEZ-MOI.txt"
  WriteUninstaller "$INSTDIR\${UNINSTEXE}"

  ; Raccourcis (memes noms que Installer.cmd : une installation par le zip est simplement remplacee)
  CreateShortcut "$DESKTOP\DanCI.lnk" "$INSTDIR\DanCI.exe" "" "$INSTDIR\DanCI.exe" 0 SW_SHOWNORMAL "" "DanCI - Métré & BOQ (fichiers IFC, plans DXF)"
  CreateShortcut "$SMPROGRAMS\DanCI.lnk" "$INSTDIR\DanCI.exe" "" "$INSTDIR\DanCI.exe" 0 SW_SHOWNORMAL "" "DanCI - Métré & BOQ (fichiers IFC, plans DXF)"

  ; « Ouvrir avec DanCI » pour les .ifc (utilisateur courant ; le programme par defaut n'est PAS change)
  WriteRegStr HKCU "Software\Classes\DanCI.ifc" "" "Maquette IFC (DanCI)"
  WriteRegStr HKCU "Software\Classes\DanCI.ifc\DefaultIcon" "" "$INSTDIR\DanCI.exe,0"
  WriteRegStr HKCU "Software\Classes\DanCI.ifc\shell\open\command" "" '"$INSTDIR\DanCI.exe" "%1"'
  WriteRegStr HKCU "Software\Classes\.ifc\OpenWithProgids" "DanCI.ifc" ""

  ; Programmes et fonctionnalites (Parametres > Applications)
  WriteRegStr HKCU "${UNINSTKEY}" "DisplayName" "${APPFULL}"
  WriteRegStr HKCU "${UNINSTKEY}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKCU "${UNINSTKEY}" "Publisher" "${PUBLISHER}"
  WriteRegStr HKCU "${UNINSTKEY}" "DisplayIcon" "$INSTDIR\DanCI.exe,0"
  WriteRegStr HKCU "${UNINSTKEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${UNINSTKEY}" "UninstallString" '"$INSTDIR\${UNINSTEXE}"'
  WriteRegStr HKCU "${UNINSTKEY}" "QuietUninstallString" '"$INSTDIR\${UNINSTEXE}" /S'
  WriteRegDWORD HKCU "${UNINSTKEY}" "NoModify" 1
  WriteRegDWORD HKCU "${UNINSTKEY}" "NoRepair" 1
  ${GetSize} "$INSTDIR" "/S=0K" $0 $1 $2
  IntFmt $0 "0x%08X" $0
  WriteRegDWORD HKCU "${UNINSTKEY}" "EstimatedSize" "$0"

  System::Call 'shell32::SHChangeNotify(i 0x08000000, i 0, p 0, p 0)'
SectionEnd

; ---------------------------------------------------------------- desinstallation
Section "Uninstall"
  Call un.CheckNotRunning
  SetShellVarContext current
  Delete "$DESKTOP\DanCI.lnk"
  Delete "$SMPROGRAMS\DanCI.lnk"
  DeleteRegKey HKCU "Software\Classes\DanCI.ifc"
  DeleteRegValue HKCU "Software\Classes\.ifc\OpenWithProgids" "DanCI.ifc"
  DeleteRegKey HKCU "${UNINSTKEY}"
  ; Seulement le dossier du programme, et seulement s'il contient bien DanCI.
  ; Licence (%APPDATA%\DanCI\BOQ, %LOCALAPPDATA%\DanCI), projets et exports (a cote des IFC, Documents\DanCI) restent.
  ${If} ${FileExists} "$INSTDIR\DanCI.exe"
  ${AndIf} ${FileExists} "$INSTDIR\DanCI.dll"
    RMDir /r "$INSTDIR"
  ${Else}
    Delete "$INSTDIR\${UNINSTEXE}"
    RMDir "$INSTDIR"
  ${EndIf}
  System::Call 'shell32::SHChangeNotify(i 0x08000000, i 0, p 0, p 0)'
SectionEnd
