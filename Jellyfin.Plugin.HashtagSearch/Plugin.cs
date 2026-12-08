using System;
using System.Collections.Generic;
using Jellyfin.Plugin.HashtagSearch.Configuration;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;

namespace Jellyfin.Plugin.HashtagSearch;

/// <summary>
/// Hashtag-Suche: "#Action" durchsucht Filme, "##Action" Serien (Genres und Tags).
/// Die eigentliche Arbeit macht <see cref="HashtagSearchProvider"/>, den Jellyfin automatisch findet.
/// </summary>
public class Plugin : BasePlugin<PluginConfiguration>, IHasWebPages
{
    /// <summary>
    /// Initializes a new instance of the <see cref="Plugin"/> class.
    /// </summary>
    /// <param name="applicationPaths">Application paths.</param>
    /// <param name="xmlSerializer">XML serializer.</param>
    public Plugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer)
        : base(applicationPaths, xmlSerializer)
    {
        Instance = this;
    }

    /// <summary>
    /// Gets the current plugin instance (für den Zugriff auf die Einstellungen).
    /// </summary>
    public static Plugin? Instance { get; private set; }

    /// <inheritdoc />
    public override string Name => "Hashtag Search";

    /// <inheritdoc />
    public override string Description => "#Begriff sucht in Filmen, ##Begriff in Serien (Genres und Tags).";

    /// <inheritdoc />
    public override Guid Id => Guid.Parse("fdd55f58-da0e-45a4-84ea-27ca5e8d5edb");

    /// <inheritdoc />
    public IEnumerable<PluginPageInfo> GetPages()
    {
        return
        [
            new PluginPageInfo
            {
                Name = Name,
                EmbeddedResourcePath = GetType().Namespace + ".Configuration.configPage.html",
            },
        ];
    }
}
