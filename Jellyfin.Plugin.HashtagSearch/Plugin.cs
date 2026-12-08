using System;
using MediaBrowser.Common.Plugins;

namespace Jellyfin.Plugin.HashtagSearch;

/// <summary>
/// Hashtag-Suche: "#Krieg" in der Suchleiste durchsucht nur die Tags.
/// Die eigentliche Arbeit macht <see cref="HashtagSearchProvider"/>, den Jellyfin automatisch findet.
/// </summary>
public class Plugin : BasePlugin
{
    /// <inheritdoc />
    public override string Name => "Hashtag Search";

    /// <inheritdoc />
    public override string Description => "Suchbegriffe mit # davor (z. B. #Krieg #Drama) durchsuchen nur die Tags.";

    /// <inheritdoc />
    public override Guid Id => Guid.Parse("fdd55f58-da0e-45a4-84ea-27ca5e8d5edb");
}
