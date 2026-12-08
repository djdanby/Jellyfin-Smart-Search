using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.HashtagSearch.Configuration;

/// <summary>
/// Einstellungen der Hashtag-Suche.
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
}
