using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Jellyfin.Plugin.HashtagSearch.Semantic;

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

    /// <summary>
    /// Liefert die umgeschriebene Anfrage. Bei Fehlern (Ollama aus, Modell fehlt, zu langsam) wird geworfen –
    /// der Aufrufer sucht dann mit dem Originaltext weiter.
    /// </summary>
    public static Task<string> RewriteAsync(string url, string model, string text, CancellationToken ct)
    {
        var key = OllamaClient.NormalizeModel(model) + "\n" + text.Trim().ToLowerInvariant();
        if (Cache.Count > CacheSize)
        {
            Cache.Clear();
        }

        var lazy = Cache.GetOrAdd(key, _ => new Lazy<Task<string>>(async () =>
        {
            var messages = new List<(string Role, string Content)> { ("system", SystemPrompt) };
            foreach (var (u, a) in Examples)
            {
                messages.Add(("user", u));
                messages.Add(("assistant", a));
            }

            messages.Add(("user", text.Trim()));
            var answer = await OllamaClient.ChatAsync(url, model, messages, 60, Timeout, CancellationToken.None).ConfigureAwait(false);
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
