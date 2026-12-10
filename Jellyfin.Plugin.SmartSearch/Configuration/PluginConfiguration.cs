using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.SmartSearch.Configuration;

/// <summary>
/// Einstellungen von Jellyfin Smart Search.
/// </summary>
public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>
    /// Gets or sets a value indicating whether the built-in TMDB/IMDb terms are used.
    /// </summary>
    public bool UseBuiltInTerms { get; set; } = true;

    /// <summary>
    /// Gets or sets the custom terms, one group per line:
    /// "Begriff = Synonym, Synonym". Alle Wörter einer Zeile gelten als gleich.
    /// </summary>
    public string CustomTerms { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets a value indicating whether suggestions are shown while typing #Begriffe.
    /// </summary>
    public bool EnableSuggestions { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether #-Suchergebnisse als Raster (statt einer Zeile) angezeigt werden.
    /// </summary>
    public bool EnableGrid { get; set; } = true;

    /// <summary>
    /// Gets or sets the number of covers per row in the grid.
    /// </summary>
    public int GridColumns { get; set; } = 10;

    /// <summary>
    /// Gets or sets a value indicating whether the help button (?) is shown next to the search field.
    /// </summary>
    public bool ShowHelpButton { get; set; } = true;

    /// <summary>
    /// Gets or sets the custom tags bound to people, collections or titles.
    /// One per line: "Name|Art|Wert1;Wert2" with Art = person, collection or title.
    /// </summary>
    public string CustomLinks { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the language of the settings page, the help and the suggestions (de, en, fr, ...).
    /// </summary>
    public string Language { get; set; } = "de";

    /// <summary>
    /// Gets or sets a value indicating whether the meaning-based search ("?Text") with Ollama is enabled.
    /// </summary>
    public bool EnableSemantic { get; set; }

    /// <summary>
    /// Gets or sets the address of the Ollama server.
    /// </summary>
    public string OllamaUrl { get; set; } = "http://localhost:11434";

    /// <summary>
    /// Gets or sets the embedding model used by Ollama.
    /// </summary>
    public string OllamaModel { get; set; } = "bge-m3";

    /// <summary>
    /// Gets or sets a value indicating whether a ?-search is first rewritten by a small language model
    /// (e.g. "actor from King of Queens" → "Kevin James").
    /// </summary>
    public bool EnableQueryRewrite { get; set; }

    /// <summary>
    /// Gets or sets the language model used to rewrite ?-searches.
    /// </summary>
    public string OllamaChatModel { get; set; } = "qwen2.5:3b";

    /// <summary>
    /// Gets or sets the provider of the language model: "ollama" (local, default) or an online provider
    /// ("openai", "anthropic", "gemini", "mistral", "openrouter", "custom").
    /// </summary>
    public string ChatProvider { get; set; } = "ollama";

    /// <summary>
    /// Gets or sets the API key of the online provider. Stays on the server.
    /// </summary>
    public string ChatApiKey { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the address of a custom (OpenAI-compatible) provider, e.g. https://example.com/v1.
    /// </summary>
    public string ChatBaseUrl { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the model of the online provider (empty = recommended model of the provider).
    /// </summary>
    public string ChatModel { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the maximum number of results of a ?-search.
    /// </summary>
    public int SemanticMaxResults { get; set; } = 20;

    /// <summary>
    /// Gets or sets the ids of users (besides administrators) who may use the format and resolution search ("moderators"),
    /// comma separated.
    /// </summary>
    public string ModeratorUserIds { get; set; } = string.Empty;
}
