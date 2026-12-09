using System;
using System.Globalization;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data;
using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.HashtagSearch.Semantic;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Configuration;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.HashtagSearch;

/// <summary>
/// Such-Provider für Jellyfin 12.4+.
/// Greift nur, wenn der Suchbegriff mit '#' (Filme) oder '##' (Serien) beginnt.
/// "#Action #Komödie" = beides, "#Action|#Thriller" = eins davon, "-#Horror" = ohne,
/// dazu Spezialfilter (#FSK12, #4K, #Ungesehen, #Favorit, #Neu) und Jahre (#Action 1990-1999, #90er).
/// Ohne '#' bleibt alles bei der normalen Jellyfin-Suche.
/// </summary>
public class HashtagSearchProvider : IExternalSearchProvider
{
    /// <summary>
    /// Synonym-Gruppen: alle Begriffe einer Zeile gelten als gleich.
    /// Grundlage: offizielle TMDB-Genres (Filme + Serien, deutsch + englisch) plus gängige IMDb-Genres
    /// und übliche Kurzformen.
    /// </summary>
    private readonly ILibraryManager _libraryManager;
    private readonly IUserManager _userManager;
    private readonly IMediaSourceManager _mediaSourceManager;
    private readonly ILogger<HashtagSearchProvider> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="HashtagSearchProvider"/> class.
    /// </summary>
    /// <param name="libraryManager">Library manager.</param>
    /// <param name="userManager">User manager.</param>
    /// <param name="mediaSourceManager">Media source manager (Video- und Tonspuren).</param>
    /// <param name="logger">Logger.</param>
    public HashtagSearchProvider(
        ILibraryManager libraryManager,
        IUserManager userManager,
        IMediaSourceManager mediaSourceManager,
        ILogger<HashtagSearchProvider> logger)
    {
        _libraryManager = libraryManager;
        _userManager = userManager;
        _mediaSourceManager = mediaSourceManager;
        _logger = logger;
    }

    /// <summary>
    /// Darf der Benutzer die Format- und Auflösungssuche benutzen? (Administratoren und eingetragene Moderatoren.)
    /// </summary>
    /// <param name="user">Der Benutzer.</param>
    /// <returns>True, wenn ja.</returns>
    internal static bool IsPrivileged(User? user)
    {
        if (user is null)
        {
            return false;
        }

        if (user.HasPermission(PermissionKind.IsAdministrator))
        {
            return true;
        }

        var ids = TermCatalog.SafeConfig()?.ModeratorUserIds ?? string.Empty;
        return ids.Split([',', ';', ' ', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Any(x => Guid.TryParse(x, out var g) && g == user.Id);
    }

    /// <inheritdoc />
    public string Name => "Hashtag Search";

    /// <inheritdoc />
    public MetadataPluginType Type => MetadataPluginType.SearchProvider;

    /// <inheritdoc />
    public int Priority => 0;

    /// <inheritdoc />
    public bool CanSearch(SearchProviderQuery query)
        => Plugin.IsActiveCopy && (HashtagQuery.Parse(query.SearchTerm) is not null || SemanticText(query.SearchTerm) is not null);

    /// <inheritdoc />
    Task<IReadOnlyList<SearchResult>> ISearchProvider.SearchAsync(SearchProviderQuery query, CancellationToken cancellationToken)
        => SafeSearchAsync(query, cancellationToken);

    /// <inheritdoc />
    public async IAsyncEnumerable<SearchResult> SearchAsync(
        SearchProviderQuery query,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        foreach (var result in await SafeSearchAsync(query, cancellationToken).ConfigureAwait(false))
        {
            yield return result;
        }
    }

    /// <summary>
    /// "?düsterer Film über Zeitreisen" → "düsterer Film über Zeitreisen", wenn die ?-Suche an ist
    /// (Embedding-Modell und/oder Sprachmodell); sonst null.
    /// </summary>
    private static string? SemanticText(string? searchTerm)
    {
        var config = TermCatalog.SafeConfig();
        if (config is null || !(config.EnableSemantic || config.EnableQueryRewrite) || string.IsNullOrWhiteSpace(searchTerm))
        {
            return null;
        }

        var t = searchTerm.Trim();
        if (!t.StartsWith('?'))
        {
            return null;
        }

        t = t.TrimStart('?').Trim();
        return t.Length >= 3 ? t : null;
    }

    private async Task<IReadOnlyList<SearchResult>> SafeSearchAsync(SearchProviderQuery query, CancellationToken cancellationToken)
    {
        var text = SemanticText(query.SearchTerm);
        if (text is null)
        {
            return SafeSearch(query, cancellationToken);
        }

        try
        {
            return await SemanticSearchAsync(query, text, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Bedeutungssuche fehlgeschlagen für \"{Query}\" (läuft Ollama?)", query.SearchTerm);
            return [];
        }
    }

    /// <summary>
    /// ?-Suche. Je nach Einstellung mit Embedding-Modell (Vergleich mit dem Index), mit Sprachmodell
    /// (löst Umwege wie „Darsteller aus King of Queens“ auf) oder mit beidem.
    /// </summary>
    private async Task<IReadOnlyList<SearchResult>> SemanticSearchAsync(SearchProviderQuery query, string text, CancellationToken cancellationToken)
    {
        var config = TermCatalog.SafeConfig()!;
        var kinds = new List<BaseItemKind> { BaseItemKind.Movie, BaseItemKind.Series };
        if (query.IncludeItemTypes is { } include && include.Any())
        {
            kinds = kinds.Where(include.Contains).ToList();
        }

        if (query.ExcludeItemTypes is { } exclude)
        {
            kinds = kinds.Where(k => !exclude.Contains(k)).ToList();
        }

        if (kinds.Count == 0)
        {
            return [];
        }

        var useEmbedding = config.EnableSemantic && SemanticIndex.Data.Entries.Count > 0;
        if (!useEmbedding && !config.EnableQueryRewrite)
        {
            return [];
        }

        User? user = query.UserId.HasValue && query.UserId.Value != Guid.Empty
            ? _userManager.GetUserById(query.UserId.Value)
            : null;

        // Nur Titel, die der Benutzer sehen darf (und im gewählten Bereich liegen).
        var allowed = _libraryManager.GetItemIds(new InternalItemsQuery(user)
        {
            IncludeItemTypes = kinds.ToArray(),
            ParentId = query.ParentId ?? Guid.Empty,
            Recursive = true,
        });
        if (allowed.Count == 0)
        {
            return [];
        }

        // Optional: Sprachmodell löst Umwege auf ("Darsteller aus King of Queens" → "Kevin James").
        var rewritten = await RewriteAsync(config, text, cancellationToken).ConfigureAwait(false);

        var max = Math.Clamp(config.SemanticMaxResults, 1, 200);
        if (query.Limit is > 0)
        {
            max = Math.Min(max, query.Limit.Value);
        }

        // Steht ein Name aus der Bibliothek im Text ("?Film mit Kevin James"), kommen dessen Titel zuerst.
        var personHits = FindPersonItems(text, user, kinds, query.ParentId, allowed);
        if (rewritten is not null)
        {
            personHits.UnionWith(FindPersonItems(rewritten, user, kinds, query.ParentId, allowed));
        }

        List<(Guid Id, float Score)> scored;
        float cutoff;
        if (useEmbedding)
        {
            var searchText = rewritten is null ? text : rewritten + ". " + text;
            var model = string.IsNullOrWhiteSpace(config.OllamaModel) ? "bge-m3" : config.OllamaModel.Trim();
            var vector = await SemanticIndex.QueryVectorAsync(config.OllamaUrl, model, searchText, cancellationToken).ConfigureAwait(false);
            var index = SemanticIndex.Data;
            scored = new List<(Guid Id, float Score)>();
            foreach (var id in allowed)
            {
                if (index.Entries.TryGetValue(id, out var entry))
                {
                    scored.Add((id, SemanticIndex.Similarity(vector, entry.Vector)));
                }
            }

            // Deutlich schlechtere Treffer als der beste fallen weg.
            cutoff = scored.Count > 0 ? scored.Max(s => s.Score) - 0.15f : 0;
        }
        else
        {
            // Nur Sprachmodell: mit den (umgeschriebenen) Wörtern in Titeln, Genres, Tags und Inhaltsangaben suchen.
            scored = KeywordScores(rewritten ?? text, text, allowed);
            cutoff = 0.0001f;
        }

        var ordered = scored
            .Where(s => personHits.Contains(s.Id))
            .OrderByDescending(s => s.Score)
            .Concat(personHits.Where(id => !scored.Any(s => s.Id == id)).Select(id => (Id: id, Score: 0f)))
            .Concat(scored
                .Where(s => !personHits.Contains(s.Id) && s.Score >= cutoff)
                .OrderByDescending(s => s.Score));

        var results = ordered
            .Take(Math.Max(max, personHits.Count))
            .Select((s, i) => new SearchResult(s.Id, 100f - (i * 0.001f)))
            .ToList();

        _logger.LogDebug(
            "?-Suche \"{Query}\" ({Mode}): {Count} Treffer",
            text,
            useEmbedding ? (rewritten is null ? "Embedding" : "Embedding + Sprachmodell") : "Sprachmodell",
            results.Count);
        return results;
    }

    /// <summary>Häufige Füllwörter, die bei der Wortsuche (nur Sprachmodell) nichts aussagen.</summary>
    private static readonly HashSet<string> StopWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "film", "filme", "movie", "movies", "serie", "serien", "series", "show", "mit", "with", "und", "and", "oder", "or",
        "der", "die", "das", "den", "dem", "des", "ein", "eine", "einen", "einem", "einer", "the", "a", "an", "of", "from",
        "von", "vom", "aus", "in", "im", "auf", "über", "about", "für", "for", "wo", "where", "wie", "ich", "suche", "zeig",
        "mir", "gibt", "es", "is", "are", "ist", "sind", "spielt", "plays", "played", "zu", "zum", "zur", "to", "by", "um",
    };

    /// <summary>
    /// Wortsuche ohne Index: zählt, wie gut die Wörter zu Titel (stark), Genres/Tags (mittel) und Inhaltsangabe (schwach) passen.
    /// </summary>
    private List<(Guid Id, float Score)> KeywordScores(string searchText, string original, IReadOnlyCollection<Guid> allowed)
    {
        static string Norm(string? x) => (x ?? string.Empty).ToLowerInvariant();
        var words = (searchText + " " + original)
            .Split([' ', ',', '.', ';', ':', '!', '?', '"', '\'', '(', ')', '/', '-'], StringSplitOptions.RemoveEmptyEntries)
            .Select(w => w.ToLowerInvariant())
            .Where(w => w.Length >= 3 && !StopWords.Contains(w))
            .Distinct()
            .ToList();
        var result = new List<(Guid Id, float Score)>();
        if (words.Count == 0)
        {
            return result;
        }

        foreach (var id in allowed)
        {
            var item = _libraryManager.GetItemById(id);
            if (item is null)
            {
                continue;
            }

            var name = Norm(item.Name) + " " + Norm(item.OriginalTitle);
            var meta = Norm(string.Join(' ', item.Genres ?? [])) + " " + Norm(string.Join(' ', item.Tags ?? []));
            var overview = Norm(item.Overview) + " " + Norm(item.Tagline);
            float score = 0;
            foreach (var w in words)
            {
                if (name.Contains(w, StringComparison.Ordinal))
                {
                    score += 3;
                }

                if (meta.Contains(w, StringComparison.Ordinal))
                {
                    score += 2;
                }

                if (overview.Contains(w, StringComparison.Ordinal))
                {
                    score += 1;
                }
            }

            if (score > 0)
            {
                result.Add((id, score));
            }
        }

        return result;
    }

    /// <summary>
    /// Lässt die Anfrage vom Sprachmodell umschreiben. Liefert null, wenn ausgeschaltet, unverändert oder fehlgeschlagen –
    /// dann wird ganz normal mit dem Originaltext gesucht.
    /// </summary>
    private async Task<string?> RewriteAsync(Configuration.PluginConfiguration config, string text, CancellationToken cancellationToken)
    {
        if (!config.EnableQueryRewrite)
        {
            return null;
        }

        try
        {
            var model = QueryRewriter.ModelOrDefault(config.OllamaChatModel);
            var result = await QueryRewriter.RewriteAsync(config.OllamaUrl, model, text, cancellationToken).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(result) || string.Equals(result.Trim(), text.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            _logger.LogDebug("Bedeutungssuche: \"{Query}\" umgeschrieben zu \"{Rewritten}\"", text, result);
            return result;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Umschreiben der Suche \"{Query}\" fehlgeschlagen, suche mit dem Originaltext", text);
            return null;
        }
    }

    /// <summary>
    /// Sucht Personennamen (2–3 Wörter am Stück) im Text und liefert deren Filme/Serien.
    /// </summary>
    private HashSet<Guid> FindPersonItems(string text, User? user, List<BaseItemKind> kinds, Guid? parentId, IReadOnlyCollection<Guid> allowed)
    {
        var result = new HashSet<Guid>();
        try
        {
            var words = text
                .Split([' ', ',', '.', ';', ':', '!', '?', '"', '\'', '(', ')', '/'], StringSplitOptions.RemoveEmptyEntries)
                .ToArray();
            var allowedSet = allowed.ToHashSet();
            var tried = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var n = 3; n >= 2; n--)
            {
                for (var i = 0; i + n <= words.Length; i++)
                {
                    var candidate = string.Join(' ', words.Skip(i).Take(n));
                    if (candidate.Length < 5 || !tried.Add(candidate))
                    {
                        continue;
                    }

                    var person = _libraryManager.GetPerson(candidate)
                        ?? _libraryManager.GetPerson(CultureInfo.CurrentCulture.TextInfo.ToTitleCase(candidate.ToLowerInvariant()));
                    if (person is null)
                    {
                        continue;
                    }

                    var ids = _libraryManager.GetItemIds(new InternalItemsQuery(user)
                    {
                        IncludeItemTypes = kinds.ToArray(),
                        ParentId = parentId ?? Guid.Empty,
                        Recursive = true,
                        PersonIds = [person.Id],
                    });
                    result.UnionWith(ids.Where(allowedSet.Contains));
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Personensuche in \"{Text}\" fehlgeschlagen", text);
        }

        return result;
    }

    private static IEnumerable<string> ItemValues(BaseItem item)
    {
        var genres = item.Genres ?? [];
        var tags = item.Tags ?? [];
        return genres.Concat(tags).Where(v => !string.IsNullOrWhiteSpace(v));
    }

    /// <summary>
    /// Passt eine Altersfreigabe wie "DE-12", "FSK 12" oder "12" zu #FSK12?
    /// Ausländische Freigaben (z. B. "US-PG-13") zählen nicht.
    /// </summary>
    private static bool MatchesFsk(string? rating, int age)
    {
        if (string.IsNullOrWhiteSpace(rating))
        {
            return false;
        }

        var norm = TermCatalog.Normalize(rating);
        var digits = new string(norm.Where(char.IsDigit).ToArray());
        var letters = new string(norm.Where(char.IsLetter).ToArray());
        if (digits.Length == 0 || !int.TryParse(digits, out var value) || value != age)
        {
            return false;
        }

        return letters.Length == 0 || letters is "de" or "fsk" or "defsk" or "fskde" or "ab" or "usk";
    }

    private static bool MatchesRating(float rating, string op, double value)
    {
        return op switch
        {
            "<" => rating < value,
            "<=" or "=<" => rating <= value,
            ">" => rating > value,
            ">=" or "=>" => rating >= value,
            _ => Math.Abs(rating - value) < 0.05 || (value == Math.Floor(value) && rating >= value && rating < value + 1),
        };
    }

    private static bool MatchesResolution(BaseItem item, TermKind kind)
    {
        var w = item.Width;
        var h = item.Height;
        if (w <= 0 && h <= 0)
        {
            return false;
        }

        return kind switch
        {
            TermKind.Uhd => w >= 3200 || h >= 2000,
            TermKind.FullHd => (w >= 1800 && w < 3200) || (h >= 1000 && h < 2000),
            TermKind.Hd => (w >= 1200 && w < 3200) || (h >= 700 && h < 2000),
            TermKind.Sd => w is > 0 and < 1200 && h < 700,
            _ => false,
        };
    }

    private IReadOnlyList<SearchResult> SafeSearch(SearchProviderQuery query, CancellationToken cancellationToken)
    {
        try
        {
            return Search(query, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Ein Fehler in der #-Suche darf die normale Jellyfin-Suche nie lahmlegen.
            _logger.LogError(ex, "Hashtag-Suche fehlgeschlagen für \"{Query}\"", query.SearchTerm);
            return [];
        }
    }

    private IReadOnlyList<SearchResult> Search(SearchProviderQuery query, CancellationToken cancellationToken)
    {
        var parsed = HashtagQuery.Parse(query.SearchTerm);
        if (parsed is null)
        {
            return [];
        }

        var kind = parsed.Series ? BaseItemKind.Series : BaseItemKind.Movie;

        // Jellyfin fragt die Suche pro Bereich (Filme, Serien, ...) einzeln ab.
        // "#" liefert nur Filme, "##" nur Serien – alle anderen Bereiche bleiben leer.
        if (query.IncludeItemTypes is { } include && include.Any() && !include.Contains(kind))
        {
            return [];
        }

        if (query.ExcludeItemTypes is { } exclude && exclude.Contains(kind))
        {
            return [];
        }

        User? user = query.UserId.HasValue && query.UserId.Value != Guid.Empty
            ? _userManager.GetUserById(query.UserId.Value)
            : null;

        var aliasLookup = TermCatalog.BuildAliasLookup(TermCatalog.ActiveGroups());
        var customLookup = TermCatalog.BuildAliasLookup(TermCatalog.ParseCustomTerms(TermCatalog.SafeConfig()?.CustomTerms));
        var links = TermCatalog.ActiveLinks();

        var items = _libraryManager.GetItemList(BuildQuery(query, user, kind));
        var keysById = new Dictionary<Guid, HashSet<string>>();
        foreach (var item in items)
        {
            keysById[item.Id] = ItemValues(item)
                .SelectMany(TermCatalog.ValueKeys)
                .Where(k => k.Length > 0)
                .ToHashSet(StringComparer.Ordinal);
        }

        // Gesehen/Favorit kommen aus den Benutzerdaten: einmal pro Suche nachschlagen, wenn gebraucht.
        HashSet<Guid>? played = null;
        HashSet<Guid>? favorites = null;
        HashSet<Guid> Played() => played ??= LookupIds(query, user, kind, isPlayed: true);
        HashSet<Guid> Favorites() => favorites ??= LookupIds(query, user, kind, isFavorite: true);

        var newSince = DateTime.UtcNow.AddDays(-30);
        var privileged = IsPrivileged(user);

        // Format/Auflösung: bei Serien zählen die Folgen. Erst bei Bedarf laden.
        List<BaseItem>? episodes = null;
        List<BaseItem> Episodes() => episodes ??= kind == BaseItemKind.Series
            ? _libraryManager.GetItemList(new InternalItemsQuery(user)
            {
                IncludeItemTypes = [BaseItemKind.Episode],
                ParentId = query.ParentId ?? Guid.Empty,
                Recursive = true,
            }).ToList()
            : [];
        var streamCache = new Dictionary<Guid, IReadOnlyList<MediaBrowser.Model.Entities.MediaStream>>();
        IReadOnlyList<MediaBrowser.Model.Entities.MediaStream> Streams(BaseItem i)
        {
            if (!streamCache.TryGetValue(i.Id, out var list))
            {
                try
                {
                    list = _mediaSourceManager.GetMediaStreams(i.Id);
                }
                catch (Exception)
                {
                    list = [];
                }

                streamCache[i.Id] = list;
            }

            return list;
        }

        HashSet<Guid> MatchMedia(Func<BaseItem, bool> test)
        {
            if (kind != BaseItemKind.Series)
            {
                return items.Where(test).Select(i => i.Id).ToHashSet();
            }

            var seriesIds = items.Select(i => i.Id).ToHashSet();
            return Episodes()
                .Where(e => e is MediaBrowser.Controller.Entities.TV.Episode ep && seriesIds.Contains(ep.SeriesId) && test(e))
                .Select(e => ((MediaBrowser.Controller.Entities.TV.Episode)e).SeriesId)
                .ToHashSet();
        }

        // Alle Genre/Tag-Schlüssel der Bibliothek (für eigene Begriffe, die kein Genre/Tag sind).
        HashSet<string>? allKeys = null;
        HashSet<string> AllKeys() => allKeys ??= keysById.Values.SelectMany(k => k).ToHashSet(StringComparer.Ordinal);

        // Eigene Begriffe, die es nicht als Genre/Tag gibt (z. B. "Matrix"), im Titel suchen.
        HashSet<Guid> MatchCustomTitles(string termText)
        {
            var result = new HashSet<Guid>();
            var self = TermCatalog.Normalize(termText);
            var words = TermCatalog.Expand(termText, customLookup);
            words.Remove(self);
            foreach (var word in words.Where(w => w.Length >= 2 && !AllKeys().Contains(w)))
            {
                result.UnionWith(items
                    .Where(i => TermCatalog.Normalize(i.Name ?? string.Empty).Contains(word, StringComparison.Ordinal)
                        || TermCatalog.Normalize(i.OriginalTitle ?? string.Empty).Contains(word, StringComparison.Ordinal))
                    .Select(i => i.Id));
            }

            return result;
        }

        HashSet<Guid> MatchTerm(Term term)
        {
            switch (term.Kind)
            {
                case TermKind.Format when privileged && MediaFormats.Find(term.Text) is { } format:
                    return MatchMedia(i => MediaFormats.Matches(i, Streams(i), format));
                case TermKind.Height:
                    return privileged
                        ? MatchMedia(i => i.Height > 0 && MatchesRating(i.Height, term.Op, term.Value))
                        : [];
                case TermKind.Format:
                case TermKind.Tag:
                {
                    var wanted = TermCatalog.Expand(term.Text, aliasLookup);
                    var exact = items.Where(i => keysById[i.Id].Overlaps(wanted)).Select(i => i.Id).ToHashSet();

                    // Eigene Tags (Schauspieler, Filmreihe, Titel) mit gleichem Namen dazunehmen.
                    foreach (var link in links.Where(l => wanted.Contains(TermCatalog.Normalize(l.Name))))
                    {
                        exact.UnionWith(MatchLink(link, items, query, user, kind));
                    }

                    exact.UnionWith(MatchCustomTitles(term.Text));

                    if (exact.Count > 0)
                    {
                        return exact;
                    }

                    // Nichts exakt gefunden? Dann Wortanfang zulassen: "#komö" → "Komödie".
                    var prefix = TermCatalog.Normalize(term.Text);
                    return prefix.Length < 3
                        ? []
                        : items.Where(i => keysById[i.Id].Any(k => k.StartsWith(prefix, StringComparison.Ordinal))).Select(i => i.Id).ToHashSet();
                }

                case TermKind.Fsk:
                    return items.Where(i => MatchesFsk(i.OfficialRating, term.Number)).Select(i => i.Id).ToHashSet();
                case TermKind.Uhd:
                case TermKind.FullHd:
                case TermKind.Hd:
                case TermKind.Sd:
                    return items.Where(i => MatchesResolution(i, term.Kind)).Select(i => i.Id).ToHashSet();
                case TermKind.Played:
                    return Played();
                case TermKind.Unplayed:
                    return items.Where(i => !Played().Contains(i.Id)).Select(i => i.Id).ToHashSet();
                case TermKind.Favorite:
                    return Favorites();
                case TermKind.New:
                    return items.Where(i => i.DateCreated >= newSince).Select(i => i.Id).ToHashSet();
                case TermKind.Rating:
                    return items
                        // Ohne Bewertung (fehlt oder 0) zählt nie mit.
                        .Where(i => i.CommunityRating is { } r && r > 0 && MatchesRating(r, term.Op, term.Value))
                        .Select(i => i.Id)
                        .ToHashSet();
                case TermKind.Years:
                    return items
                        .Where(i => i.ProductionYear is { } y && y >= term.FromYear && y <= term.ToYear)
                        .Select(i => i.Id)
                        .ToHashSet();
                default:
                    return [];
            }
        }

        HashSet<Guid>? included = null;
        var excluded = new HashSet<Guid>();
        foreach (var group in parsed.Groups)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var groupIds = new HashSet<Guid>();
            foreach (var term in group.Alternatives)
            {
                groupIds.UnionWith(MatchTerm(term));
            }

            if (group.Negate)
            {
                excluded.UnionWith(groupIds);
            }
            else if (included is null)
            {
                included = groupIds;
            }
            else
            {
                included.IntersectWith(groupIds);
            }
        }

        // Nur Ausschlüsse ("-#Horror")? Dann alles außer diesen.
        var results = items
            .Where(i => (included is null || included.Contains(i.Id)) && !excluded.Contains(i.Id))
            .ToList();

        // Kein eigenes Limit: alle Treffer liefern (außer Jellyfin fragt ausdrücklich weniger an).
        var limit = query.Limit is > 0 ? query.Limit.Value : int.MaxValue;

        _logger.LogDebug(
            "Hashtag-Suche ({Kind}) \"{Query}\": {Count} Treffer",
            kind,
            query.SearchTerm,
            results.Count);

        // Absteigende Scores, damit Jellyfin die alphabetische Reihenfolge beibehält.
        return results
            .Take(limit)
            .Select((item, index) => new SearchResult(item.Id, 100f - (index * 0.001f)))
            .ToList();
    }

    /// <summary>
    /// Welche der gefundenen Titel passen zu einem eigenen Tag?
    /// </summary>
    private HashSet<Guid> MatchLink(CustomLink link, IReadOnlyCollection<BaseItem> items, SearchProviderQuery query, User? user, BaseItemKind kind)
    {
        var allowed = items.Select(i => i.Id).ToHashSet();
        var result = new HashSet<Guid>();
        try
        {
            switch (link.Kind)
            {
                case CustomLinkKind.Person:
                    foreach (var name in link.Values)
                    {
                        var person = _libraryManager.GetPerson(name);
                        if (person is null)
                        {
                            continue;
                        }

                        var q = BuildQuery(query, user, kind);
                        q.PersonIds = [person.Id];
                        result.UnionWith(_libraryManager.GetItemIds(q).Where(allowed.Contains));
                    }

                    break;

                case CustomLinkKind.Collection:
                {
                    var wantedNames = link.Values.Select(TermCatalog.Normalize).Where(v => v.Length > 0).ToList();
                    var boxSets = _libraryManager.GetItemList(new InternalItemsQuery(user)
                    {
                        IncludeItemTypes = [BaseItemKind.BoxSet],
                        Recursive = true,
                    });
                    foreach (var box in boxSets)
                    {
                        var boxName = TermCatalog.Normalize(box.Name);
                        if (!wantedNames.Any(w => boxName.Contains(w, StringComparison.Ordinal)))
                        {
                            continue;
                        }

                        if (box is Folder folder)
                        {
                            result.UnionWith(folder.GetLinkedChildren().Select(c => c.Id).Where(allowed.Contains));
                        }
                    }

                    break;
                }

                case CustomLinkKind.Title:
                {
                    var parts = link.Values.Select(TermCatalog.Normalize).Where(v => v.Length > 0).ToList();
                    result.UnionWith(items
                        .Where(i => parts.Any(p => TermCatalog.Normalize(i.Name).Contains(p, StringComparison.Ordinal)))
                        .Select(i => i.Id));
                    break;
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Eigener Tag \"{Name}\" konnte nicht ausgewertet werden", link.Name);
        }

        return result;
    }

    private HashSet<Guid> LookupIds(SearchProviderQuery query, User? user, BaseItemKind kind, bool? isPlayed = null, bool? isFavorite = null)
    {
        if (user is null)
        {
            return [];
        }

        var q = BuildQuery(query, user, kind);
        q.IsPlayed = isPlayed;
        q.IsFavorite = isFavorite;
        return _libraryManager.GetItemIds(q).ToHashSet();
    }

    private static InternalItemsQuery BuildQuery(SearchProviderQuery query, User? user, BaseItemKind kind)
        => new(user)
        {
            IncludeItemTypes = [kind],
            ParentId = query.ParentId ?? Guid.Empty,
            Recursive = true,
            OrderBy = [(ItemSortBy.SortName, SortOrder.Ascending)],
        };
}
