using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data.Enums;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.SmartSearch.Semantic;

/// <summary>
/// Der Bedeutungs-Index: pro Film/Serie ein Vektor aus Titel, Genres, Tags, Darstellern, Regie und Inhaltsangabe.
/// Liegt als Datei im Datenordner des Plugins und wird nur für geänderte Titel neu berechnet.
/// </summary>
internal static class SemanticIndex
{
    private const int BatchSize = 16;
    private const int MaxTextLength = 2000;
    private const int QueryCacheSize = 64;

    private static readonly SemaphoreSlim BuildLock = new(1, 1);
    private static readonly object FileLock = new();
    private static readonly ConcurrentDictionary<string, Lazy<Task<float[]>>> QueryCache = new();
    private static IndexData? _data;

    /// <summary>Gets a value indicating whether gerade ein Index-Lauf läuft.</summary>
    public static bool Running { get; private set; }

    /// <summary>Gets the progress of the current run (0–100).</summary>
    public static double Progress { get; private set; }

    /// <summary>Gets the current step ("model", "index", "done", "error").</summary>
    public static string Step { get; private set; } = string.Empty;

    /// <summary>Gets the last error message, if any.</summary>
    public static string? LastError { get; private set; }

    private static string FilePath
        => Path.Combine(Plugin.Instance?.DataFolderPath ?? Path.GetTempPath(), "semantic-index.json");

    /// <summary>Gets the loaded index (lazy).</summary>
    public static IndexData Data
    {
        get
        {
            lock (FileLock)
            {
                return _data ??= Load();
            }
        }
    }

    /// <summary>Text, der für einen Titel ausgewertet wird.</summary>
    public static string BuildText(BaseItem item, ILibraryManager? libraryManager = null)
    {
        var sb = new StringBuilder();
        sb.Append(item.Name);
        if (item.ProductionYear is { } y)
        {
            sb.Append(" (").Append(y).Append(')');
        }

        sb.Append(item is MediaBrowser.Controller.Entities.TV.Series ? ". Serie." : ". Film.");
        if (!string.IsNullOrWhiteSpace(item.OriginalTitle) && !string.Equals(item.OriginalTitle, item.Name, StringComparison.OrdinalIgnoreCase))
        {
            sb.Append(" Originaltitel: ").Append(item.OriginalTitle).Append('.');
        }

        if (item.Genres is { Length: > 0 } g)
        {
            sb.Append(" Genres: ").Append(string.Join(", ", g)).Append('.');
        }

        if (item.Tags is { Length: > 0 } t)
        {
            sb.Append(" Schlagwörter: ").Append(string.Join(", ", t.Take(30))).Append('.');
        }

        // Hauptdarsteller (mit Rolle) und Regie, damit "?Film mit Kevin James" funktioniert.
        if (libraryManager is not null)
        {
            try
            {
                var people = libraryManager.GetPeople(item);
                var actors = people
                    .Where(p => p.Type == PersonKind.Actor && !string.IsNullOrWhiteSpace(p.Name))
                    .OrderBy(p => p.SortOrder ?? int.MaxValue)
                    .Take(8)
                    .Select(p => string.IsNullOrWhiteSpace(p.Role) ? p.Name : p.Name + " (als " + p.Role + ")")
                    .ToList();
                if (actors.Count > 0)
                {
                    sb.Append(" Darsteller / Schauspieler: ").Append(string.Join(", ", actors)).Append('.');
                }

                var directors = people
                    .Where(p => p.Type == PersonKind.Director && !string.IsNullOrWhiteSpace(p.Name))
                    .Select(p => p.Name)
                    .Distinct()
                    .Take(3)
                    .ToList();
                if (directors.Count > 0)
                {
                    sb.Append(" Regie: ").Append(string.Join(", ", directors)).Append('.');
                }
            }
            catch (Exception)
            {
                // Ohne Personen weitermachen.
            }
        }

        if (item.Tagline is { Length: > 0 } tl)
        {
            sb.Append(' ').Append(tl);
        }

        if (!string.IsNullOrWhiteSpace(item.Overview))
        {
            sb.Append(' ').Append(item.Overview);
        }

        var text = sb.ToString();
        return text.Length > MaxTextLength ? text[..MaxTextLength] : text;
    }

    /// <summary>Baut den Index auf bzw. aktualisiert ihn (lädt das Modell bei Bedarf herunter).</summary>
    public static async Task BuildAsync(ILibraryManager libraryManager, ILogger logger, IProgress<double>? progress, CancellationToken ct)
    {
        var config = Plugin.Instance?.Configuration;
        if (config is null || !(config.EnableSemantic || config.EnableQueryRewrite))
        {
            return;
        }

        if (!await BuildLock.WaitAsync(0, ct).ConfigureAwait(false))
        {
            return; // läuft schon
        }

        var url = config.OllamaUrl;
        var model = string.IsNullOrWhiteSpace(config.OllamaModel) ? "bge-m3" : config.OllamaModel.Trim();
        Running = true;
        Progress = 0;
        LastError = null;
        try
        {
            // Nur Online-Sprachmodell gewählt: weder Index noch Ollama nötig.
            if (!config.EnableSemantic && OnlineChatClient.IsOnline(config.ChatProvider))
            {
                Step = "done";
                Progress = 100;
                progress?.Report(100);
                return;
            }

            Step = "model";
            await OllamaClient.GetVersionAsync(url, ct).ConfigureAwait(false);

            // Sprachmodell zum Umschreiben der Suche (optional): fehlt es, ebenfalls herunterladen.
            if (config.EnableQueryRewrite && !OnlineChatClient.IsOnline(config.ChatProvider))
            {
                var chatModel = QueryRewriter.ModelOrDefault(config.OllamaChatModel);
                try
                {
                    if (!await OllamaClient.HasModelAsync(url, chatModel, ct).ConfigureAwait(false))
                    {
                        logger.LogInformation("Jellyfin Smart Search: lade Sprachmodell {Model} in Ollama herunter", chatModel);
                        Progress = 0;
                        await OllamaClient.PullAsync(url, chatModel, (p, _) => Progress = Math.Round(p * 100, 1), ct).ConfigureAwait(false);
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // Ohne Sprachmodell funktioniert die Suche trotzdem, nur ohne Umschreiben.
                    logger.LogWarning(ex, "Jellyfin Smart Search: Sprachmodell {Model} konnte nicht geladen werden", chatModel);
                }
            }

            // Nur Sprachmodell gewählt: kein Index nötig.
            if (!config.EnableSemantic)
            {
                Step = "done";
                Progress = 100;
                progress?.Report(100);
                return;
            }

            if (!await OllamaClient.HasModelAsync(url, model, ct).ConfigureAwait(false))
            {
                logger.LogInformation("Jellyfin Smart Search: lade Modell {Model} in Ollama herunter", model);
                await OllamaClient.PullAsync(
                    url,
                    model,
                    (p, _) =>
                    {
                        Progress = Math.Round(p * 100, 1);
                        progress?.Report(p * 20);
                    },
                    ct).ConfigureAwait(false);
            }

            Step = "index";
            Progress = 0;
            var items = libraryManager.GetItemList(new InternalItemsQuery
            {
                IncludeItemTypes = [BaseItemKind.Movie, BaseItemKind.Series],
                Recursive = true,
                IsVirtualItem = false,
            });

            var old = Data;
            var sameModel = string.Equals(OllamaClient.NormalizeModel(old.Model), OllamaClient.NormalizeModel(model), StringComparison.Ordinal);
            var entries = new Dictionary<Guid, IndexEntry>();
            var todo = new List<(BaseItem Item, string Text, string Hash)>();
            foreach (var item in items)
            {
                var text = BuildText(item, libraryManager);
                var hash = Hash(text);
                if (sameModel && old.Entries.TryGetValue(item.Id, out var e) && e.Hash == hash)
                {
                    entries[item.Id] = e;
                }
                else
                {
                    todo.Add((item, text, hash));
                }
            }

            logger.LogInformation("Jellyfin Smart Search: Bedeutungs-Index – {Todo} von {Total} Titeln werden neu ausgewertet", todo.Count, items.Count);
            for (var i = 0; i < todo.Count; i += BatchSize)
            {
                ct.ThrowIfCancellationRequested();
                var batch = todo.Skip(i).Take(BatchSize).ToList();
                var vectors = await OllamaClient.EmbedAsync(url, model, batch.Select(b => OllamaClient.DocumentText(model, b.Text)).ToList(), ct).ConfigureAwait(false);
                for (var j = 0; j < batch.Count; j++)
                {
                    entries[batch[j].Item.Id] = new IndexEntry(batch[j].Hash, vectors[j]);
                }

                var p = (double)Math.Min(i + BatchSize, todo.Count) / Math.Max(1, todo.Count);
                Progress = Math.Round(p * 100, 1);
                progress?.Report(20 + (p * 80));

                // Zwischendurch speichern, damit ein Abbruch nicht alles verwirft.
                if ((i / BatchSize) % 10 == 9)
                {
                    Save(new IndexData(model, DateTime.UtcNow, new Dictionary<Guid, IndexEntry>(entries)));
                }
            }

            Save(new IndexData(model, DateTime.UtcNow, entries));
            QueryCache.Clear();
            Step = "done";
            Progress = 100;
            progress?.Report(100);
            logger.LogInformation("Jellyfin Smart Search: Bedeutungs-Index fertig, {Count} Titel", entries.Count);
        }
        catch (OperationCanceledException)
        {
            Step = "error";
            LastError = "abgebrochen";
            throw;
        }
        catch (Exception ex)
        {
            Step = "error";
            LastError = ex.Message;
            logger.LogError(ex, "Jellyfin Smart Search: Bedeutungs-Index fehlgeschlagen");
            throw;
        }
        finally
        {
            Running = false;
            BuildLock.Release();
        }
    }

    /// <summary>Vektor für eine Suchanfrage (mit kleinem Zwischenspeicher, weil Jellyfin pro Bereich einzeln fragt).</summary>
    public static Task<float[]> QueryVectorAsync(string url, string model, string text, CancellationToken ct)
    {
        var key = OllamaClient.NormalizeModel(model) + "\n" + text.Trim().ToLowerInvariant();
        if (QueryCache.Count > QueryCacheSize)
        {
            QueryCache.Clear();
        }

        var lazy = QueryCache.GetOrAdd(key, _ => new Lazy<Task<float[]>>(async () =>
        {
            var v = await OllamaClient.EmbedAsync(url, model, [OllamaClient.QueryText(model, text)], CancellationToken.None).ConfigureAwait(false);
            return v[0];
        }));
        var task = lazy.Value;
        if (task.IsFaulted)
        {
            QueryCache.TryRemove(key, out _);
        }

        return task.WaitAsync(ct);
    }

    /// <summary>Ähnlichkeit zweier normalisierter Vektoren.</summary>
    public static float Similarity(float[] a, float[] b)
    {
        if (a.Length != b.Length)
        {
            return 0;
        }

        float sum = 0;
        for (var i = 0; i < a.Length; i++)
        {
            sum += a[i] * b[i];
        }

        return sum;
    }

    private static string Hash(string text)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16];

    /// <summary>
    /// Übernimmt einen vorhandenen Index aus einem Plugin-Ordner unter dem alten Namen (Hashtag Search),
    /// damit nach dem Umbenennen nicht alles neu berechnet werden muss.
    /// </summary>
    private static void MigrateOldIndex()
    {
        try
        {
            var dataDir = Path.GetDirectoryName(FilePath);
            var parent = dataDir is null ? null : Path.GetDirectoryName(dataDir);
            if (parent is null || !Directory.Exists(parent))
            {
                return;
            }

            var old = Directory.EnumerateDirectories(parent)
                .Where(d =>
                {
                    var n = Path.GetFileName(d);
                    return n.StartsWith("HashtagSearch", StringComparison.OrdinalIgnoreCase)
                        || n.StartsWith("Jellyfin.Plugin.HashtagSearch", StringComparison.OrdinalIgnoreCase);
                })
                .Select(d => Path.Combine(d, "semantic-index.json"))
                .Where(File.Exists)
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .FirstOrDefault();
            if (old is not null)
            {
                Directory.CreateDirectory(dataDir!);
                File.Copy(old, FilePath);
            }
        }
        catch (Exception)
        {
            // Dann wird der Index eben neu aufgebaut.
        }
    }

    private static IndexData Load()
    {
        try
        {
            if (!File.Exists(FilePath))
            {
                MigrateOldIndex();
            }

            if (File.Exists(FilePath))
            {
                var dto = JsonSerializer.Deserialize<IndexFile>(File.ReadAllText(FilePath));
                if (dto is not null)
                {
                    var entries = new Dictionary<Guid, IndexEntry>();
                    foreach (var e in dto.Entries ?? [])
                    {
                        var bytes = Convert.FromBase64String(e.V);
                        var v = new float[bytes.Length / 4];
                        Buffer.BlockCopy(bytes, 0, v, 0, v.Length * 4);
                        entries[e.Id] = new IndexEntry(e.H, v);
                    }

                    return new IndexData(dto.Model ?? string.Empty, dto.Updated, entries);
                }
            }
        }
        catch (Exception)
        {
            // Defekte Datei: neu aufbauen.
        }

        return new IndexData(string.Empty, DateTime.MinValue, new Dictionary<Guid, IndexEntry>());
    }

    private static void Save(IndexData data)
    {
        var dto = new IndexFile
        {
            Model = data.Model,
            Updated = data.Updated,
            Entries = data.Entries.Select(kv =>
            {
                var bytes = new byte[kv.Value.Vector.Length * 4];
                Buffer.BlockCopy(kv.Value.Vector, 0, bytes, 0, bytes.Length);
                return new IndexFileEntry { Id = kv.Key, H = kv.Value.Hash, V = Convert.ToBase64String(bytes) };
            }).ToList(),
        };
        lock (FileLock)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(dto));
            File.Move(tmp, FilePath, true);
            _data = data;
        }
    }

    /// <summary>Ein Eintrag: Prüfsumme des Textes und Vektor.</summary>
    internal sealed record IndexEntry(string Hash, float[] Vector);

    /// <summary>Der ganze Index.</summary>
    internal sealed record IndexData(string Model, DateTime Updated, IReadOnlyDictionary<Guid, IndexEntry> Entries);

    private sealed class IndexFile
    {
        public string? Model { get; set; }

        public DateTime Updated { get; set; }

        public List<IndexFileEntry>? Entries { get; set; }
    }

    private sealed class IndexFileEntry
    {
        public Guid Id { get; set; }

        public string H { get; set; } = string.Empty;

        public string V { get; set; } = string.Empty;
    }
}
