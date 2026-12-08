using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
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
/// Greift nur, wenn der Suchbegriff mit '#' beginnt. Dann werden ausschließlich Tags durchsucht.
/// Mehrere Tags werden UND-verknüpft: "#Krieg #Drama" liefert nur Titel, die beide Tags haben.
/// Tags mit Leerzeichen gehen auch: "#Science Fiction #Weltraum".
/// Ohne '#' bleibt alles bei der normalen Jellyfin-Suche.
/// </summary>
public class HashtagSearchProvider : IExternalSearchProvider
{
    private const int DefaultLimit = 100;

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
    /// <returns>Die Tags.</returns>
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

    private IReadOnlyList<SearchResult> Search(SearchProviderQuery query, CancellationToken cancellationToken)
    {
        var tags = ParseTags(query.SearchTerm);
        if (tags.Count == 0)
        {
            return [];
        }

        User? user = query.UserId.HasValue && query.UserId.Value != Guid.Empty
            ? _userManager.GetUserById(query.UserId.Value)
            : null;

        // UND-Verknüpfung: pro Tag eine Abfrage, dann Schnittmenge.
        // (Jellyfins eigener Tag-Filter verknüpft mehrere Tags mit ODER.)
        List<Guid>? matches = null;
        foreach (var tag in tags)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var ids = _libraryManager.GetItemIds(BuildQuery(query, user, tag));
            if (matches is null)
            {
                matches = ids.ToList(); // Reihenfolge (alphabetisch) vom ersten Tag übernehmen
            }
            else
            {
                var set = ids.ToHashSet();
                matches.RemoveAll(id => !set.Contains(id));
            }

            if (matches.Count == 0)
            {
                break;
            }
        }

        matches ??= [];
        var limit = query.Limit ?? DefaultLimit;

        _logger.LogDebug(
            "Hashtag-Suche nach [{Tags}]: {Count} Treffer",
            string.Join(", ", tags),
            matches.Count);

        // Absteigende Scores, damit Jellyfin die alphabetische Reihenfolge beibehält.
        return matches
            .Take(limit)
            .Select((id, index) => new SearchResult(id, 100f - (index * 0.001f)))
            .ToList();
    }

    private static InternalItemsQuery BuildQuery(SearchProviderQuery query, User? user, string tag)
        => new(user)
        {
            Tags = [tag],
            IncludeItemTypes = query.IncludeItemTypes,
            ExcludeItemTypes = query.ExcludeItemTypes,
            MediaTypes = query.MediaTypes,
            ParentId = query.ParentId ?? Guid.Empty,
            Recursive = true,
            OrderBy = [(ItemSortBy.SortName, SortOrder.Ascending)],
        };
}
