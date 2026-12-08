@echo off
schtasks /Run /TN "Jellyfin\stop" >nul
if errorlevel 1 (
  echo Aufgabe "Jellyfin\stop" fehlt - bitte zuerst "Einrichten (einmalig).bat" ausfuehren.
  pause
)
