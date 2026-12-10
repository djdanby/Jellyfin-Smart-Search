using System;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Model.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.SmartSearch.Semantic;

/// <summary>
/// Status und Steuerung der Bedeutungssuche für die Einstellungsseite (nur Administratoren).
/// </summary>
[ApiController]
[Authorize]
[Route("SmartSearch/Semantic")]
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
            if (!OnlineChatClient.IsOnline(config?.ChatProvider))
            {
                hasChatModel = await OllamaClient.HasModelAsync(url, chatModel, cancellationToken).ConfigureAwait(false);
            }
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
            chatProvider = config is null ? "ollama" : QueryRewriter.Effective(config).Provider,
            onlineModel = config is null ? null : (OnlineChatClient.IsOnline(config.ChatProvider) ? QueryRewriter.Effective(config).Model : null),
            hasApiKey = !string.IsNullOrWhiteSpace(config?.ChatApiKey),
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

    /// <summary>Angaben aus der Einstellungsseite für ein Online-Sprachmodell.</summary>
    public sealed class ChatProbe
    {
        /// <summary>Gets or sets the provider.</summary>
        public string? Provider { get; set; }

        /// <summary>Gets or sets the API key (empty = saved key).</summary>
        public string? ApiKey { get; set; }

        /// <summary>Gets or sets the custom address.</summary>
        public string? BaseUrl { get; set; }

        /// <summary>Gets or sets the model.</summary>
        public string? Model { get; set; }

        /// <summary>Gets or sets the Ollama address (for provider "ollama").</summary>
        public string? OllamaUrl { get; set; }

        /// <summary>Gets or sets the test text.</summary>
        public string? Text { get; set; }
    }

    private static string ProbeKey(ChatProbe probe)
        => string.IsNullOrWhiteSpace(probe.ApiKey) ? Plugin.Instance?.Configuration.ChatApiKey ?? string.Empty : probe.ApiKey.Trim();

    /// <summary>
    /// Holt die Modellliste beim Online-Anbieter (für das Auswahlfeld in den Einstellungen).
    /// </summary>
    /// <param name="probe">Anbieter, Schlüssel, Adresse.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Modelle.</returns>
    [HttpPost("ChatModels")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<object>> GetChatModels([FromBody] ChatProbe probe, CancellationToken cancellationToken)
    {
        if (!User.IsInRole("Administrator"))
        {
            return Forbid();
        }

        try
        {
            var provider = (probe.Provider ?? string.Empty).Trim().ToLowerInvariant();
            if (!OnlineChatClient.IsOnline(provider))
            {
                var url = string.IsNullOrWhiteSpace(probe.OllamaUrl) ? Plugin.Instance?.Configuration.OllamaUrl ?? string.Empty : probe.OllamaUrl;
                return Ok(new { models = await OllamaClient.ListModelsAsync(url, cancellationToken).ConfigureAwait(false), recommended = QueryRewriter.DefaultModel });
            }

            var models = await OnlineChatClient.ListModelsAsync(provider, probe.BaseUrl, ProbeKey(probe), cancellationToken).ConfigureAwait(false);
            return Ok(new { models, recommended = OnlineChatClient.DefaultModel(provider) });
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return Ok(new { error = ex.Message });
        }
    }

    /// <summary>
    /// Probe-Suche mit dem eingestellten Sprachmodell: zeigt Ergebnis und Dauer.
    /// </summary>
    /// <param name="probe">Anbieter, Schlüssel, Adresse, Modell, Text.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Ergebnis.</returns>
    [HttpPost("TestChat")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<object>> TestChat([FromBody] ChatProbe probe, CancellationToken cancellationToken)
    {
        if (!User.IsInRole("Administrator"))
        {
            return Forbid();
        }

        var text = string.IsNullOrWhiteSpace(probe.Text) ? "Film mit dem Darsteller aus King of Queens" : probe.Text.Trim();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            var provider = (probe.Provider ?? string.Empty).Trim().ToLowerInvariant();
            string answer;
            if (OnlineChatClient.IsOnline(provider))
            {
                var model = OnlineChatClient.ModelOrDefault(provider, probe.Model);
                answer = await OnlineChatClient.ChatAsync(provider, probe.BaseUrl, ProbeKey(probe), model, QueryRewriter.BuildMessages(text), 300, TimeSpan.FromSeconds(30), cancellationToken).ConfigureAwait(false);
            }
            else
            {
                var url = string.IsNullOrWhiteSpace(probe.OllamaUrl) ? Plugin.Instance?.Configuration.OllamaUrl ?? string.Empty : probe.OllamaUrl;
                var model = QueryRewriter.ModelOrDefault(probe.Model);
                answer = await OllamaClient.ChatAsync(url, model, QueryRewriter.BuildMessages(text), 60, TimeSpan.FromSeconds(60), cancellationToken).ConfigureAwait(false);
            }

            return Ok(new { ok = true, input = text, output = QueryRewriter.Clean(answer), ms = watch.ElapsedMilliseconds });
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return Ok(new { ok = false, error = ex.Message, ms = watch.ElapsedMilliseconds });
        }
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
