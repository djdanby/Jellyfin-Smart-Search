using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Jellyfin.Plugin.SmartSearch.Semantic;

/// <summary>
/// Formuliert eine ?-Suche mit einem kleinen Sprachmodell um, bevor sie mit dem Index verglichen wird.
/// Beispiel: "Film mit dem Darsteller aus King of Queens" → "Film mit Kevin James".
/// Das Embedding-Modell (bge-m3) kann nur Texte vergleichen, kennt aber solche Zusammenhänge nicht.
/// </summary>
internal static partial class QueryRewriter
{
    /// <summary>Standard-Sprachmodell (ca. 1,9 GB, läuft auch ohne Grafikkarte flott).</summary>
    public const string DefaultModel = "qwen2.5:3b";

    private const int CacheSize = 128;
    private const int MaxLength = 300;

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);
    private static readonly ConcurrentDictionary<string, Lazy<Task<string>>> Cache = new();

    private static readonly string SystemPrompt =
        "You rewrite search requests for a home movie and TV series library. "
        + "Replace indirect references with the concrete names they mean: an actor described by a role, series or other film "
        + "(\"the actor from King of Queens\" -> \"Kevin James\"), a director described by his films, nicknames, "
        + "film series and well-known people. Keep everything else the user asked for (genre, mood, plot, era). "
        + "Answer with ONE short line in the language of the request: the rewritten search only, no explanation, no quotes. "
        + "If there is nothing to resolve, repeat the request unchanged. Never invent names you are not sure about.";

    private static readonly (string User, string Assistant)[] Examples =
    [
        ("Film mit dem Darsteller aus King of Queens", "Film mit Kevin James"),
        ("Actionfilm mit dem Typen der Dominic Toretto spielt", "Actionfilm mit Vin Diesel"),
        ("Film vom Regisseur von Pulp Fiction", "Film von Quentin Tarantino"),
        ("Rache in der Wüste", "Rache in der Wüste"),
        ("movie with the guy who played Neo", "movie with Keanu Reeves"),
    ];

    /// <summary>Gets the effective model name from the configuration.</summary>
    /// <param name="configured">Configured model.</param>
    /// <returns>Model name.</returns>
    public static string ModelOrDefault(string? configured)
        => string.IsNullOrWhiteSpace(configured) ? DefaultModel : configured.Trim();

    /// <summary>Beschreibung des eingestellten Sprachmodells, z. B. "ollama / qwen2.5:3b".</summary>
    /// <param name="config">Configuration.</param>
    /// <returns>Provider and model.</returns>
    public static (string Provider, string Model) Effective(Configuration.PluginConfiguration config)
    {
        var provider = string.IsNullOrWhiteSpace(config.ChatProvider) ? OnlineChatClient.Ollama : config.ChatProvider.Trim().ToLowerInvariant();
        return OnlineChatClient.IsOnline(provider)
            ? (provider, OnlineChatClient.ModelOrDefault(provider, config.ChatModel))
            : (OnlineChatClient.Ollama, ModelOrDefault(config.OllamaChatModel));
    }

    /// <summary>Umschreiben mit dem in den Einstellungen gewählten Anbieter (Ollama oder online).</summary>
    public static Task<string> RewriteAsync(Configuration.PluginConfiguration config, string text, CancellationToken ct)
    {
        var (provider, model) = Effective(config);
        if (!OnlineChatClient.IsOnline(provider))
        {
            return RewriteAsync(config.OllamaUrl, model, text, ct);
        }

        return RewriteWithAsync(
            provider + "|" + model,
            messages => OnlineChatClient.ChatAsync(provider, config.ChatBaseUrl, config.ChatApiKey, model, messages, 300, TimeSpan.FromSeconds(20), CancellationToken.None),
            text,
            ct);
    }

    /// <summary>
    /// Liefert die umgeschriebene Anfrage. Bei Fehlern (Ollama aus, Modell fehlt, zu langsam) wird geworfen –
    /// der Aufrufer sucht dann mit dem Originaltext weiter.
    /// </summary>
    public static Task<string> RewriteAsync(string url, string model, string text, CancellationToken ct)
        => RewriteWithAsync(
            "ollama|" + OllamaClient.NormalizeModel(model),
            messages => OllamaClient.ChatAsync(url, model, messages, 60, Timeout, CancellationToken.None),
            text,
            ct);

    /// <summary>Baut die Anfrage (Anweisung + Beispiele) und schickt sie an das übergebene Modell.</summary>
    internal static IReadOnlyList<(string Role, string Content)> BuildMessages(string text)
    {
        var messages = new List<(string Role, string Content)> { ("system", SystemPrompt) };
        foreach (var (u, a) in Examples)
        {
            messages.Add(("user", u));
            messages.Add(("assistant", a));
        }

        messages.Add(("user", text.Trim()));
        return messages;
    }

    private static Task<string> RewriteWithAsync(string backend, Func<IReadOnlyList<(string Role, string Content)>, Task<string>> ask, string text, CancellationToken ct)
    {
        var key = backend + "\n" + text.Trim().ToLowerInvariant();
        if (Cache.Count > CacheSize)
        {
            Cache.Clear();
        }

        var lazy = Cache.GetOrAdd(key, _ => new Lazy<Task<string>>(async () =>
        {
            var answer = await ask(BuildMessages(text)).ConfigureAwait(false);
            return Clean(answer);
        }));
        var task = lazy.Value;
        if (task.IsFaulted)
        {
            Cache.TryRemove(key, out _);
        }

        return task.WaitAsync(ct);
    }

    /// <summary>Entfernt Denk-Blöcke, Anführungszeichen und alles nach der ersten Zeile.</summary>
    internal static string Clean(string answer)
    {
        var s = ThinkBlock().Replace(answer ?? string.Empty, string.Empty).Trim();
        s = s.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault() ?? string.Empty;
        s = s.Trim().Trim('"', '\'', '„', '“', '”', '`', '«', '»').Trim();
        s = s.TrimStart('?').Trim();
        return s.Length > MaxLength ? s[..MaxLength] : s;
    }

    [GeneratedRegex(@"<think>.*?(</think>|$)", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex ThinkBlock();
}
