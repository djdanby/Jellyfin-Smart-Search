@echo off
schtasks /Run /TN "Jellyfin\restart" >nul
if errorlevel 1 (
  echo Aufgabe "Jellyfin\restart" fehlt - bitte zuerst "Einrichten (einmalig).bat" ausfuehren.
  pause
)
