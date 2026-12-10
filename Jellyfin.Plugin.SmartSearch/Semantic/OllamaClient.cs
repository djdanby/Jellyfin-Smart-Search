using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace Jellyfin.Plugin.SmartSearch.Semantic;

/// <summary>
/// Schlanker Zugriff auf die Ollama-API (Version, Modelle, Modell laden, Embeddings).
/// </summary>
internal static class OllamaClient
{
    private static readonly HttpClient Http = new() { Timeout = Timeout.InfiniteTimeSpan };

    /// <summary>Wie lange Ollama das Modell nach einer Anfrage im Speicher hält.</summary>
    private const string KeepAlive = "30m";

    private static Uri BaseUri(string url)
    {
        var u = string.IsNullOrWhiteSpace(url) ? "http://localhost:11434" : url.Trim();
        if (!u.Contains("://", StringComparison.Ordinal))
        {
            u = "http://" + u;
        }

        return new Uri(u.TrimEnd('/') + "/");
    }

    /// <summary>Liefert die Ollama-Version oder wirft, wenn Ollama nicht erreichbar ist.</summary>
    public static async Task<string> GetVersionAsync(string url, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(5));
        var node = await Http.GetFromJsonAsync<JsonObject>(new Uri(BaseUri(url), "api/version"), cts.Token).ConfigureAwait(false);
        return node?["version"]?.GetValue<string>() ?? "?";
    }

    /// <summary>Ist das Modell in Ollama vorhanden? ("bge-m3" passt auch zu "bge-m3:latest")</summary>
    public static async Task<bool> HasModelAsync(string url, string model, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(10));
        var node = await Http.GetFromJsonAsync<JsonObject>(new Uri(BaseUri(url), "api/tags"), cts.Token).ConfigureAwait(false);
        var wanted = NormalizeModel(model);
        return node?["models"] is JsonArray arr && arr.Any(m => NormalizeModel(m?["name"]?.GetValue<string>() ?? string.Empty) == wanted);
    }

    /// <summary>Alle in Ollama installierten Modelle.</summary>
    public static async Task<IReadOnlyList<string>> ListModelsAsync(string url, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(10));
        var node = await Http.GetFromJsonAsync<JsonObject>(new Uri(BaseUri(url), "api/tags"), cts.Token).ConfigureAwait(false);
        return (node?["models"] as JsonArray ?? [])
            .Select(m => m?["name"]?.GetValue<string>() ?? string.Empty)
            .Where(n => n.Length > 0)
            .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>Lädt das Modell in Ollama herunter und meldet den Fortschritt (0–1).</summary>
    public static async Task PullAsync(string url, string model, Action<double, string>? progress, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(BaseUri(url), "api/pull"))
        {
            Content = JsonContent.Create(new { model, stream = true }),
        };
        using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        using var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var reader = new StreamReader(stream);
        string? line;
        while ((line = await reader.ReadLineAsync(ct).ConfigureAwait(false)) is not null)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            var node = JsonNode.Parse(line);
            if (node?["error"] is { } err)
            {
                throw new InvalidOperationException("Ollama: " + err.GetValue<string>());
            }

            var status = node?["status"]?.GetValue<string>() ?? string.Empty;
            var total = node?["total"]?.GetValue<long>() ?? 0;
            var done = node?["completed"]?.GetValue<long>() ?? 0;
            progress?.Invoke(total > 0 ? (double)done / total : 0, status);
        }
    }

    /// <summary>Berechnet normalisierte Embeddings für mehrere Texte.</summary>
    public static async Task<float[][]> EmbedAsync(string url, string model, IReadOnlyList<string> inputs, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromMinutes(10));
        using var response = await Http.PostAsJsonAsync(
            new Uri(BaseUri(url), "api/embed"),
            new { model, input = inputs, keep_alive = KeepAlive, truncate = true },
            cts.Token).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false);
            throw new InvalidOperationException($"Ollama antwortet mit {(int)response.StatusCode}: {body}");
        }

        using var doc = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cts.Token).ConfigureAwait(false), cancellationToken: cts.Token).ConfigureAwait(false);
        var list = new List<float[]>();
        foreach (var e in doc.RootElement.GetProperty("embeddings").EnumerateArray())
        {
            var v = new float[e.GetArrayLength()];
            var i = 0;
            foreach (var x in e.EnumerateArray())
            {
                v[i++] = x.GetSingle();
            }

            list.Add(Normalize(v));
        }

        if (list.Count != inputs.Count)
        {
            throw new InvalidOperationException("Ollama hat nicht für jeden Text ein Ergebnis geliefert.");
        }

        return list.ToArray();
    }

    /// <summary>
    /// Fragt ein Sprachmodell (z. B. qwen2.5:3b) und liefert die Antwort als Text.
    /// messages: Paare aus Rolle ("system", "user", "assistant") und Inhalt.
    /// </summary>
    public static async Task<string> ChatAsync(string url, string model, IReadOnlyList<(string Role, string Content)> messages, int maxTokens, TimeSpan timeout, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);
        using var response = await Http.PostAsJsonAsync(
            new Uri(BaseUri(url), "api/chat"),
            new
            {
                model,
                messages = messages.Select(m => new { role = m.Role, content = m.Content }).ToArray(),
                stream = false,
                keep_alive = KeepAlive,
                options = new { temperature = 0, num_predict = maxTokens },
            },
            cts.Token).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false);
            throw new InvalidOperationException($"Ollama antwortet mit {(int)response.StatusCode}: {body}");
        }

        var node = await response.Content.ReadFromJsonAsync<JsonObject>(cts.Token).ConfigureAwait(false);
        return node?["message"]?["content"]?.GetValue<string>() ?? string.Empty;
    }

    /// <summary>Manche Modelle (nomic) wollen ein Präfix für Suchanfrage bzw. Dokument.</summary>
    public static string QueryText(string model, string text)
        => model.Contains("nomic", StringComparison.OrdinalIgnoreCase) ? "search_query: " + text : text;

    /// <summary>Präfix für Dokumente (siehe <see cref="QueryText"/>).</summary>
    public static string DocumentText(string model, string text)
        => model.Contains("nomic", StringComparison.OrdinalIgnoreCase) ? "search_document: " + text : text;

    public static string NormalizeModel(string model)
    {
        var m = (model ?? string.Empty).Trim().ToLowerInvariant();
        return m.Contains(':', StringComparison.Ordinal) ? m : m + ":latest";
    }

    private static float[] Normalize(float[] v)
    {
        double sum = 0;
        foreach (var x in v)
        {
            sum += x * x;
        }

        var len = (float)Math.Sqrt(sum);
        if (len > 0)
        {
            for (var i = 0; i < v.Length; i++)
            {
                v[i] /= len;
            }
        }

        return v;
    }
}
