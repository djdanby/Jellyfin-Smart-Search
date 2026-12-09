using System;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Model.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.HashtagSearch.Semantic;

/// <summary>
/// Status und Steuerung der Bedeutungssuche für die Einstellungsseite (nur Administratoren).
/// </summary>
[ApiController]
[Authorize]
[Route("HashtagSearch/Semantic")]
public class SemanticController : ControllerBase
{
    private readonly ITaskManager _taskManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="SemanticController"/> class.
    /// </summary>
    /// <param name="taskManager">Task manager.</param>
    public SemanticController(ITaskManager taskManager)
    {
        _taskManager = taskManager;
    }

    /// <summary>
    /// Prüft Ollama (optional mit anderer Adresse/Modell als gespeichert) und liefert den Stand des Index.
    /// </summary>
    /// <param name="url">Ollama-Adresse (leer = gespeicherte).</param>
    /// <param name="model">Modell (leer = gespeichertes).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Status.</returns>
    [HttpGet("Status")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<object>> GetStatus([FromQuery] string? url, [FromQuery] string? model, [FromQuery] string? chatModel, CancellationToken cancellationToken)
    {
        if (!User.IsInRole("Administrator"))
        {
            return Forbid();
        }

        var config = Plugin.Instance?.Configuration;
        url = string.IsNullOrWhiteSpace(url) ? config?.OllamaUrl ?? string.Empty : url;
        model = string.IsNullOrWhiteSpace(model) ? config?.OllamaModel ?? "bge-m3" : model;
        chatModel = QueryRewriter.ModelOrDefault(string.IsNullOrWhiteSpace(chatModel) ? config?.OllamaChatModel : chatModel);

        string? version = null;
        bool? hasModel = null;
        bool? hasChatModel = null;
        string? error = null;
        try
        {
            version = await OllamaClient.GetVersionAsync(url, cancellationToken).ConfigureAwait(false);
            hasModel = await OllamaClient.HasModelAsync(url, model, cancellationToken).ConfigureAwait(false);
            hasChatModel = await OllamaClient.HasModelAsync(url, chatModel, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            error = ex.Message;
        }

        var data = SemanticIndex.Data;
        return Ok(new
        {
            enabled = config?.EnableSemantic ?? false,
            embedding = config?.EnableSemantic ?? false,
            reachable = version is not null,
            version,
            hasModel,
            rewrite = config?.EnableQueryRewrite ?? false,
            chatModel,
            hasChatModel,
            error,
            indexed = data.Entries.Count,
            indexModel = data.Model,
            updated = data.Updated == DateTime.MinValue ? (DateTime?)null : data.Updated,
            running = SemanticIndex.Running,
            step = SemanticIndex.Step,
            progress = SemanticIndex.Progress,
            lastError = SemanticIndex.LastError,
            platform = DetectPlatform(),
        });
    }

    /// <summary>
    /// Worauf läuft Jellyfin? "docker", "windows", "macos" oder "linux" – für die passende Ollama-Anleitung.
    /// </summary>
    private static string DetectPlatform()
    {
        try
        {
            if (System.IO.File.Exists("/.dockerenv")
                || string.Equals(Environment.GetEnvironmentVariable("DOTNET_RUNNING_IN_CONTAINER"), "true", StringComparison.OrdinalIgnoreCase))
            {
                return "docker";
            }
        }
        catch (Exception)
        {
            // ignorieren
        }

        if (OperatingSystem.IsWindows())
        {
            return "windows";
        }

        return OperatingSystem.IsMacOS() ? "macos" : "linux";
    }

    /// <summary>
    /// Startet die geplante Aufgabe „Bedeutungs-Index aktualisieren“ sofort.
    /// </summary>
    /// <returns>Kein Inhalt.</returns>
    [HttpPost("Rebuild")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public ActionResult Rebuild()
    {
        if (!User.IsInRole("Administrator"))
        {
            return Forbid();
        }

        _taskManager.QueueScheduledTask<SemanticIndexTask>();
        return NoContent();
    }
}
