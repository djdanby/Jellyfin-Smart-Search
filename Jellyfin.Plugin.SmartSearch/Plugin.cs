using System;
using System.Collections.Generic;
using System.Linq;
using Jellyfin.Plugin.SmartSearch.Configuration;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;

namespace Jellyfin.Plugin.SmartSearch;

/// <summary>
/// Jellyfin Smart Search: "#Action" durchsucht Filme, "##Action" Serien (Genres und Tags).
/// Die eigentliche Arbeit macht <see cref="SmartSearchProvider"/>, den Jellyfin automatisch findet.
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

    /// <summary>
    /// Gets a value indicating whether this is the newest loaded copy of the plugin.
    /// Jellyfin kann bei Neustarts über das Dashboard alte Versionen mitladen (gesperrte Dateien);
    /// dann arbeitet nur die neueste Kopie, alle älteren tun nichts.
    /// </summary>
    internal static bool IsActiveCopy
    {
        get
        {
            try
            {
                var own = typeof(Plugin).Assembly.GetName();
                var newest = AppDomain.CurrentDomain.GetAssemblies()
                    .Select(a => a.GetName())
                    .Where(n => string.Equals(n.Name, own.Name, StringComparison.Ordinal))
                    .Max(n => n.Version);
                return own.Version is null || newest is null || own.Version >= newest;
            }
            catch (Exception)
            {
                return true;
            }
        }
    }

    /// <summary>Dateiname der Einstellungen unter dem alten Namen (Hashtag Search, bis 1.9.9.3).</summary>
    internal const string OldConfigurationFileName = "Jellyfin.Plugin.HashtagSearch.xml";

    private bool _configMigrated;

    /// <summary>
    /// Gets the configuration file name. Beim ersten Zugriff werden die Einstellungen
    /// unter dem alten Namen (Hashtag Search) übernommen, damit nach dem Umbenennen nichts verloren geht.
    /// </summary>
    public override string ConfigurationFileName
    {
        get
        {
            var name = base.ConfigurationFileName;
            if (!_configMigrated)
            {
                _configMigrated = true;
                try
                {
                    var dir = ApplicationPaths.PluginConfigurationsPath;
                    var newPath = System.IO.Path.Combine(dir, name);
                    var oldPath = System.IO.Path.Combine(dir, OldConfigurationFileName);
                    if (!System.IO.File.Exists(newPath) && System.IO.File.Exists(oldPath))
                    {
                        System.IO.File.Copy(oldPath, newPath);
                    }
                }
                catch (Exception)
                {
                    // Ohne Übernahme starten die Einstellungen mit den Standardwerten.
                }
            }

            return name;
        }
    }

    /// <inheritdoc />
    public override string Name => "Jellyfin Smart Search";

    /// <inheritdoc />
    public override string Description => "⚠️ TESTPHASE – Fehler sind möglich. #Begriff sucht in Filmen, ##Begriff in Serien (Genres und Tags). Mit Ausschluss, ODER, Jahren, Spezialfiltern (FSK, 4K, Sterne …), eigenen Tags und anklickbaren Vorschlägen. ?Text sucht nach Bedeutung (KI, lokal mit Ollama) – auch nach Darstellern, optional mit Sprachmodell (Ollama oder Online-Anbieter wie OpenAI, Claude, Gemini) auch über Umwege („Darsteller aus King of Queens“). Admins/Moderatoren: Format- und Auflösungssuche.";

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
                DisplayName = "Jellyfin Smart Search",
                EmbeddedResourcePath = GetType().Namespace + ".Configuration.configPage.html",

                // Zusätzlich links im Dashboard-Menü anzeigen (Bereich „Plugins“).
                EnableInMainMenu = true,
                MenuIcon = "tag",
            },
        ];
    }
}
