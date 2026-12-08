# Hashtag Search – Jellyfin-Plugin (ab 12.4)

von RostigerSpieler

![Logo](logo.png)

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

## Installieren

1. Den Ordner `HashtagSearch_1.7.3.0` in den Plugin-Ordner von Jellyfin kopieren
   - Windows: `C:\ProgramData\Jellyfin\Server\plugins\`
   - Docker: `/config/plugins/` (bzw. `/config/data/plugins/`, je nach Image)
   - Debian/Ubuntu: `/var/lib/jellyfin/plugins/`
2. Jellyfin neu starten
3. Prüfen: Dashboard → Plugins → „Hashtag Search“ ist aktiv.

## Hinweis

Gibt es zu einem `#Begriff` keinen Treffer, fällt Jellyfin auf die normale Titelsuche zurück.
