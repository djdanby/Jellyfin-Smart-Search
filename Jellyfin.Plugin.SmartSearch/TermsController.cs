using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using Jellyfin.Data.Enums;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.SmartSearch;

/// <summary>
/// Liefert die Genres und Tags der Bibliothek (mit Anzahl) für die Vorschläge und die (?)-Hilfe.
/// Früher hat der Browser dafür alle Filme und Serien komplett geladen – das hat die normale Suche gebremst.
/// Jetzt rechnet der Server die Liste einmal aus und merkt sie sich, bis sich die Bibliothek ändert.
/// </summary>
[ApiController]
[Authorize]
[Route("SmartSearch/Terms")]
public class TermsController : ControllerBase
{
    private static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(30);
    private static readonly ConcurrentDictionary<Guid, (DateTime Time, object Data)> Cache = new();
    private static readonly object SubscribeLock = new();
    private static bool _subscribed;

    private readonly ILibraryManager _libraryManager;
    private readonly IUserManager _userManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="TermsController"/> class.
    /// </summary>
    /// <param name="libraryManager">Library manager.</param>
    /// <param name="userManager">User manager.</param>
    public TermsController(ILibraryManager libraryManager, IUserManager userManager)
    {
        _libraryManager = libraryManager;
        _userManager = userManager;

        // Ändert sich die Bibliothek, wird die gemerkte Liste verworfen.
        lock (SubscribeLock)
        {
            if (!_subscribed)
            {
                _subscribed = true;
                libraryManager.ItemAdded += (_, _) => Cache.Clear();
                libraryManager.ItemUpdated += (_, _) => Cache.Clear();
                libraryManager.ItemRemoved += (_, _) => Cache.Clear();
            }
        }
    }

    /// <summary>
    /// Genres und Tags für Filme und Serien, die der angemeldete Benutzer sehen darf (häufigste zuerst).
    /// </summary>
    /// <returns>{ movies: { genres, tags }, series: { genres, tags } }.</returns>
    [HttpGet]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public ActionResult<object> Get()
    {
        var claim = User.FindFirst("Jellyfin-UserId")?.Value;
        if (!Guid.TryParse(claim, out var userId) || userId == Guid.Empty)
        {
            return NotFound();
        }

        if (Cache.TryGetValue(userId, out var cached) && DateTime.UtcNow - cached.Time < MaxAge)
        {
            return Ok(cached.Data);
        }

        var user = _userManager.GetUserById(userId);
        if (user is null)
        {
            return NotFound();
        }

        var data = new
        {
            movies = Count(user, BaseItemKind.Movie),
            series = Count(user, BaseItemKind.Series),
        };
        Cache[userId] = (DateTime.UtcNow, data);
        return Ok(data);
    }

    private object Count(Jellyfin.Database.Implementations.Entities.User user, BaseItemKind kind)
    {
        var genres = new Dictionary<string, int>(StringComparer.Ordinal);
        var tags = new Dictionary<string, int>(StringComparer.Ordinal);
        var items = _libraryManager.GetItemList(new InternalItemsQuery(user)
        {
            IncludeItemTypes = [kind],
            Recursive = true,
        });
        foreach (var item in items)
        {
            foreach (var g in item.Genres ?? [])
            {
                if (!string.IsNullOrWhiteSpace(g))
                {
                    genres[g] = genres.GetValueOrDefault(g) + 1;
                }
            }

            foreach (var t in item.Tags ?? [])
            {
                if (!string.IsNullOrWhiteSpace(t))
                {
                    tags[t] = tags.GetValueOrDefault(t) + 1;
                }
            }
        }

        static object Sorted(Dictionary<string, int> map) => map
            .OrderByDescending(kv => kv.Value)
            .ThenBy(kv => kv.Key, StringComparer.CurrentCultureIgnoreCase)
            .Select(kv => new { name = kv.Key, count = kv.Value })
            .ToArray();

        return new { genres = Sorted(genres), tags = Sorted(tags) };
    }
}
