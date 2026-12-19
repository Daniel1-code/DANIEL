#!/usr/bin/env bash
# DanCI autonome : publie DanCI.exe (Windows x64, .NET inclus) et le zip d'installation.
# Usage : tools/package-standalone.sh [dossier_sortie]   (defaut : artifacts/)
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
OUT="${1:-$ROOT/artifacts}"
VER="$(grep -oP '(?<=<Version>)[^<]+' "$ROOT/Directory.Build.props")"
WORK="$(mktemp -d)"
trap 'rm -rf "${WORK:?}"' EXIT
dotnet publish "$ROOT/src/DanCI.BOQ.Standalone" -c R2026 --self-contained true -p:DebugType=none -o "$WORK/DanCI_Autonome/DanCI"
cp "$ROOT/install/autonome/"* "$WORK/DanCI_Autonome/"
mkdir -p "$OUT"
ZIP="$OUT/DanCI_Autonome_${VER}_win-x64.zip"
rm -f "$ZIP"
(cd "$WORK" && zip -qr9 "$ZIP" DanCI_Autonome)
echo "$ZIP"
