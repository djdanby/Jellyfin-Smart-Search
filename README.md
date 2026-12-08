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
| `#scifi` | findet „Science Fiction“ und „Sci-Fi & Fantasy“ |
| `#komö` | Wortanfang reicht, wenn es keinen exakten Treffer gibt |
| `Krieg` (ohne #) | normale Jellyfin-Suche wie bisher |

Groß-/Kleinschreibung, Umlaute (`#komoedie`), Leer- und Bindestriche sind egal.
Benutzerrechte und Bibliotheksfreigaben werden beachtet.
Gesucht wird in **Genres und Tags**. Sammel-Genres wie „Action & Adventure“
werden auch über ihre Teile gefunden (`#adventure`).

## Einstellungen

Dashboard → Plugins → Hashtag Search:

- **Eingebaute Begriffe verwenden**: an/aus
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

1. Den Ordner `HashtagSearch_1.3.0.0` in den Plugin-Ordner von Jellyfin kopieren
   - Windows: `C:\ProgramData\Jellyfin\Server\plugins\`
   - Docker: `/config/plugins/` (bzw. `/config/data/plugins/`, je nach Image)
   - Debian/Ubuntu: `/var/lib/jellyfin/plugins/`
2. Jellyfin neu starten
3. Prüfen: Dashboard → Plugins → „Hashtag Search“ ist aktiv.

## Hinweis

Gibt es zu einem `#Begriff` keinen Treffer, fällt Jellyfin auf die normale Titelsuche zurück.
