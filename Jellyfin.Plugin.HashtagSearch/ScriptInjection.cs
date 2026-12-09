using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.HashtagSearch;

/// <summary>
/// Registriert die Vorschlags-Funktion bei Jellyfin.
/// </summary>
public class PluginServiceRegistrator : IPluginServiceRegistrator
{
    /// <inheritdoc />
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        serviceCollection.AddTransient<IStartupFilter, HashtagSearchStartupFilter>();
        serviceCollection.AddHostedService<Semantic.SemanticAutoStart>();
    }
}

/// <summary>
/// Hängt die Middleware vorne in die Jellyfin-Pipeline.
/// </summary>
public class HashtagSearchStartupFilter : IStartupFilter
{
    /// <inheritdoc />
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
        => app =>
        {
            app.UseMiddleware<HashtagSearchScriptMiddleware>();
            next(app);
        };
}

/// <summary>
/// Fügt das Vorschlags-Script in die index.html von Jellyfin Web ein.
/// </summary>
public class HashtagSearchScriptMiddleware
{
    private const string Marker = "hashtagsearch-suggest-script";

    private static readonly Lazy<string> ScriptSource = new(LoadScript);

    private readonly RequestDelegate _next;

    /// <summary>
    /// Initializes a new instance of the <see cref="HashtagSearchScriptMiddleware"/> class.
    /// </summary>
    /// <param name="next">Next middleware.</param>
    public HashtagSearchScriptMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    /// <summary>
    /// Verarbeitet eine Anfrage.
    /// </summary>
    /// <param name="context">HTTP context.</param>
    /// <returns>Task.</returns>
    public async Task InvokeAsync(HttpContext context)
    {
        // Zuerst nur Pfad prüfen: alle anderen Anfragen (API, Bilder, ...) laufen unberührt durch.
        if (!HttpMethods.IsGet(context.Request.Method) || !IsIndexPath(context.Request.Path.Value) || !IsEnabled())
        {
            await _next(context).ConfigureAwait(false);
            return;
        }

        // Unkomprimiert und ohne 304 anfordern, damit das HTML bearbeitet werden kann.
        context.Request.Headers.Remove("Accept-Encoding");
        context.Request.Headers.Remove("If-None-Match");
        context.Request.Headers.Remove("If-Modified-Since");

        var original = context.Response.Body;
        await using var buffer = new MemoryStream();
        context.Response.Body = buffer;
        try
        {
            await _next(context).ConfigureAwait(false);
        }
        finally
        {
            context.Response.Body = original;
        }

        buffer.Position = 0;
        var contentType = context.Response.ContentType ?? string.Empty;
        var encoded = context.Response.Headers.ContainsKey("Content-Encoding");
        if (context.Response.StatusCode == StatusCodes.Status200OK
            && contentType.Contains("text/html", StringComparison.OrdinalIgnoreCase)
            && !encoded)
        {
            string html;
            using (var reader = new StreamReader(buffer, Encoding.UTF8, leaveOpen: true))
            {
                html = await reader.ReadToEndAsync().ConfigureAwait(false);
            }

            var headEnd = html.IndexOf("</head>", StringComparison.OrdinalIgnoreCase);
            if (headEnd >= 0 && !html.Contains(Marker, StringComparison.Ordinal))
            {
                try
                {
                    html = html.Insert(headEnd, BuildScriptTag());
                }
                catch (Exception)
                {
                    // Im Fehlerfall die Seite unverändert ausliefern – nie Jellyfin Web kaputtmachen.
                }
            }

            var bytes = Encoding.UTF8.GetBytes(html);
            context.Response.ContentLength = bytes.Length;
            context.Response.Headers.Remove("ETag");
            await original.WriteAsync(bytes).ConfigureAwait(false);
            return;
        }

        buffer.Position = 0;
        await buffer.CopyToAsync(original).ConfigureAwait(false);
    }

    private static bool IsEnabled()
    {
        try
        {
            if (!Plugin.IsActiveCopy)
            {
                return false;
            }

            var config = Plugin.Instance?.Configuration;
            return (config?.EnableSuggestions ?? true) || (config?.EnableGrid ?? true) || (config?.ShowHelpButton ?? true);
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static bool IsIndexPath(string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return false;
        }

        return path.EndsWith("/web/index.html", StringComparison.OrdinalIgnoreCase)
            || path.EndsWith("/web/", StringComparison.OrdinalIgnoreCase)
            || path.EndsWith("/web", StringComparison.OrdinalIgnoreCase);
    }

    private static string BuildScriptTag()
    {
        var groups = TermCatalog.ActiveGroups();
        var config = TermCatalog.SafeConfig();
        var data = new
        {
            terms = groups.SelectMany(g => g).Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
            links = TermCatalog.ActiveLinks().Select(l => l.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
            special = TermCatalog.SpecialFilterNames,
            suggest = config?.EnableSuggestions ?? true,
            grid = config?.EnableGrid ?? true,
            columns = Math.Clamp(config?.GridColumns ?? 10, 2, 20),
            help = config?.ShowHelpButton ?? true,
            lang = string.IsNullOrWhiteSpace(config?.Language) ? "de" : config!.Language,
            semantic = (config?.EnableSemantic ?? false) || (config?.EnableQueryRewrite ?? false),
            smart = config?.EnableQueryRewrite ?? false,

            // Für die Admin-/Moderatoren-Suche: wer darf (Admins prüft der Browser selbst) und welche Formate gibt es.
            mods = (config?.ModeratorUserIds ?? string.Empty)
                .Split([',', ';', ' ', '\n'], StringSplitOptions.RemoveEmptyEntries)
                .Select(x => Guid.TryParse(x, out var g) ? g.ToString("N") : null)
                .Where(x => x is not null)
                .ToArray(),
            formats = new
            {
                container = MediaFormats.All.Where(f => f.Cat == MediaFormats.Category.Container).Select(f => f.Name).ToArray(),
                video = MediaFormats.All.Where(f => f.Cat == MediaFormats.Category.Video).Select(f => f.Name).ToArray(),
                audio = MediaFormats.All.Where(f => f.Cat == MediaFormats.Category.Audio).Select(f => f.Name).ToArray(),
            },
        };

        // Standard-JSON maskiert < > &, daher sicher im <script>.
        var json = JsonSerializer.Serialize(data);
        return "<script id=\"" + Marker + "\">window.__hashtagSearchData=" + json + ";\n" + ScriptSource.Value + "</script>";
    }

    private static string LoadScript()
    {
        // Übersetzungen zuerst, dann die eigentliche Logik.
        return LoadResource("i18n.js") + "\n" + LoadResource("suggest.js");
    }

    private static string LoadResource(string fileName)
    {
        var asm = Assembly.GetExecutingAssembly();
        var name = asm.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith(fileName, StringComparison.OrdinalIgnoreCase));
        if (name is null)
        {
            return string.Empty;
        }

        using var stream = asm.GetManifestResourceStream(name);
        if (stream is null)
        {
            return string.Empty;
        }

        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd().Replace("</script", "<\\/script", StringComparison.OrdinalIgnoreCase);
    }
}
