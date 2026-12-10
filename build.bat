@echo off
REM Baut das Plugin mit dem .NET 10 SDK (kein Docker noetig).
REM Ergebnis: Ordner SmartSearch_1.9.98.1 mit DLL, meta.json und logo.png
REM Die Ausgabe des Builds landet zusaetzlich in build.log.
cd /d "%~dp0"

where dotnet >nul 2>nul
if errorlevel 1 (
  echo .NET 10 SDK fehlt. Installieren mit:  winget install Microsoft.DotNet.SDK.10
  echo .NET 10 SDK fehlt. > build.log
  pause
  exit /b 1
)

dotnet publish Jellyfin.Plugin.SmartSearch -c Release -o out > build.log 2>&1
set BUILD_ERR=%errorlevel%
type build.log
if not "%BUILD_ERR%"=="0" (
  echo BUILD FEHLGESCHLAGEN >> build.log
  pause
  exit /b 1
)

if exist SmartSearch_1.9.98.1 rmdir /s /q SmartSearch_1.9.98.1
mkdir SmartSearch_1.9.98.1
copy out\Jellyfin.Plugin.SmartSearch.dll SmartSearch_1.9.98.1\ >nul
copy meta.json SmartSearch_1.9.98.1\ >nul
copy logo.png SmartSearch_1.9.98.1\ >nul
echo BUILD OK >> build.log
echo Fertig: Ordner SmartSearch_1.9.98.1 in den Jellyfin-Plugin-Ordner kopieren und Jellyfin neu starten.
timeout /t 5 >nul
