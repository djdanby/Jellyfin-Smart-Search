#!/bin/sh
# Baut das Plugin mit dem .NET 10 SDK (kein Docker nötig).
# Ergebnis: Ordner ./HashtagSearch_1.2.0.0 mit DLL, meta.json und logo.png
set -e
cd "$(dirname "$0")"

if ! command -v dotnet >/dev/null 2>&1; then
  echo ".NET 10 SDK fehlt. Ubuntu/Debian:  sudo apt install dotnet-sdk-10.0"
  exit 1
fi

dotnet publish Jellyfin.Plugin.HashtagSearch -c Release -o out

rm -rf HashtagSearch_1.2.0.0
mkdir HashtagSearch_1.2.0.0
cp out/Jellyfin.Plugin.HashtagSearch.dll meta.json logo.png HashtagSearch_1.2.0.0/
echo "Fertig: Ordner HashtagSearch_1.2.0.0 in den Jellyfin-Plugin-Ordner kopieren und Jellyfin neu starten."
