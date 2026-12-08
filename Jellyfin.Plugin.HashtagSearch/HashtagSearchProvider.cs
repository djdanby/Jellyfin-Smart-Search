using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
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
    private readonly ILogger<HashtagSearchProvider> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="HashtagSearchProvider"/> class.
    /// </summary>
    /// <param name="libraryManager">Library manager.</param>
    /// <param name="userManager">User manager.</param>
    /// <param name="logger">Logger.</param>
    public HashtagSearchProvider(
        ILibraryManager libraryManager,
        IUserManager userManager,
        ILogger<HashtagSearchProvider> logger)
    {
        _libraryManager = libraryManager;
        _userManager = userManager;
        _logger = logger;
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
    /// "?düsterer Film über Zeitreisen" → "düsterer Film über Zeitreisen", wenn die Bedeutungssuche an ist; sonst null.
    /// </summary>
    private static string? SemanticText(string? searchTerm)
    {
        var config = TermCatalog.SafeConfig();
        if (config is null || !config.EnableSemantic || string.IsNullOrWhiteSpace(searchTerm))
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
    /// Bedeutungssuche: Anfrage mit Ollama in einen Vektor umwandeln und mit dem Index vergleichen.
    /// Liefert Filme und Serien, sortiert nach Ähnlichkeit.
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

        var index = SemanticIndex.Data;
        if (kinds.Count == 0 || index.Entries.Count == 0)
        {
            return [];
        }

        var model = string.IsNullOrWhiteSpace(config.OllamaModel) ? "bge-m3" : config.OllamaModel.Trim();
        var vector = await SemanticIndex.QueryVectorAsync(config.OllamaUrl, model, text, cancellationToken).ConfigureAwait(false);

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

        var scored = new List<(Guid Id, float Score)>();
        foreach (var id in allowed)
        {
            if (index.Entries.TryGetValue(id, out var entry))
            {
                scored.Add((id, SemanticIndex.Similarity(vector, entry.Vector)));
            }
        }

        if (scored.Count == 0)
        {
            return [];
        }

        // Die besten Treffer; deutlich schlechtere als der beste fallen weg.
        var max = Math.Clamp(config.SemanticMaxResults, 1, 200);
        if (query.Limit is > 0)
        {
            max = Math.Min(max, query.Limit.Value);
        }

        var best = scored.Max(s => s.Score);
        var results = scored
            .Where(s => s.Score >= best - 0.15f)
            .OrderByDescending(s => s.Score)
            .Take(max)
            .Select((s, i) => new SearchResult(s.Id, 100f - (i * 0.001f)))
            .ToList();

        _logger.LogDebug("Bedeutungssuche \"{Query}\": {Count} Treffer (beste Ähnlichkeit {Best:0.000})", text, results.Count, best);
        return results;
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

        HashSet<Guid> MatchTerm(Term term)
        {
            switch (term.Kind)
            {
                case TermKind.Tag:
                {
                    var wanted = TermCatalog.Expand(term.Text, aliasLookup);
                    var exact = items.Where(i => keysById[i.Id].Overlaps(wanted)).Select(i => i.Id).ToHashSet();

                    // Eigene Tags (Schauspieler, Filmreihe, Titel) mit gleichem Namen dazunehmen.
                    foreach (var link in links.Where(l => wanted.Contains(TermCatalog.Normalize(l.Name))))
                    {
                        exact.UnionWith(MatchLink(link, items, query, user, kind));
                    }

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
