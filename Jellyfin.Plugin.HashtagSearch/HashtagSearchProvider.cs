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
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Configuration;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.HashtagSearch;

/// <summary>
/// Such-Provider für Jellyfin 12.4+.
/// Greift nur, wenn der Suchbegriff mit '#' beginnt. Dann werden Genres UND Tags durchsucht.
/// Mehrere Begriffe werden UND-verknüpft: "#Krieg #Drama" liefert nur Titel, die beides haben.
/// Deutsch und Englisch gehen beide (#comedy = #Komödie), Groß-/Kleinschreibung und Umlaute sind egal.
/// Ohne '#' bleibt alles bei der normalen Jellyfin-Suche.
/// </summary>
public class HashtagSearchProvider : IExternalSearchProvider
{
    private const int DefaultLimit = 100;

    /// <summary>
    /// Synonym-Gruppen: alle Begriffe einer Zeile gelten als gleich.
    /// Grundlage: offizielle TMDB-Genres (Filme + Serien, deutsch + englisch) plus gängige IMDb-Genres
    /// und übliche Kurzformen.
    /// </summary>
    private static readonly string[][] AliasGroups =
    [
        ["Action"],
        ["Abenteuer", "Adventure"],
        ["Animation", "Animiert", "Zeichentrick", "Trickfilm", "Anime"],
        ["Komödie", "Komodie", "Comedy", "Lustig"],
        ["Krimi", "Crime", "Verbrechen"],
        ["Dokumentarfilm", "Documentary", "Doku", "Dokumentation", "Dokumentarisch"],
        ["Drama"],
        ["Familie", "Family", "Familienfilm"],
        ["Fantasy", "Fantasie"],
        ["Historie", "History", "Geschichte", "Historisch", "Historienfilm"],
        ["Horror", "Grusel"],
        ["Musik", "Music"],
        ["Musical"],
        ["Mystery"],
        ["Liebesfilm", "Romance", "Romantik", "Romantisch", "Liebe"],
        ["Science Fiction", "Sci-Fi", "SciFi", "SF", "Science-Fiction"],
        ["TV-Film", "TV Movie", "Fernsehfilm"],
        ["Thriller"],
        ["Kriegsfilm", "War", "Krieg"],
        ["Western"],
        ["Kids", "Kinder", "Kinderfilm"],
        ["News", "Nachrichten"],
        ["Reality", "Reality-TV"],
        ["Soap", "Seifenoper"],
        ["Talk", "Talkshow"],
        ["Politik", "Politics"],
        ["Biografie", "Biographie", "Biography", "Biopic"],
        ["Sport"],
        ["Film-Noir", "Noir"],
        ["Kurzfilm", "Short"],
        ["Game-Show", "Spielshow", "Quizshow"],
        ["Superheld", "Superhelden", "Superhero"],
    ];

    private static readonly Dictionary<string, HashSet<string>> AliasLookup = BuildAliasLookup();

    private static readonly char[] PartSeparators = ['&', '/', ',', '+', ';', '|'];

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
        => ParseTags(query.SearchTerm).Count > 0;

    /// <inheritdoc />
    Task<IReadOnlyList<SearchResult>> ISearchProvider.SearchAsync(SearchProviderQuery query, CancellationToken cancellationToken)
        => Task.FromResult(Search(query, cancellationToken));

    /// <inheritdoc />
    public async IAsyncEnumerable<SearchResult> SearchAsync(
        SearchProviderQuery query,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await Task.Yield();
        foreach (var result in Search(query, cancellationToken))
        {
            yield return result;
        }
    }

    /// <summary>
    /// Zerlegt "#Krieg #Science Fiction" in ["Krieg", "Science Fiction"].
    /// Liefert eine leere Liste, wenn der Begriff nicht mit '#' beginnt.
    /// </summary>
    /// <param name="searchTerm">Der Suchbegriff.</param>
    /// <returns>Die Begriffe.</returns>
    internal static IReadOnlyList<string> ParseTags(string? searchTerm)
    {
        var term = searchTerm?.Trim();
        if (string.IsNullOrEmpty(term) || term[0] != '#')
        {
            return [];
        }

        return term
            .Split('#', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// Vereinheitlicht einen Begriff: klein, Umlaute ausgeschrieben, nur Buchstaben und Ziffern.
    /// "Sci-Fi" → "scifi", "Komödie" → "komoedie".
    /// </summary>
    /// <param name="value">Der Begriff.</param>
    /// <returns>Der vereinheitlichte Begriff.</returns>
    internal static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var sb = new StringBuilder(value.Length + 4);
        foreach (var c in value.ToLowerInvariant())
        {
            switch (c)
            {
                case 'ä': sb.Append("ae"); break;
                case 'ö': sb.Append("oe"); break;
                case 'ü': sb.Append("ue"); break;
                case 'ß': sb.Append("ss"); break;
                default:
                    if (char.IsLetterOrDigit(c))
                    {
                        sb.Append(c);
                    }

                    break;
            }
        }

        return sb.ToString();
    }

    private static Dictionary<string, HashSet<string>> BuildAliasLookup()
    {
        var lookup = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var group in AliasGroups)
        {
            var set = group.Select(Normalize).Where(s => s.Length > 0).ToHashSet(StringComparer.Ordinal);
            foreach (var key in set)
            {
                if (lookup.TryGetValue(key, out var existing))
                {
                    existing.UnionWith(set);
                }
                else
                {
                    lookup[key] = new HashSet<string>(set, StringComparer.Ordinal);
                }
            }
        }

        return lookup;
    }

    /// <summary>
    /// Alle Schreibweisen, die für einen Suchbegriff als Treffer zählen.
    /// </summary>
    private static HashSet<string> Expand(string term)
    {
        var norm = Normalize(term);
        var result = new HashSet<string>(StringComparer.Ordinal) { norm };
        if (AliasLookup.TryGetValue(norm, out var aliases))
        {
            result.UnionWith(aliases);
        }

        return result;
    }

    /// <summary>
    /// Ein Genre/Tag als Vergleichswerte: der ganze Name und seine Teile.
    /// "Sci-Fi &amp; Fantasy" → "scififantasy", "scifi", "fantasy".
    /// </summary>
    private static IEnumerable<string> ValueKeys(string value)
    {
        yield return Normalize(value);

        var spaced = value.Replace(" und ", "&", StringComparison.OrdinalIgnoreCase)
            .Replace(" and ", "&", StringComparison.OrdinalIgnoreCase);
        var parts = spaced.Split(PartSeparators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length > 1)
        {
            foreach (var part in parts)
            {
                yield return Normalize(part);
            }
        }
    }

    private static IEnumerable<string> ItemValues(BaseItem item)
    {
        var genres = item.Genres ?? [];
        var tags = item.Tags ?? [];
        return genres.Concat(tags).Where(v => !string.IsNullOrWhiteSpace(v));
    }

    private IReadOnlyList<SearchResult> Search(SearchProviderQuery query, CancellationToken cancellationToken)
    {
        var terms = ParseTags(query.SearchTerm);
        if (terms.Count == 0)
        {
            return [];
        }

        User? user = query.UserId.HasValue && query.UserId.Value != Guid.Empty
            ? _userManager.GetUserById(query.UserId.Value)
            : null;

        var items = _libraryManager.GetItemList(BuildQuery(query, user));

        // Pro Item einmal alle Vergleichswerte aus Genres + Tags vorberechnen.
        var candidates = items
            .Select(item => (Item: item, Keys: ItemValues(item).SelectMany(ValueKeys).Where(k => k.Length > 0).ToHashSet(StringComparer.Ordinal)))
            .Where(c => c.Keys.Count > 0)
            .ToList();

        foreach (var term in terms)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var wanted = Expand(term);
            var exact = candidates.Where(c => c.Keys.Overlaps(wanted)).ToList();

            // Nichts exakt gefunden? Dann Wortanfang zulassen: "#komö" → "Komödie", "#superh" → "Superhelden".
            if (exact.Count == 0)
            {
                var prefix = Normalize(term);
                if (prefix.Length >= 3)
                {
                    exact = candidates.Where(c => c.Keys.Any(k => k.StartsWith(prefix, StringComparison.Ordinal))).ToList();
                }
            }

            candidates = exact;
            if (candidates.Count == 0)
            {
                break;
            }
        }

        var limit = query.Limit ?? DefaultLimit;

        _logger.LogDebug(
            "Hashtag-Suche nach [{Terms}]: {Count} Treffer",
            string.Join(", ", terms),
            candidates.Count);

        // Absteigende Scores, damit Jellyfin die alphabetische Reihenfolge beibehält.
        return candidates
            .Take(limit)
            .Select((c, index) => new SearchResult(c.Item.Id, 100f - (index * 0.001f)))
            .ToList();
    }

    private static InternalItemsQuery BuildQuery(SearchProviderQuery query, User? user)
    {
        var q = new InternalItemsQuery(user)
        {
            IncludeItemTypes = query.IncludeItemTypes,
            ExcludeItemTypes = query.ExcludeItemTypes,
            MediaTypes = query.MediaTypes,
            ParentId = query.ParentId ?? Guid.Empty,
            Recursive = true,
            OrderBy = [(ItemSortBy.SortName, SortOrder.Ascending)],
        };

        // Ohne Typvorgabe nur Filme und Serien (sonst tauchen Staffeln, Episoden, Ordner usw. auf).
        if (q.IncludeItemTypes is null || !q.IncludeItemTypes.Any())
        {
            q.IncludeItemTypes = [BaseItemKind.Movie, BaseItemKind.Series];
        }

        return q;
    }
}
