# Hashtag Search – Jellyfin-Plugin (ab 12.4)

von RostigerSpieler

![Logo](logo.png)

Tag-Suche direkt in der normalen Suchleiste:

| Eingabe | Ergebnis |
|---|---|
| `#Krieg` | alle Titel mit dem Tag „Krieg“ |
| `#Krieg #Drama` | nur Titel mit **beiden** Tags (UND) |
| `#Science Fiction` | Tags mit Leerzeichen funktionieren |
| `Krieg` (ohne #) | normale Jellyfin-Suche wie bisher |

Groß-/Kleinschreibung ist egal. Benutzerrechte und Bibliotheksfreigaben werden beachtet.

## Bauen (ohne Docker)

Einmalig das **.NET 10 SDK** installieren:
- Windows: `winget install Microsoft.DotNet.SDK.10` (oder Installer von dotnet.microsoft.com)
- Ubuntu/Debian: `sudo apt install dotnet-sdk-10.0`

Dann:
- Windows: `build.bat` doppelklicken
- Linux: `sh build.sh`

Das SDK wird nur zum Bauen gebraucht, nicht auf dem Jellyfin-Server.

## Installieren

1. Den Ordner `HashtagSearch_1.0.0.0` in den Plugin-Ordner von Jellyfin kopieren
   - Docker: `/config/plugins/` (bzw. `/config/data/plugins/`, je nach Image)
   - Debian/Ubuntu: `/var/lib/jellyfin/plugins/`
2. Jellyfin neu starten
3. Prüfen: Dashboard → Plugins → „Hashtag Search“ ist aktiv.
   Im Log steht beim Start: `Registered 1 external search providers: Hashtag Search (priority 0)`

## Hinweis

Gibt es zu einem `#Tag` keinen Treffer, fällt Jellyfin auf die normale Titelsuche zurück.
