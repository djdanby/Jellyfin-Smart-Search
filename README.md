# Jellyfin Smart Search – Jellyfin Plugin

<img src="logo.png" alt="Jellyfin Smart Search" width="200" align="right" />

**Genre, tag and AI search – right in the normal Jellyfin search bar.**
**Genre-, Tag- und KI-Suche – direkt in der normalen Jellyfin-Suchleiste.**

Developer / Entwickler: **RostigerSpieler** · Jellyfin **12.4** · Version **1.9.98.3** (test version / Testversion)

> ⚠️ **Test phase:** This plugin is still being tested. Bugs are possible – please make a backup of your Jellyfin settings before installing and report problems as an issue.
>
> ⚠️ **Testphase:** Dieses Plugin befindet sich noch in der Testphase. Fehler sind möglich – bitte vor der Installation die Jellyfin-Einstellungen sichern und Probleme als Issue melden.

**[English](#english)** · **[Deutsch](#deutsch)**

---

## English

### Features

- `#Action` finds movies, `##Action` finds series – in genres **and** tags
- combine (AND), OR, exclude, years and decades
- special filters: German age rating (FSK), 4K/HD/SD, watched/unwatched, favorites, new, **stars** (`#Stars<3`, `#Stars>7`)
- English and German terms (`#comedy` = `#Komödie`), case does not matter
- **custom tags** for actors, movie series, titles and own terms (`#buddy` = Bud Spencer & Terence Hill)
- clickable suggestions while typing, help button (?) for all users (also in the search bar of the Ratings plugin, if installed), results as a grid; the number of results is shown next to the (?)
- settings under Dashboard → Plugins and in the dashboard side menu
- **AI search by meaning**: `?revenge in the desert` finds matching movies/series by their plot – locally with Ollama; also knows actors and directors (`?movie with Kevin James`); optionally with a language model also indirect references (`?movie with the actor from King of Queens`)
- **admins and moderators only**: search by file format (`#mkv`, `#m2ts` …), video format (`#hevc`, `#av1` …), audio format (`#dts`, `#truehd`, `#atmos` …) and resolution (`#<720`, `#>=1080`); moderators are ticked in the settings
- **multilingual**: English, German, Spanish, French, Italian, Dutch, Polish, Portuguese, Russian, Turkish – selectable at the top of the settings

### Installation via plugin repository (recommended)

1. Jellyfin → **Dashboard → Plugins → Manage repositories → +**
2. Name: `#Search`
   URL: `https://raw.githubusercontent.com/djdanby/Jellyfin-Smart-Search/main/manifest.json`
3. Install “Jellyfin Smart Search” from the **catalog** and restart Jellyfin.

Jellyfin then shows developer and repository and offers new versions as updates automatically.

> Note: this only works while this GitHub repository is **public**.

### Usage

| Input | Result |
|---|---|
| `#Action` | all **movies** with the genre or tag “Action” |
| `##Action` | all **series** with the genre or tag “Action” |
| `#comedy` | same as `#Komödie` (English and German both work) |
| `#War #Drama` | only titles with **both** (AND) |
| `#Action\|#Thriller` | titles with **either** (OR) |
| `#Action -#Horror` | action, but **without** horror |
| `#Action 1990-1999` | only from these years (also `#Action 1995`, `#90s`) |
| `#scifi` | finds “Science Fiction” and “Sci-Fi & Fantasy” |
| `#comed` | the start of a word is enough if there is no exact match |
| `War` (without #) | normal Jellyfin search as before |

Case, accents/umlauts, spaces and hyphens do not matter. User permissions and library access are respected.
The search covers **genres and tags**. Combined genres like “Action & Adventure” are also found by their parts (`#adventure`).

### Custom tags for actors, movie series and titles

In the settings under “Custom tags” you can create your own terms:

| Tag | bound to | Values | finds |
|---|---|---|---|
| `buddy` | Actor | `Bud Spencer, Terence Hill` | `#buddy` = all movies with either of them |
| `marvel` | Movie series | `Marvel` | all movies from collections with “Marvel” in the name |
| `terminator` | Title contains | `Terminator` | all movies with “Terminator” in the title |
| `shooter` | Terms | `Action` | `#shooter` = the same as `#Action` (your own word for an existing genre or tag) |

New movies are found automatically. `##buddy` works the same for series, and everything can be combined: `#buddy #Western`, `#buddy -#Comedy`.

### AI search by meaning (`?`)

With `?` Jellyfin searches by **meaning** instead of exact words:

| Input | finds e.g. |
|---|---|
| `?revenge in the desert` | westerns and thrillers where someone takes revenge in the desert |
| `?funny movie for kids with animals` | family and animated movies with animals |
| `?time travel` | also movies where “time travel” only appears in the plot summary |

Only **one** `?` at the very start. Titles, genres, tags and plot summaries are analyzed – **locally** with
[Ollama](https://ollama.com). Nothing is sent to the internet and it costs nothing.

**Setup** (tip: the small **?** next to “AI search by meaning” in the settings shows the right guide for Windows, Linux or Docker):

1. Install Ollama (Windows, Linux, macOS or Docker) – on the Jellyfin server or another computer in your network. The plugin does **not** install Ollama itself.
2. In the plugin settings under “AI search by meaning”:
   - **Ollama address**: `http://localhost:11434` (same computer) or e.g. `http://192.168.1.50:11434`
   - choose the AI models – **none, one or both**, each can be switched on separately; the `?` search is on as soon as one is enabled:
     - **Embedding model** (meaning index): recommended `bge-m3` (multilingual, about 1.2 GB). Compares your description with the plots of all titles.
     - **Language model** (rewrites the search first, optional): recommended `qwen2.5:3b` (about 1.9 GB, also runs without a graphics card). Resolves indirect references,
       e.g. `?movie with the actor from King of Queens` → “movie with Kevin James”. Without the embedding model it searches directly in titles, genres, tags,
       plots and cast – no index needed. Costs 1–3 seconds of computing time per search.
     - **Provider of the language model** (selection menu): Ollama (local, free – default) or an online provider: OpenAI, Anthropic (Claude),
       Google Gemini, Mistral, OpenRouter or any OpenAI-compatible provider (own address). Online providers need their own **API key** (not the app
       subscription) and charge per search – with low-cost models a fraction of a cent. **Load models** fetches the provider’s current list,
       **Test connection** runs a sample search and shows the time. With an online provider every `?` search text is sent to the provider;
       the key stays on the server. Ollama is then not needed for the language model.
   - Missing models are downloaded into Ollama automatically.
3. Save. The index is built automatically as soon as the AI search is enabled (or via **Build index now**). After that it is updated every night
   (Dashboard → Scheduled Tasks → “Jellyfin Smart Search: Bedeutungs-Index aktualisieren”). Only changed titles are recalculated.

If Ollama runs on **another computer**, it must be opened to the network there: set the environment variable
`OLLAMA_HOST=0.0.0.0` and restart Ollama. When moving Ollama, just change the address; with the same model the index stays valid,
with a different model it is rebuilt once.

> **Security:** Ollama has **no login**. As long as it only listens on `localhost` this is fine.
> With `OLLAMA_HOST=0.0.0.0` **anyone on your network** can use it (load or delete models, use computing power).
> **Never expose Ollama to the internet** (no port forwarding to 11434) – ideally allow only the Jellyfin server via firewall.

### Special filters

| Filter | finds |
|---|---|
| `#FSK0` `#FSK6` `#FSK12` `#FSK16` `#FSK18` | German age rating (also `#ab12`) |
| `#4K` | 4K and up (also `#UHD`, `#2160p`) |
| `#FullHD` | 1080p |
| `#HD` | 720p and 1080p |
| `#SD` | below 720p |
| `#Unwatched` / `#Watched` | by your watched status (German: `#Ungesehen` / `#Gesehen`) |
| `#Favorite` | your favorites (`#Favorit`) |
| `#New` | added in the last 30 days (`#Neu`) |
| `#90s` `#2010s` | decade (`#90er`) |
| `#Stars<3` `#Stars>7` | rating (0–10) below/above the value, also `<=` `>=` (`#Sterne<3`) |

**Admins and moderators only** (for series, the episodes count):

| Filter | finds |
|---|---|
| `#mkv` `#mp4` `#m2ts` `#ts` `#avi` `#mov` `#wmv` `#webm` `#mpg` `#vob` `#iso` … | file format |
| `#h264` `#hevc` `#av1` `#vp9` `#mpeg2` `#mpeg4` `#vc1` … | video format |
| `#aac` `#mp3` `#ac3` `#eac3` `#dts` `#dtshd` `#dtsx` `#truehd` `#atmos` `#flac` `#opus` `#pcm` … | audio track format |
| `#<720` `#>360` `#>=1080` `#=2160` | picture height in pixels |

Everything can be combined: `#Action #Unwatched #FSK16 -#Horror`. Resolution applies to movies only.

### Help for all users

- **? button** next to the search field: syntax, filters, AI search and all genres/tags of the library (movies and series separately), clickable.
- **List when clicking into the search field**: all genres/tags and filters to browse, with a short explanation at the top.

### Suggestions while typing

After `#` or `##` a list of matching terms appears below the search bar (genres and tags from your library, synonyms, special filters).
Order: genres first (most frequent at the top), then custom tags and filters, then the other tags by frequency.
The (?) at the top right of the list opens the help – also in the search bar of the Ratings plugin.
Arrow keys to select, Enter or Tab to apply, Esc to close. Can be turned off in the settings.

### Grid view

For #-searches the results are shown as a grid instead of a scrolling row: 10 covers side by side, then continuing downwards,
all results without a limit. Covers per row are adjustable; fewer on narrow screens automatically.

### Settings

Dashboard → Plugins → Jellyfin Smart Search:

- **Language** (at the top): settings, help button and suggestions in the selected language
- **Use built-in terms**: on/off
- **Suggestions while typing**: on/off
- **Results as grid** and **covers per row** (default 10)
- **Help button (?)**: on/off
- **Custom tags**: bind a term to an actor, movie series, title – or, with “Terms”, to existing genres/tags (your own words, e.g. `Undead` → Terms → `Zombie, Zombies`)
- **Special filters**, **built-in terms** and **tag overview** of your library (clickable)
- **AI search by meaning (Ollama)**: address, embedding model and language model (each on/off), max. results, check connection, build index – with a **?** setup guide

### Built-in terms (synonyms)

Based on the official TMDB genres for movies and series (English + German) plus common IMDb genres.
Every line means the same (with `#` for movies and `##` for series) – see the [table in the German section](#eingebaute-begriffe-synonyme).
All other tags from your library (e.g. TMDB keywords or your own tags) work too, just put `#` in front.

### Building

Install the **.NET 10 SDK** once (Windows: `winget install Microsoft.DotNet.SDK.10`, Ubuntu/Debian: `sudo apt install dotnet-sdk-10.0`). Then:
- Windows: double-click `build.bat` (output also in `build.log`)
- Linux: `sh build.sh`

**Offline (without nuget.org):** the folder `offline-packages/` contains the Jellyfin packages (12.4.0):
`bash tools/build-offline.sh` – the finished plugin is in `dist/` (folder and ZIP).

The SDK is only needed for building, not on the Jellyfin server.

### Manual installation

1. Unzip the ZIP from [`releases/`](releases/) into a folder `SmartSearch_<version>` inside the Jellyfin plugin folder
   - Windows: `C:\ProgramData\Jellyfin\Server\plugins\` (or `<data folder>\plugins\`)
   - Docker: `/config/plugins/` (or `/config/data/plugins/`, depending on the image)
   - Debian/Ubuntu: `/var/lib/jellyfin/plugins/`
2. Restart Jellyfin
3. Check: Dashboard → Plugins → “Jellyfin Smart Search” is active.

With manual installation Jellyfin shows “Developer/Repository: Unknown” – that is normal.

### Changelog

- **1.9.98.3** (test version) – language model selectable: Ollama or online providers (OpenAI, Claude, Gemini, Mistral, OpenRouter, custom OpenAI-compatible) with API key, model list and connection test
- **1.9.98.2** (test version) – the suggestion list closes when clicking outside of it (also in the Ratings plugin search bar)
- **1.9.98.1** (test version) – clickable (?) in the suggestion list opens the help; the short help stays visible after `#` or `##` (also in the Ratings plugin search bar). Test versions are numbered 1.9.98.x, the final release will be 2.0.0.0
- **1.9.9.8** – Ratings plugin search bar: the suggestion list is no longer covered by its results window; same order and labels (Genre/Tag) while typing as when opening the list
- **1.9.9.7** – note that the plugin is still in the test phase; repository renamed to `Jellyfin-Smart-Search` (new manifest URL)
- **1.9.9.6** – better order in the suggestion list: genres first (most frequent at the top), then custom tags and filters, then the other tags from the metadata sorted by frequency instead of A–Z
- **1.9.9.5** – works together with the **Ratings plugin**: its own search bar at the top gets a help button (?) too; help and example tags are no longer hidden behind its results window (works with and without Ratings)
- **1.9.9.4** – new name: **Jellyfin Smart Search** (formerly Hashtag Search), new logo; settings and AI index are taken over automatically, delete the old `HashtagSearch_…` folder
- **1.9.9.3** – clearer labels in the settings: “recommended for the meaning search: bge-m3” and “recommended for rewriting (optional): qwen2.5:3b” instead of “default” twice (all 10 languages)
- **1.9.9.2** – optional language model (default `qwen2.5:3b`) rewrites `?` searches first (`?movie with the actor from King of Queens` → Kevin James); embedding model and language model can each be switched on separately (none, one or both)
- **1.9.9.1** – admins/moderators only: search by file, video and audio format and resolution (`#mkv`, `#hevc`, `#dts`, `#<720`), moderators are ticked in the settings; number of results next to the (?)
- **1.9.9** – new filter for the rating: `#Stars<3`, `#Stars>7` (also `#Sterne`); AI search (`?`) now also knows actors and director; a person named in the text (e.g. `?movie with Kevin James`) comes first
- **1.9.8** – terms (bound to: Terms) that are not a genre or tag, e.g. “Matrix”, are searched in the title
- **1.9.7** – “Custom terms” are now part of the custom tags table (bound to: Terms), with suggestions from your genres and tags
- **1.9.6** – tags in the drop-down list below the search field can be clicked (added to the search), also a second one
- **1.9.5** – security note on Ollama in the setup help and README
- **1.9.4** – ? next to “AI search by meaning”: setup guide for Ollama on Windows, Linux and Docker
- **1.9.3** – help (?) explains the AI search with clickable examples
- **1.9.2** – AI index is built automatically as soon as the AI search is enabled
- **1.9.1** – AI search by meaning (`?text`, locally with Ollama), index as scheduled task, settings page reordered
- **1.8.0** – multilingual: English, German, Spanish, French, Italian, Dutch, Polish, Portuguese, Russian, Turkish
- **1.7.3** – first published version: #/## search, filters, custom tags, suggestions, help button, grid view

---

## Deutsch

### Funktionen

- `#Action` findet Filme, `##Action` Serien – in Genres **und** Tags
- kombinieren, ODER, ausschließen, Jahre und Jahrzehnte
- Spezialfilter: FSK, 4K/HD/SD, gesehen/ungesehen, Favoriten, neu, **Sterne** (`#Sterne<3`, `#Sterne>7`)
- deutsch und englisch (`#comedy` = `#Komödie`), Groß-/Kleinschreibung egal
- **eigene Tags** für Schauspieler, Filmreihen, Titel und eigene Begriffe (`#buddy` = Bud Spencer & Terence Hill)
- anklickbare Vorschläge beim Tippen, Hilfe-Button (?) für alle Benutzer (auch in der Suchleiste des Ratings-Plugins, falls installiert), Treffer als Raster; die Anzahl der Treffer steht neben dem (?)
- Einstellungen unter Dashboard → Plugins und links im Dashboard-Menü
- **Bedeutungssuche mit KI**: `?Rache in der Wüste` findet passende Filme/Serien nach Inhalt – lokal mit Ollama; kennt auch Darsteller und Regie (`?Film mit Kevin James`); optional mit Sprachmodell auch Umwege (`?Film mit dem Darsteller aus King of Queens`)
- **nur für Admins und Moderatoren**: Suche nach Dateiformat (`#mkv`, `#m2ts` …), Videoformat (`#hevc`, `#av1` …), Tonformat (`#dts`, `#truehd`, `#atmos` …) und Auflösung (`#<720`, `#>=1080`); Moderatoren werden in den Einstellungen angehakt
- **mehrsprachig**: Deutsch, Englisch, Spanisch, Französisch, Italienisch, Niederländisch, Polnisch, Portugiesisch, Russisch, Türkisch – oben in den Einstellungen wählbar

### Installation über das Plugin-Repository (empfohlen)

1. Jellyfin → **Dashboard → Plugins → Repositories verwalten → +**
2. Name: `#Search`
   URL: `https://raw.githubusercontent.com/djdanby/Jellyfin-Smart-Search/main/manifest.json`
3. Im **Katalog** „Jellyfin Smart Search“ installieren und Jellyfin neu starten.

So zeigt Jellyfin Entwickler und Repository an und bietet neue Versionen automatisch als Update an.

> Hinweis: Das funktioniert nur, solange dieses GitHub-Repository **öffentlich** ist.

### Benutzung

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

### Eigene Tags für Schauspieler, Filmreihen und Titel

In den Einstellungen unter „Eigene Tags“ kannst du Begriffe selbst anlegen:

| Tag | gebunden an | Werte | findet |
|---|---|---|---|
| `buddy` | Schauspieler | `Bud Spencer, Terence Hill` | `#buddy` = alle Filme mit einem der beiden |
| `marvel` | Filmreihe | `Marvel` | alle Filme aus Sammlungen mit „Marvel“ im Namen |
| `terminator` | Titel enthält | `Terminator` | alle Filme mit „Terminator“ im Titel |
| `ballern` | Begriffe | `Action` | `#ballern` = dasselbe wie `#Action` (eigenes Wort für ein vorhandenes Genre oder Tag) |

Neue Filme werden automatisch mitgefunden. Mit `##buddy` geht es genauso für Serien,
und alles lässt sich kombinieren: `#buddy #Western`, `#buddy -#Komödie`.

### Bedeutungssuche mit KI (`?`)

Mit `?` sucht Jellyfin nach **Bedeutung** statt nach genauen Wörtern:

| Eingabe | findet z. B. |
|---|---|
| `?Rache in der Wüste` | Western und Thriller, in denen jemand in der Wüste Rache nimmt |
| `?lustiger Film für Kinder mit Tieren` | Familien- und Animationsfilme mit Tieren |
| `?Zeitreise` | auch Filme, bei denen „Zeitreise“ nur in der Inhaltsangabe steckt |

Nur **ein** `?` ganz vorne. Ausgewertet werden Titel, Genres, Tags und Inhaltsangaben – **lokal** mit
[Ollama](https://ollama.com). Nichts geht ins Internet, es kostet nichts.

**Einrichten** (Tipp: das kleine **?** neben „Bedeutungssuche mit KI“ in den Einstellungen zeigt die passende Anleitung für Windows, Linux oder Docker):

1. Ollama installieren (Windows, Linux, macOS oder Docker) – auf dem Jellyfin-Server oder einem anderen Rechner im Netzwerk. Ollama selbst installiert das Plugin **nicht**.
2. In den Plugin-Einstellungen unter „Bedeutungssuche mit KI“:
   - **Ollama-Adresse**: `http://localhost:11434` (gleicher Rechner) oder z. B. `http://192.168.1.50:11434`
   - KI-Modelle wählen – **keins, eins oder beide**, jedes ist einzeln schaltbar; die `?`-Suche ist an, sobald eins eingeschaltet ist:
     - **Embedding-Modell** (Bedeutungs-Index): empfohlen `bge-m3` (mehrsprachig, ca. 1,2 GB). Vergleicht deine Beschreibung mit den Inhaltsangaben aller Titel.
     - **Sprachmodell** (schreibt die Suche vorher um, optional): empfohlen `qwen2.5:3b` (ca. 1,9 GB, läuft auch ohne Grafikkarte). Löst Umwege auf,
       z. B. `?Film mit dem Darsteller aus King of Queens` → „Film mit Kevin James“. Ohne Embedding-Modell sucht es direkt in Titeln, Genres, Tags,
       Inhaltsangaben und Darstellern – ganz ohne Index. Kostet pro Suche 1–3 Sekunden Rechenzeit.
     - **Anbieter des Sprachmodells** (Auswahlmenü): Ollama (lokal, kostenlos – Standard) oder ein Online-Anbieter: OpenAI, Anthropic (Claude),
       Google Gemini, Mistral, OpenRouter oder ein beliebiger OpenAI-kompatibler Anbieter (eigene Adresse). Online-Anbieter brauchen einen eigenen
       **API-Schlüssel** (nicht das Abo der App) und rechnen pro Suche ab – bei günstigen Modellen Bruchteile eines Cents. **Modelle laden** holt die
       aktuelle Liste des Anbieters, **Verbindung testen** macht eine Probe-Suche und zeigt die Dauer. Bei Online-Anbietern wird jeder `?`-Suchtext
       an den Anbieter geschickt; der Schlüssel bleibt auf dem Server. Ollama wird für das Sprachmodell dann nicht gebraucht.
   - Fehlende Modelle lädt das Plugin automatisch in Ollama herunter.
3. Speichern. Der Index wird automatisch aufgebaut, sobald die KI-Suche eingeschaltet ist (oder über **Index jetzt aufbauen**). Danach wird er jede Nacht aktualisiert
   (Dashboard → Geplante Aufgaben → „Jellyfin Smart Search: Bedeutungs-Index aktualisieren“). Nur geänderte Titel werden neu berechnet.

Läuft Ollama auf einem **anderen Rechner**, muss es dort fürs Netzwerk freigegeben sein:
Umgebungsvariable `OLLAMA_HOST=0.0.0.0` setzen und Ollama neu starten. Beim Umzug genügt es, die Adresse zu ändern;
bei gleichem Modell bleibt der Index gültig, bei anderem Modell wird er einmal neu aufgebaut.

> **Sicherheit:** Ollama hat **keine Anmeldung**. Solange es nur auf `localhost` lauscht, ist das unkritisch.
> Mit `OLLAMA_HOST=0.0.0.0` kann **jeder im Netzwerk** Ollama benutzen (Modelle laden oder löschen, Rechenleistung verbrauchen).
> **Ollama nie ins Internet freigeben** (keine Portweiterleitung auf 11434) – am besten per Firewall nur den Jellyfin-Server zulassen.

### Spezialfilter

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
| `#Sterne<3` `#Sterne>7` | Bewertung (0–10) unter bzw. über dem Wert, auch `<=` `>=` |

**Nur für Admins und Moderatoren** (bei Serien zählen die Folgen):

| Filter | findet |
|---|---|
| `#mkv` `#mp4` `#m2ts` `#ts` `#avi` `#mov` `#wmv` `#webm` `#mpg` `#vob` `#iso` … | Dateiformat |
| `#h264` `#hevc` `#av1` `#vp9` `#mpeg2` `#mpeg4` `#vc1` … | Videoformat |
| `#aac` `#mp3` `#ac3` `#eac3` `#dts` `#dtshd` `#dtsx` `#truehd` `#atmos` `#flac` `#opus` `#pcm` … | Tonformat einer Tonspur |
| `#<720` `#>360` `#>=1080` `#=2160` | Bildhöhe in Pixeln |

Alles lässt sich kombinieren: `#Action #Ungesehen #FSK16 -#Horror`. Auflösung gilt nur für Filme.

### Hilfe für alle Benutzer

- **?-Button** neben dem Suchfeld: Schreibweise, Filter, KI-Suche und alle Genres/Tags der Bibliothek (Filme und Serien getrennt) zum Anklicken.
- **Liste beim Klick ins Suchfeld**: alle Genres/Tags und Filter zum Durchblättern, mit kurzer Erklärung oben.

### Vorschläge beim Tippen

Nach `#` oder `##` erscheint unter der Suchleiste eine Liste passender Begriffe
(Genres und Tags aus deiner Bibliothek, Synonyme, Spezialfilter).
Reihenfolge: zuerst Genres (häufigste oben), dann eigene Tags und Filter, danach die übrigen Tags nach Häufigkeit.
Das (?) oben rechts in der Liste öffnet die Hilfe – auch in der Suchleiste des Ratings-Plugins.
Pfeiltasten zum Auswählen, Enter oder Tab zum Übernehmen, Esc zum Schließen.
In den Einstellungen abschaltbar.

### Raster-Ansicht

Bei #-Suchen stehen die Treffer nicht mehr in einer scrollenden Zeile, sondern als Raster:
10 Cover nebeneinander, dann geht es nach unten weiter, alle Treffer ohne Begrenzung.
Anzahl pro Zeile einstellbar; auf schmalen Bildschirmen automatisch weniger.

### Einstellungen

Dashboard → Plugins → Jellyfin Smart Search:

- **Sprache** (ganz oben): Einstellungen, Hilfe-Button und Vorschläge in der gewählten Sprache
- **Eingebaute Begriffe verwenden**: an/aus
- **Vorschläge beim Tippen**: an/aus
- **Treffer als Raster** und **Cover pro Zeile** (Standard 10)
- **Hilfe-Button (?)**: an/aus
- **Eigene Tags**: Begriff an Schauspieler, Filmreihe, Titel binden – oder mit „Begriffe“ an vorhandene Genres/Tags (eigene Wörter, z. B. `Untote` → Begriffe → `Zombie, Zombies`). Die früheren „Eigenen Begriffe“ aus dem Textfeld werden automatisch in diese Tabelle übernommen.
- **Spezialfilter**, **Eingebaute Begriffe** und **Tag-Übersicht** deiner Bibliothek (anklickbar)
- **Bedeutungssuche mit KI (Ollama)**: Adresse, Embedding-Modell und Sprachmodell (je an/aus), max. Treffer, Verbindung prüfen, Index aufbauen – mit **?**-Einrichtungshilfe

### Eingebaute Begriffe (Synonyme)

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

### Bauen

Einmalig das **.NET 10 SDK** installieren:
- Windows: `winget install Microsoft.DotNet.SDK.10` (oder Installer von dotnet.microsoft.com)
- Ubuntu/Debian: `sudo apt install dotnet-sdk-10.0`

Dann:
- Windows: `build.bat` doppelklicken (Ausgabe steht auch in `build.log`)
- Linux: `sh build.sh`

**Ohne Internet (offline):** Im Ordner `offline-packages/` liegen die Jellyfin-Pakete (Version 12.4.0).
`bash tools/build-offline.sh` baut das Plugin ohne Zugriff auf nuget.org; das Ergebnis liegt in `dist/` (Ordner und ZIP).

Das SDK wird nur zum Bauen gebraucht, nicht auf dem Jellyfin-Server.

### Manuell installieren

1. Das ZIP aus dem Ordner [`releases/`](releases/) in einen Ordner `SmartSearch_<Version>` im Plugin-Ordner von Jellyfin entpacken
   - Windows: `C:\ProgramData\Jellyfin\Server\plugins\` (bzw. `<Datenordner>\plugins\`)
   - Docker: `/config/plugins/` (bzw. `/config/data/plugins/`, je nach Image)
   - Debian/Ubuntu: `/var/lib/jellyfin/plugins/`
2. Jellyfin neu starten
3. Prüfen: Dashboard → Plugins → „Jellyfin Smart Search“ ist aktiv.

Bei manueller Installation zeigt Jellyfin „Entwickler/Repository: Unbekannt“ – das ist normal.

### Neue Version veröffentlichen

1. Version in `meta.json` und `.csproj` erhöhen, `build.bat` bzw. `tools/build-offline.sh` ausführen
2. Ordner-Inhalt (`Jellyfin.Plugin.SmartSearch.dll`, `meta.json`, `logo.png`) als `smartsearch_<version>.zip` in `releases/` legen
3. In `manifest.json` einen neuen Eintrag oben in `versions` ergänzen (Version, Changelog, `targetAbi`, `sourceUrl`, MD5-`checksum`, `timestamp`)

### Jellyfin steuern (Windows, Ordner `tools/`)

Hilfsskripte für Jellyfin als Programm (Tray App) oder Windows-Dienst:

- `Einrichten (einmalig).bat` – legt drei geplante Aufgaben mit Admin-Rechten an (einmal bestätigen)
- `Jellyfin starten.bat` / `Jellyfin stoppen.bat`
- `Jellyfin neu starten.bat` – stoppt Jellyfin, löscht alte `SmartSearch_*`-Ordner (behält die neueste Version) und startet neu

### Hinweis

Gibt es zu einem `#Begriff` keinen Treffer, fällt Jellyfin auf die normale Titelsuche zurück.
Benutzerrechte und Bibliotheksfreigaben werden immer beachtet.

### Änderungen

- **1.9.98.3** (Testversion) – Sprachmodell wählbar: Ollama oder Online-Anbieter (OpenAI, Claude, Gemini, Mistral, OpenRouter, eigener OpenAI-kompatibler) mit API-Schlüssel, Modellliste und Verbindungstest
- **1.9.98.2** (Testversion) – die Vorschlagsliste schließt sich beim Klick ins Freie (auch in der Suchleiste des Ratings-Plugins)
- **1.9.98.1** (Testversion) – klickbares (?) in der Vorschlagsliste öffnet die Hilfe; die Kurzhilfe bleibt nach `#` bzw. `##` sichtbar (auch in der Suchleiste des Ratings-Plugins). Testversionen heißen 1.9.98.x, das endgültige Release wird 2.0.0.0
- **1.9.9.8** – Suchleiste des Ratings-Plugins: Die Vorschlagsliste wird nicht mehr von dessen Ergebnisfenster verdeckt; beim Tippen gleiche Reihenfolge und Beschriftung (Genre/Tag) wie beim Aufklappen
- **1.9.9.7** – Hinweis, dass sich das Plugin noch in der Testphase befindet; Repository umbenannt in `Jellyfin-Smart-Search` (neue Manifest-Adresse)
- **1.9.9.6** – sinnvollere Reihenfolge in der Vorschlagsliste: zuerst Genres (häufigste oben), dann eigene Tags und Filter, danach die übrigen Tags aus den Metadaten nach Häufigkeit statt A–Z
- **1.9.9.5** – funktioniert zusammen mit dem **Ratings-Plugin**: dessen eigene Suchleiste oben bekommt ebenfalls einen Hilfe-Button (?); Hilfe und Beispiel-Tags werden nicht mehr von dessen Ergebnisfenster verdeckt (läuft mit und ohne Ratings)
- **1.9.9.4** – neuer Name: **Jellyfin Smart Search** (früher Hashtag Search), neues Logo; Einstellungen und KI-Index werden automatisch übernommen, alten Ordner `HashtagSearch_…` löschen
- **1.9.9.3** – klarere Beschriftung in den Einstellungen: „Empfohlen für die Bedeutungssuche: bge-m3“ und „Empfohlen für das Umschreiben (optional): qwen2.5:3b“ statt zweimal „Standard“ (alle 10 Sprachen)
- **1.9.9.2** – optionales Sprachmodell (Standard `qwen2.5:3b`) schreibt `?`-Suchen vorher um (`?Film mit dem Darsteller aus King of Queens` → Kevin James); Embedding-Modell und Sprachmodell sind einzeln schaltbar (keins, eins oder beide)
- **1.9.9.1** – nur für Admins/Moderatoren: Suche nach Datei-, Video- und Tonformat und Auflösung (`#mkv`, `#hevc`, `#dts`, `#<720`), Moderatoren in den Einstellungen anhaken; Trefferanzahl neben dem (?)
- **1.9.9** – neuer Filter für die Bewertung: `#Sterne<3`, `#Sterne>7` (auch `#Stars`); KI-Suche (`?`) kennt jetzt auch Darsteller und Regie; steht ein Name im Text (z. B. `?Film mit Kevin James`), kommen dessen Filme zuerst
- **1.9.8** – Begriffe (gebunden an: Begriffe), die kein Genre oder Tag sind, z. B. „Matrix“, werden im Titel gesucht
- **1.9.7** – „Eigene Begriffe“ sind jetzt Teil der Tabelle „Eigene Tags“ (gebunden an: Begriffe), mit Vorschlägen aus deinen Genres und Tags
- **1.9.6** – Tags in der Aufklappliste unter dem Suchfeld lassen sich anklicken (werden in die Suche übernommen), auch ein zweiter dazu
- **1.9.5** – Sicherheitshinweis zu Ollama in der Einrichtungshilfe und README
- **1.9.4** – ? neben „Bedeutungssuche mit KI“: Hilfe zum Einrichten von Ollama für Windows, Linux und Docker
- **1.9.3** – Hilfe (?) erklärt die KI-Suche mit anklickbaren Beispielen
- **1.9.2** – KI-Index wird automatisch aufgebaut, sobald die KI-Suche eingeschaltet ist
- **1.9.1** – Bedeutungssuche mit KI (`?Text`, lokal mit Ollama), Index als geplante Aufgabe, Einstellungsseite neu geordnet
- **1.8.0** – Mehrsprachig: Deutsch, Englisch, Spanisch, Französisch, Italienisch, Niederländisch, Polnisch, Portugiesisch, Russisch, Türkisch
- **1.7.3** – erste veröffentlichte Version: #/##-Suche, Filter, eigene Tags, Vorschläge, Hilfe-Button, Raster-Ansicht

---

**Author / Autor:** RostigerSpieler
