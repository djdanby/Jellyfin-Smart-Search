@echo off
schtasks /Run /TN "Jellyfin\start" >nul
if errorlevel 1 (
  echo Aufgabe "Jellyfin\start" fehlt - bitte zuerst "Einrichten (einmalig).bat" ausfuehren.
  pause
)
