@echo off
REM Baut das Plugin mit dem .NET 10 SDK (kein Docker noetig).
REM Ergebnis: Ordner HashtagSearch_1.9.0.0 mit DLL, meta.json und logo.png
REM Die Ausgabe des Builds landet zusaetzlich in build.log.
cd /d "%~dp0"

where dotnet >nul 2>nul
if errorlevel 1 (
  echo .NET 10 SDK fehlt. Installieren mit:  winget install Microsoft.DotNet.SDK.10
  echo .NET 10 SDK fehlt. > build.log
  pause
  exit /b 1
)

dotnet publish Jellyfin.Plugin.HashtagSearch -c Release -o out > build.log 2>&1
set BUILD_ERR=%errorlevel%
type build.log
if not "%BUILD_ERR%"=="0" (
  echo BUILD FEHLGESCHLAGEN >> build.log
  pause
  exit /b 1
)

if exist HashtagSearch_1.9.0.0 rmdir /s /q HashtagSearch_1.9.0.0
mkdir HashtagSearch_1.9.0.0
copy out\Jellyfin.Plugin.HashtagSearch.dll HashtagSearch_1.9.0.0\ >nul
copy meta.json HashtagSearch_1.9.0.0\ >nul
copy logo.png HashtagSearch_1.9.0.0\ >nul
echo BUILD OK >> build.log
echo Fertig: Ordner HashtagSearch_1.9.0.0 in den Jellyfin-Plugin-Ordner kopieren und Jellyfin neu starten.
timeout /t 5 >nul
