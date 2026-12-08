@echo off
REM Einmalig ausfuehren: legt drei geplante Aufgaben mit Admin-Rechten an.
REM Danach starten/stoppen die anderen .bat-Dateien Jellyfin ohne Nachfrage.

net session >nul 2>&1
if errorlevel 1 (
  echo Admin-Rechte werden angefordert - bitte im Windows-Fenster mit "Ja" bestaetigen.
  powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
  exit /b
)

powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0einrichten.ps1"
pause
