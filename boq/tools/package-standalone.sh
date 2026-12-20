#!/usr/bin/env bash
# DanCI autonome : publie DanCI.exe (Windows x64, .NET inclus), le zip d'installation et Setup.exe (NSIS).
# Usage : tools/package-standalone.sh [dossier_sortie]   (defaut : artifacts/)
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
OUT="${1:-$ROOT/artifacts}"
VER="$(grep -oP '(?<=<Version>)[^<]+' "$ROOT/Directory.Build.props")"
WORK="$(mktemp -d)"
trap 'rm -rf "${WORK:?}"' EXIT
dotnet publish "$ROOT/src/DanCI.BOQ.Standalone" -c R2026 --self-contained true -p:DebugType=none -o "$WORK/DanCI_Autonome/DanCI"
cp "$ROOT/install/autonome/"*.cmd "$ROOT/install/autonome/"*.ps1 "$ROOT/install/autonome/LISEZ-MOI.txt" "$WORK/DanCI_Autonome/"
mkdir -p "$OUT"
ZIP="$OUT/DanCI_Autonome_${VER}_win-x64.zip"
rm -f "$ZIP"
(cd "$WORK" && zip -qr9 "$ZIP" DanCI_Autonome)
echo "$ZIP"
# Setup.exe : installateur Windows classique (assistant, desinstallation dans Parametres > Applications).
if command -v makensis >/dev/null 2>&1; then
  ASSETS="$WORK/assets"
  mkdir -p "$ASSETS"
  cp "$ROOT/src/DanCI.BOQ.Standalone/DanCI.ico" "$ROOT/install/autonome/setup-side.bmp" "$ROOT/install/autonome/setup-header.bmp" "$ROOT/install/autonome/LISEZ-MOI.txt" "$ASSETS/"
  SETUP="$OUT/DanCI_Autonome_${VER}_Setup.exe"
  rm -f "$SETUP"
  makensis -V2 -INPUTCHARSET UTF8 -DVERSION="$VER" -DSRCDIR="$WORK/DanCI_Autonome/DanCI" -DASSETS="$ASSETS" -DOUTFILE="$SETUP" "$ROOT/install/autonome/DanCI-Setup.nsi"
  echo "$SETUP"
else
  echo "makensis introuvable : Setup.exe non construit (installer NSIS : apt-get install nsis, ou nsis.sourceforge.io)." >&2
fi
