using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace Jellyfin.Plugin.SmartSearch.Semantic;

/// <summary>
/// Sprachmodelle bei Online-Anbietern (OpenAI, Claude, Gemini, Mistral, OpenRouter oder eigener Anbieter).
/// Fast alle sprechen das OpenAI-Format; nur Claude (Anthropic) hat ein eigenes.
/// Der API-Schlüssel bleibt auf dem Server und wird nie an Browser von Zuschauern geschickt.
/// </summary>
internal static class OnlineChatClient
{
    /// <summary>Anbieter "ollama" = lokal, alle anderen online.</summary>
    public const string Ollama = "ollama";

    private static readonly HttpClient Http = new() { Timeout = System.Threading.Timeout.InfiniteTimeSpan };

    /// <summary>Bekannte Anbieter: Kennung → (Basisadresse, empfohlenes günstiges Modell, Anthropic-Format).</summary>
    private static readonly Dictionary<string, (string BaseUrl, string DefaultModel, bool Anthropic)> Providers = new(StringComparer.OrdinalIgnoreCase)
    {
        ["openai"] = ("https://api.openai.com/v1/", "gpt-4.1-mini", false),
        ["anthropic"] = ("https://api.anthropic.com/v1/", "claude-haiku-5-5", true),
        ["gemini"] = ("https://generativelanguage.googleapis.com/v1beta/openai/", string.Empty, false),
        ["mistral"] = ("https://api.mistral.ai/v1/", "mistral-small-latest", false),
        ["openrouter"] = ("https://openrouter.ai/api/v1/", string.Empty, false),
        ["custom"] = (string.Empty, string.Empty, false),
    };

    /// <summary>Gets a value indicating whether the provider is an online provider.</summary>
    /// <param name="provider">Provider id.</param>
    /// <returns>True for online providers.</returns>
    public static bool IsOnline(string? provider)
        => !string.IsNullOrWhiteSpace(provider) && !string.Equals(provider, Ollama, StringComparison.OrdinalIgnoreCase);

    /// <summary>Empfohlenes Modell eines Anbieters (leer = bitte aus der Liste wählen).</summary>
    /// <param name="provider">Provider id.</param>
    /// <returns>Model id or empty.</returns>
    public static string DefaultModel(string? provider)
        => provider is not null && Providers.TryGetValue(provider, out var p) ? p.DefaultModel : string.Empty;

    /// <summary>Gewähltes Modell oder das empfohlene des Anbieters.</summary>
    /// <param name="provider">Provider id.</param>
    /// <param name="configured">Configured model.</param>
    /// <returns>Model id or empty.</returns>
    public static string ModelOrDefault(string? provider, string? configured)
        => string.IsNullOrWhiteSpace(configured) ? DefaultModel(provider) : configured.Trim();

    private static (Uri Base, bool Anthropic) Resolve(string provider, string? customUrl)
    {
        if (!Providers.TryGetValue(provider, out var p))
        {
            throw new InvalidOperationException("Unbekannter Anbieter: " + provider);
        }

        var url = string.IsNullOrWhiteSpace(p.BaseUrl) ? (customUrl ?? string.Empty).Trim() : p.BaseUrl;
        if (string.IsNullOrWhiteSpace(url))
        {
            throw new InvalidOperationException("Keine Adresse für den eigenen Anbieter eingetragen.");
        }

        if (!url.Contains("://", StringComparison.Ordinal))
        {
            url = "https://" + url;
        }

        if (!url.EndsWith('/'))
        {
            url += "/";
        }

        return (new Uri(url), p.Anthropic);
    }

    private static HttpRequestMessage NewRequest(HttpMethod method, Uri uri, bool anthropic, string? apiKey)
    {
        var req = new HttpRequestMessage(method, uri);
        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            if (anthropic)
            {
                req.Headers.Add("x-api-key", apiKey.Trim());
            }
            else
            {
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey.Trim());
            }
        }

        if (anthropic)
        {
            req.Headers.Add("anthropic-version", "2023-06-01");
        }

        // Von OpenRouter empfohlen, schadet bei den anderen nicht.
        req.Headers.TryAddWithoutValidation("X-Title", "Jellyfin Smart Search");
        return req;
    }

    /// <summary>JSON mit fester Länge (manche Anbieter/Proxys mögen keine "chunked" Übertragung).</summary>
    private static StringContent Json(object value)
        => new(System.Text.Json.JsonSerializer.Serialize(value), System.Text.Encoding.UTF8, "application/json");

    private static async Task<JsonObject> SendAsync(HttpRequestMessage req, TimeSpan timeout, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);
        using var response = await Http.SendAsync(req, cts.Token).ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            string? message = null;
            try
            {
                var err = JsonNode.Parse(body);
                message = err?["error"]?["message"]?.GetValue<string>() ?? err?["error"]?.ToString() ?? err?["message"]?.GetValue<string>();
            }
            catch (Exception)
            {
                // kein JSON
            }

            message ??= body.Length > 300 ? body[..300] : body;
            throw new InvalidOperationException($"Anbieter antwortet mit {(int)response.StatusCode}: {message}");
        }

        return JsonNode.Parse(body) as JsonObject ?? throw new InvalidOperationException("Leere Antwort vom Anbieter.");
    }

    /// <summary>Fragt das Sprachmodell und liefert die Antwort als Text.</summary>
    public static async Task<string> ChatAsync(
        string provider,
        string? customUrl,
        string? apiKey,
        string model,
        IReadOnlyList<(string Role, string Content)> messages,
        int maxTokens,
        TimeSpan timeout,
        CancellationToken ct)
    {
        var (baseUri, anthropic) = Resolve(provider, customUrl);
        if (string.IsNullOrWhiteSpace(model))
        {
            throw new InvalidOperationException("Kein Modell gewählt.");
        }

        if (anthropic)
        {
            var system = string.Join("\n", messages.Where(m => m.Role == "system").Select(m => m.Content));
            using var req = NewRequest(HttpMethod.Post, new Uri(baseUri, "messages"), true, apiKey);
            req.Content = Json(new
            {
                model,
                max_tokens = maxTokens,
                system,
                messages = messages.Where(m => m.Role != "system").Select(m => new { role = m.Role, content = m.Content }).ToArray(),
            });
            var node = await SendAsync(req, timeout, ct).ConfigureAwait(false);
            return string.Concat((node["content"] as JsonArray ?? [])
                .Where(c => c?["type"]?.GetValue<string>() == "text")
                .Select(c => c?["text"]?.GetValue<string>() ?? string.Empty));
        }

        var isOpenAi = string.Equals(provider, "openai", StringComparison.OrdinalIgnoreCase);
        var payload = new JsonObject
        {
            ["model"] = model,
            ["messages"] = new JsonArray(messages.Select(m => (JsonNode)new JsonObject { ["role"] = m.Role, ["content"] = m.Content }).ToArray()),
        };

        // Neuere OpenAI-Modelle kennen nur max_completion_tokens und keine Temperatur.
        if (isOpenAi)
        {
            payload["max_completion_tokens"] = maxTokens;
        }
        else
        {
            payload["max_tokens"] = maxTokens;
            payload["temperature"] = 0;
        }

        using (var req = NewRequest(HttpMethod.Post, new Uri(baseUri, "chat/completions"), false, apiKey))
        {
            req.Content = Json(payload);
            var node = await SendAsync(req, timeout, ct).ConfigureAwait(false);
            var content = node["choices"]?[0]?["message"]?["content"];
            return content switch
            {
                JsonValue v => v.GetValue<string>(),
                JsonArray a => string.Concat(a.Select(p => p?["text"]?.GetValue<string>() ?? string.Empty)),
                _ => string.Empty,
            };
        }
    }

    /// <summary>Liste der Modelle, die der Anbieter mit diesem Schlüssel anbietet.</summary>
    public static async Task<IReadOnlyList<string>> ListModelsAsync(string provider, string? customUrl, string? apiKey, CancellationToken ct)
    {
        var (baseUri, anthropic) = Resolve(provider, customUrl);
        var url = new Uri(baseUri, anthropic ? "models?limit=1000" : "models");
        using var req = NewRequest(HttpMethod.Get, url, anthropic, apiKey);
        var node = await SendAsync(req, TimeSpan.FromSeconds(20), ct).ConfigureAwait(false);
        var list = node["data"] as JsonArray ?? node["models"] as JsonArray ?? [];
        return list
            .Select(m => m?["id"]?.GetValue<string>() ?? m?["name"]?.GetValue<string>())
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Select(id => id!.StartsWith("models/", StringComparison.Ordinal) ? id[7..] : id!)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(id => id, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}
