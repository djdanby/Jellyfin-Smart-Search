# Hashtag Search – Jellyfin-Plugin

<img src="logo.png" alt="Hashtag Search" width="200" align="right" />

**Genre- und Tag-Suche per Hashtag direkt in der normalen Jellyfin-Suchleiste.**

Entwickler: **RostigerSpieler** · Jellyfin **12.4** · Version **1.9.4.0**

- `#Action` findet Filme, `##Action` Serien – in Genres **und** Tags
- kombinieren, ODER, ausschließen, Jahre und Jahrzehnte
- Spezialfilter: FSK, 4K/HD/SD, gesehen/ungesehen, Favoriten, neu
- deutsch und englisch (`#comedy` = `#Komödie`), Groß-/Kleinschreibung egal
- **eigene Tags** für Schauspieler, Filmreihen und Titel (`#buddy` = Bud Spencer & Terence Hill)
- Vorschläge beim Tippen, Hilfe-Button (?) für alle Benutzer, Treffer als Raster
- Einstellungen unter Dashboard → Plugins und links im Dashboard-Menü
- **Bedeutungssuche mit KI**: `?Rache in der Wüste` findet passende Filme/Serien nach Inhalt – lokal mit Ollama
- **mehrsprachig**: Deutsch, Englisch, Spanisch, Französisch, Italienisch, Niederländisch, Polnisch, Portugiesisch, Russisch, Türkisch – oben in den Einstellungen wählbar

## Installation über das Plugin-Repository (empfohlen)

1. Jellyfin → **Dashboard → Plugins → Repositories verwalten → +**
2. Name: `#Search`
   URL: `https://raw.githubusercontent.com/djdanby/Tagsearch-Plugin/main/manifest.json`
3. Im **Katalog** „Hashtag Search“ installieren und Jellyfin neu starten.

So zeigt Jellyfin Entwickler und Repository an und bietet neue Versionen automatisch als Update an.

> Hinweis: Das funktioniert nur, solange dieses GitHub-Repository **öffentlich** ist.

## Benutzung

Genre- und Tag-Suche direkt in der normalen Suchleiste:

| Eingabe | Ergebnis |
|---|---|
| `#Action` | alle **Filme** mit dem Genre oder Tag „Action“ |
| `##Action` | alle **Serien** mit dem Genre oder Tag „Action“ |
| `#comedy` | gleich wie `#Komödie` (deutsch und englisch gehen beide) |
| `#Krieg #Drama` | nur Titel mit **beidem** (UND) |
| `#Action\|#Thriller` | Titel mit **einem davon** (ODER) |
| `#Action -#Horror` | Action, aber **ohne** Horror |
| `#Action 1990-1999` | nur aus diesen Jahren (auch `#Action 1995`, `#90er`) |
| `#scifi` | findet „Science Fiction“ und „Sci-Fi & Fantasy“ |
| `#komö` | Wortanfang reicht, wenn es keinen exakten Treffer gibt |
| `Krieg` (ohne #) | normale Jellyfin-Suche wie bisher |

Groß-/Kleinschreibung, Umlaute (`#komoedie`), Leer- und Bindestriche sind egal.
Benutzerrechte und Bibliotheksfreigaben werden beachtet.
Gesucht wird in **Genres und Tags**. Sammel-Genres wie „Action & Adventure“
werden auch über ihre Teile gefunden (`#adventure`).

## Eigene Tags für Schauspieler, Filmreihen und Titel

In den Einstellungen unter „Eigene Tags“ kannst du Begriffe selbst anlegen:

| Tag | gebunden an | Werte | findet |
|---|---|---|---|
| `buddy` | Schauspieler | `Bud Spencer, Terence Hill` | `#buddy` = alle Filme mit einem der beiden |
| `marvel` | Filmreihe | `Marvel` | alle Filme aus Sammlungen mit „Marvel“ im Namen |
| `terminator` | Titel enthält | `Terminator` | alle Filme mit „Terminator“ im Titel |

Neue Filme werden automatisch mitgefunden. Mit `##buddy` geht es genauso für Serien,
und alles lässt sich kombinieren: `#buddy #Western`, `#buddy -#Komödie`.

## Bedeutungssuche mit KI (`?`)

Mit `?` sucht Jellyfin nach **Bedeutung** statt nach genauen Wörtern:

| Eingabe | findet z. B. |
|---|---|
| `?Rache in der Wüste` | Western und Thriller, in denen jemand in der Wüste Rache nimmt |
| `?lustiger Film für Kinder mit Tieren` | Familien- und Animationsfilme mit Tieren |
| `?Zeitreise` | auch Filme, bei denen „Zeitreise“ nur in der Inhaltsangabe steckt |

Ausgewertet werden Titel, Genres, Tags und Inhaltsangaben. Das passiert **lokal** mit
[Ollama](https://ollama.com) – nichts geht ins Internet, es kostet nichts.

**Einrichten:** (Tipp: das kleine **?** neben „Bedeutungssuche mit KI“ in den Einstellungen zeigt die passende Anleitung für Windows, Linux oder Docker)

1. Ollama installieren (Windows, Linux, macOS oder Docker) – auf dem Jellyfin-Server oder einem anderen Rechner im Netzwerk.
2. In den Plugin-Einstellungen unter „Bedeutungssuche mit KI“:
   - **aktivieren**
   - **Ollama-Adresse**: `http://localhost:11434` (gleicher Rechner) oder z. B. `http://192.168.1.50:11434`
   - **Modell**: Standard `bge-m3` (mehrsprachig, ca. 1,2 GB) – fehlt es, lädt das Plugin es selbst herunter
3. **Index jetzt aufbauen** klicken. Danach wird der Index jede Nacht automatisch aktualisiert
   (Dashboard → Geplante Aufgaben → „Hashtag Search: Bedeutungs-Index aktualisieren“). Nur geänderte Titel werden neu berechnet.

Läuft Ollama auf einem **anderen Rechner**, muss es dort fürs Netzwerk freigegeben sein:
Umgebungsvariable `OLLAMA_HOST=0.0.0.0` setzen und Ollama neu starten. Beim Umzug genügt es, die Adresse zu ändern;
bei gleichem Modell bleibt der Index gültig, bei anderem Modell wird er einmal neu aufgebaut.

## Spezialfilter

| Filter | findet |
|---|---|
| `#FSK0` `#FSK6` `#FSK12` `#FSK16` `#FSK18` | deutsche Altersfreigabe (auch `#ab12`) |
| `#4K` | ab 4K (auch `#UHD`, `#2160p`) |
| `#FullHD` | 1080p |
| `#HD` | 720p und 1080p |
| `#SD` | unter 720p |
| `#Ungesehen` / `#Gesehen` | nach deinem Gesehen-Status |
| `#Favorit` | deine Favoriten |
| `#Neu` | in den letzten 30 Tagen hinzugekommen |
| `#90er` `#2010er` | Jahrzehnt |

Alles lässt sich kombinieren: `#Action #Ungesehen #FSK16 -#Horror`. Auflösung gilt nur für Filme.

## Hilfe für alle Benutzer

- **?-Button** neben dem Suchfeld: Schreibweise, Filter und alle Genres/Tags der Bibliothek (Filme und Serien getrennt) zum Anklicken.
- **Liste beim Klick ins Suchfeld**: alle Genres/Tags und Filter zum Durchblättern, mit kurzer Erklärung oben.

## Vorschläge beim Tippen

Nach `#` oder `##` erscheint unter der Suchleiste eine Liste passender Begriffe
(Genres und Tags aus deiner Bibliothek, Synonyme, Spezialfilter).
Pfeiltasten zum Auswählen, Enter oder Tab zum Übernehmen, Esc zum Schließen.
In den Einstellungen abschaltbar.

## Raster-Ansicht

Bei #-Suchen stehen die Treffer nicht mehr in einer scrollenden Zeile, sondern als Raster:
10 Cover nebeneinander, dann geht es nach unten weiter, alle Treffer ohne Begrenzung.
Anzahl pro Zeile einstellbar; auf schmalen Bildschirmen automatisch weniger.

## Einstellungen

Dashboard → Plugins → Hashtag Search:

- **Sprache** (ganz oben): Einstellungen, Hilfe-Button und Vorschläge in der gewählten Sprache

- **Eingebaute Begriffe verwenden**: an/aus
- **Vorschläge beim Tippen**: an/aus
- **Treffer als Raster** und **Cover pro Zeile** (Standard 10)
- **Hilfe-Button (?)**: an/aus
- **Eigene Tags**: Begriff an Schauspieler, Filmreihe oder Titel binden
- **Tag-Übersicht**: alle Genres und Tags deiner Bibliothek mit Anzahl Filme/Serien, anklickbar
- **Eigene Begriffe**: eine Zeile pro Begriff, alles in einer Zeile ist gleichwertig, z. B.
  ```
  Zombie = Zombies, Untote
  Weihnachten = Xmas, Christmas, Weihnachtsfilm
  Ballern = Action
  ```
  Dann finden `#Untote` (Filme) und `##Zombie` (Serien) alles mit einem dieser Wörter als Genre oder Tag.

## Eingebaute Begriffe (Synonyme)

Grundlage sind die offiziellen TMDB-Genres für Filme und Serien (deutsch + englisch)
plus gängige IMDb-Genres. Jede Zeile meint dasselbe (jeweils mit `#` für Filme und `##` für Serien):

| Begriff | gleichwertig |
|---|---|
| `#Action` | |
| `#Abenteuer` | `#Adventure` |
| `#Animation` | `#Animiert` `#Zeichentrick` `#Trickfilm` `#Anime` |
| `#Komödie` | `#Comedy` `#Lustig` |
| `#Krimi` | `#Crime` `#Verbrechen` |
| `#Dokumentarfilm` | `#Documentary` `#Doku` `#Dokumentation` |
| `#Drama` | |
| `#Familie` | `#Family` `#Familienfilm` |
| `#Fantasy` | `#Fantasie` |
| `#Historie` | `#History` `#Geschichte` `#Historisch` |
| `#Horror` | `#Grusel` |
| `#Musik` | `#Music` |
| `#Musical` | |
| `#Mystery` | |
| `#Liebesfilm` | `#Romance` `#Romantik` `#Liebe` |
| `#Science Fiction` | `#Sci-Fi` `#SciFi` `#SF` |
| `#TV-Film` | `#TV Movie` `#Fernsehfilm` |
| `#Thriller` | |
| `#Kriegsfilm` | `#War` `#Krieg` |
| `#Western` | |
| `#Kids` | `#Kinder` `#Kinderfilm` |
| `#News` | `#Nachrichten` |
| `#Reality` | `#Reality-TV` |
| `#Soap` | `#Seifenoper` |
| `#Talk` | `#Talkshow` |
| `#Politik` | `#Politics` |
| `#Biografie` | `#Biographie` `#Biography` `#Biopic` |
| `#Sport` | |
| `#Film-Noir` | `#Noir` |
| `#Kurzfilm` | `#Short` |
| `#Game-Show` | `#Spielshow` `#Quizshow` |
| `#Superheld` | `#Superhelden` `#Superhero` |

Alle anderen Tags aus deiner Bibliothek (z. B. TMDB-Schlagwörter oder eigene Tags)
funktionieren ebenfalls, einfach mit `#` davor.

## Bauen (ohne Docker)

Einmalig das **.NET 10 SDK** installieren:
- Windows: `winget install Microsoft.DotNet.SDK.10` (oder Installer von dotnet.microsoft.com)
- Ubuntu/Debian: `sudo apt install dotnet-sdk-10.0`

Dann:
- Windows: `build.bat` doppelklicken (Ausgabe steht auch in `build.log`)
- Linux: `sh build.sh`

Das SDK wird nur zum Bauen gebraucht, nicht auf dem Jellyfin-Server.

## Bauen ohne Internet (offline)

Im Ordner `offline-packages/` liegen die Jellyfin-Pakete (Version 12.4.0). Damit lässt sich das Plugin auch
ohne Zugriff auf nuget.org bauen (Linux/macOS/WSL, .NET 10 SDK):

```bash
bash tools/build-offline.sh
```

Das fertige Plugin liegt danach in `dist/` (Ordner und ZIP).

## Manuell installieren

1. Das ZIP aus dem Ordner [`releases/`](releases/) (oder aus den [Releases](https://github.com/djdanby/Tagsearch-Plugin/releases)) entpacken
   bzw. den gebauten Ordner `HashtagSearch_1.9.1.0` in den Plugin-Ordner von Jellyfin kopieren
   - Windows: `C:\ProgramData\Jellyfin\Server\plugins\`
   - Docker: `/config/plugins/` (bzw. `/config/data/plugins/`, je nach Image)
   - Debian/Ubuntu: `/var/lib/jellyfin/plugins/`
2. Jellyfin neu starten
3. Prüfen: Dashboard → Plugins → „Hashtag Search“ ist aktiv.

Bei manueller Installation zeigt Jellyfin „Entwickler/Repository: Unbekannt“ – das ist normal.

## Neue Version veröffentlichen

1. Version in `meta.json` und `.csproj` erhöhen, `build.bat` ausführen
2. Ordner-Inhalt (`Jellyfin.Plugin.HashtagSearch.dll`, `meta.json`, `logo.png`) als `hashtagsearch_<version>.zip` packen
3. GitHub-Release `v<version>` mit dem ZIP anlegen
4. In `manifest.json` einen neuen Eintrag oben in `versions` ergänzen (Version, Changelog, `targetAbi`, `sourceUrl`, MD5-`checksum`, `timestamp`)

## Jellyfin steuern (Windows, Ordner `tools/`)

Hilfsskripte für Jellyfin als Programm (Tray App) oder Windows-Dienst:

- `Einrichten (einmalig).bat` – legt drei geplante Aufgaben mit Admin-Rechten an (einmal bestätigen)
- `Jellyfin starten.bat` / `Jellyfin stoppen.bat`
- `Jellyfin neu starten.bat` – stoppt Jellyfin, löscht alte `HashtagSearch_*`-Ordner (behält die neueste Version) und startet neu

## Hinweis

Gibt es zu einem `#Begriff` keinen Treffer, fällt Jellyfin auf die normale Titelsuche zurück.
Benutzerrechte und Bibliotheksfreigaben werden immer beachtet.

## Änderungen

- **1.9.4** – ? neben „Bedeutungssuche mit KI“: Hilfe zum Einrichten von Ollama für Windows, Linux und Docker
- **1.9.3** – Hilfe (?) erklärt die KI-Suche mit anklickbaren Beispielen
- **1.9.2** – KI-Index wird automatisch aufgebaut, sobald die KI-Suche eingeschaltet ist
- **1.9.1** – Bedeutungssuche mit KI (`?Text`, lokal mit Ollama), Index als geplante Aufgabe, Einstellungsseite neu geordnet
- **1.8.0** – Mehrsprachig: Deutsch, Englisch, Spanisch, Französisch, Italienisch, Niederländisch, Polnisch, Portugiesisch, Russisch, Türkisch
- **1.7.3** – erste veröffentlichte Version: #/##-Suche, Filter, eigene Tags, Vorschläge, Hilfe-Button, Raster-Ansicht

## Autor

RostigerSpieler
