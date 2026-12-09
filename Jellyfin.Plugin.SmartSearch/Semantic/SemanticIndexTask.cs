using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Tasks;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.SmartSearch.Semantic;

/// <summary>
/// Geplante Aufgabe: Bedeutungs-Index für die ?-Suche aktualisieren (Dashboard → Geplante Aufgaben).
/// </summary>
public class SemanticIndexTask : IScheduledTask
{
    private readonly ILibraryManager _libraryManager;
    private readonly ILogger<SemanticIndexTask> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="SemanticIndexTask"/> class.
    /// </summary>
    /// <param name="libraryManager">Library manager.</param>
    /// <param name="logger">Logger.</param>
    public SemanticIndexTask(ILibraryManager libraryManager, ILogger<SemanticIndexTask> logger)
    {
        _libraryManager = libraryManager;
        _logger = logger;
    }

    /// <inheritdoc />
    public string Name => "Jellyfin Smart Search: Bedeutungs-Index aktualisieren";

    /// <inheritdoc />
    public string Key => "SmartSearchSemanticIndex";

    /// <inheritdoc />
    public string Description => "Wertet Titel, Genres, Tags und Inhaltsangaben mit Ollama aus, damit die ?-Suche nach Bedeutung funktioniert. Nur geänderte Titel werden neu berechnet. Lädt fehlende Modelle (auch das Sprachmodell) herunter.";

    /// <inheritdoc />
    public string Category => "Jellyfin Smart Search";

    /// <inheritdoc />
    public Task ExecuteAsync(IProgress<double> progress, CancellationToken cancellationToken)
    {
        if (!Plugin.IsActiveCopy || Plugin.Instance?.Configuration is not { } c || !(c.EnableSemantic || c.EnableQueryRewrite))
        {
            return Task.CompletedTask;
        }

        return SemanticIndex.BuildAsync(_libraryManager, _logger, progress, cancellationToken);
    }

    /// <inheritdoc />
    public IEnumerable<TaskTriggerInfo> GetDefaultTriggers()
    {
        // Jede Nacht um 3:30 Uhr neue oder geänderte Titel nachziehen.
        yield return new TaskTriggerInfo
        {
            Type = TaskTriggerInfoType.DailyTrigger,
            TimeOfDayTicks = TimeSpan.FromHours(3.5).Ticks,
        };
    }
}
