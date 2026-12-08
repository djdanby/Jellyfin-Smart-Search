using System;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;

namespace Jellyfin.Plugin.HashtagSearch;

/// <summary>
/// Hashtag-Suche: "#Action" in der Suchleiste durchsucht Genres und Tags.
/// Die eigentliche Arbeit macht <see cref="HashtagSearchProvider"/>, den Jellyfin automatisch findet.
/// </summary>
public class Plugin : BasePlugin<PluginConfiguration>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="Plugin"/> class.
    /// </summary>
    /// <param name="applicationPaths">Application paths.</param>
    /// <param name="xmlSerializer">XML serializer.</param>
    public Plugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer)
        : base(applicationPaths, xmlSerializer)
    {
    }

    /// <inheritdoc />
    public override string Name => "Hashtag Search";

    /// <inheritdoc />
    public override string Description => "Suchbegriffe mit # davor (z. B. #Action #Komödie) durchsuchen Genres und Tags.";

    /// <inheritdoc />
    public override Guid Id => Guid.Parse("fdd55f58-da0e-45a4-84ea-27ca5e8d5edb");
}

/// <summary>
/// Leere Konfiguration (das Plugin hat keine Einstellungen).
/// </summary>
public class PluginConfiguration : BasePluginConfiguration
{
}
