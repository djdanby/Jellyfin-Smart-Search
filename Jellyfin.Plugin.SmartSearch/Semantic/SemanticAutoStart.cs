using System;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.SmartSearch.Semantic;

/// <summary>
/// Startet den Index-Aufbau automatisch, wenn die Bedeutungssuche an ist, aber noch kein passender Index existiert:
/// kurz nach dem Start von Jellyfin und direkt nach dem Speichern der Einstellungen.
/// </summary>
public sealed class SemanticAutoStart : IHostedService
{
    private readonly ITaskManager _taskManager;
    private readonly ILogger<SemanticAutoStart> _logger;
    private CancellationTokenSource? _cts;

    /// <summary>
    /// Initializes a new instance of the <see cref="SemanticAutoStart"/> class.
    /// </summary>
    /// <param name="taskManager">Task manager.</param>
    /// <param name="logger">Logger.</param>
    public SemanticAutoStart(ITaskManager taskManager, ILogger<SemanticAutoStart> logger)
    {
        _taskManager = taskManager;
        _logger = logger;
    }

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        _cts = new CancellationTokenSource();
        if (Plugin.Instance is { } plugin)
        {
            plugin.ConfigurationChanged += OnConfigurationChanged;
        }

        // Nach dem Start etwas warten, bis Jellyfin fertig hochgefahren ist.
        _ = Task.Run(
            async () =>
            {
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(45), _cts.Token).ConfigureAwait(false);
                    QueueIfNeeded("Start");
                }
                catch (OperationCanceledException)
                {
                }
            },
            CancellationToken.None);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken)
    {
        if (Plugin.Instance is { } plugin)
        {
            plugin.ConfigurationChanged -= OnConfigurationChanged;
        }

        _cts?.Cancel();
        _cts?.Dispose();
        _cts = null;
        return Task.CompletedTask;
    }

    private void OnConfigurationChanged(object? sender, BasePluginConfiguration e) => QueueIfNeeded("Einstellungen gespeichert");

    private void QueueIfNeeded(string reason)
    {
        try
        {
            var config = Plugin.Instance?.Configuration;
            if (!Plugin.IsActiveCopy || config is null || !(config.EnableSemantic || config.EnableQueryRewrite) || SemanticIndex.Running)
            {
                return;
            }

            var data = SemanticIndex.Data;
            var model = string.IsNullOrWhiteSpace(config.OllamaModel) ? "bge-m3" : config.OllamaModel;
            var sameModel = string.Equals(
                OllamaClient.NormalizeModel(data.Model),
                OllamaClient.NormalizeModel(model),
                StringComparison.Ordinal);
            // Index vollständig und kein Sprachmodell zu prüfen: nichts zu tun.
            // (Mit Sprachmodell kurz laufen lassen – fehlt es, wird es heruntergeladen; der Index rechnet nur Geändertes neu.)
            var needsOllamaChat = config.EnableQueryRewrite && !OnlineChatClient.IsOnline(config.ChatProvider);
            if ((!config.EnableSemantic || (data.Entries.Count > 0 && sameModel)) && !needsOllamaChat)
            {
                return;
            }

            _logger.LogInformation("Jellyfin Smart Search: Modelle/Index prüfen ({Reason}) – starte Aufgabe", reason);
            _taskManager.QueueScheduledTask<SemanticIndexTask>();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Jellyfin Smart Search: automatischer Index-Start fehlgeschlagen");
        }
    }
}
