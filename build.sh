#!/bin/sh
# Baut das Plugin mit dem .NET 10 SDK (kein Docker nötig).
# Ergebnis: Ordner ./SmartSearch_1.9.98.1 mit DLL, meta.json und logo.png
set -e
cd "$(dirname "$0")"

if ! command -v dotnet >/dev/null 2>&1; then
  echo ".NET 10 SDK fehlt. Ubuntu/Debian:  sudo apt install dotnet-sdk-10.0"
  exit 1
fi

dotnet publish Jellyfin.Plugin.SmartSearch -c Release -o out

rm -rf SmartSearch_1.9.98.1
mkdir SmartSearch_1.9.98.1
cp out/Jellyfin.Plugin.SmartSearch.dll meta.json logo.png SmartSearch_1.9.98.1/
echo "Fertig: Ordner SmartSearch_1.9.98.1 in den Jellyfin-Plugin-Ordner kopieren und Jellyfin neu starten."
