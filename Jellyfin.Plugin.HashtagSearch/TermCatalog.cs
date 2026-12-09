using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Jellyfin.Plugin.HashtagSearch;

/// <summary>
/// Begriffe, Synonyme und Spezialfilter der Hashtag-Suche.
/// </summary>
internal static class TermCatalog
{
    /// <summary>
    /// Synonym-Gruppen: alle Begriffe einer Zeile gelten als gleich.
    /// Grundlage: offizielle TMDB-Genres (Filme + Serien, deutsch + englisch) plus gängige IMDb-Genres
    /// und übliche Kurzformen.
    /// </summary>
    internal static readonly string[][] AliasGroups =
    [
        ["Action"],
        ["Abenteuer", "Adventure"],
        ["Animation", "Animiert", "Zeichentrick", "Trickfilm", "Anime"],
        ["Komödie", "Komodie", "Comedy", "Lustig"],
        ["Krimi", "Crime", "Verbrechen"],
        ["Dokumentarfilm", "Documentary", "Doku", "Dokumentation", "Dokumentarisch"],
        ["Drama"],
        ["Familie", "Family", "Familienfilm"],
        ["Fantasy", "Fantasie"],
        ["Historie", "History", "Geschichte", "Historisch", "Historienfilm"],
        ["Horror", "Grusel"],
        ["Musik", "Music"],
        ["Musical"],
        ["Mystery"],
        ["Liebesfilm", "Romance", "Romantik", "Romantisch", "Liebe"],
        ["Science Fiction", "Sci-Fi", "SciFi", "SF", "Science-Fiction"],
        ["TV-Film", "TV Movie", "Fernsehfilm"],
        ["Thriller"],
        ["Kriegsfilm", "War", "Krieg"],
        ["Western"],
        ["Kids", "Kinder", "Kinderfilm"],
        ["News", "Nachrichten"],
        ["Reality", "Reality-TV"],
        ["Soap", "Seifenoper"],
        ["Talk", "Talkshow"],
        ["Politik", "Politics"],
        ["Biografie", "Biographie", "Biography", "Biopic"],
        ["Sport"],
        ["Film-Noir", "Noir"],
        ["Kurzfilm", "Short"],
        ["Game-Show", "Spielshow", "Quizshow"],
        ["Superheld", "Superhelden", "Superhero"],
    ];

    /// <summary>
    /// Spezialfilter (keine Genres/Tags), wie sie in Vorschlägen und auf der Einstellungsseite erscheinen.
    /// </summary>
    internal static readonly string[] SpecialFilterNames =
    [
        "FSK0", "FSK6", "FSK12", "FSK16", "FSK18",
        "4K", "FullHD", "HD", "SD",
        "Gesehen", "Ungesehen",
        "Favorit",
        "Neu",
        "70er", "80er", "90er", "2000er", "2010er", "2020er",
        "Sterne>7", "Sterne<5",
    ];

    private static readonly char[] PartSeparators = ['&', '/', ',', '+', ';', '|'];

    /// <summary>
    /// Vereinheitlicht einen Begriff: klein, Umlaute ausgeschrieben, nur Buchstaben und Ziffern.
    /// "Sci-Fi" → "scifi", "Komödie" → "komoedie".
    /// </summary>
    /// <param name="value">Der Begriff.</param>
    /// <returns>Der vereinheitlichte Begriff.</returns>
    internal static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var sb = new StringBuilder(value.Length + 4);
        foreach (var c in value.ToLowerInvariant())
        {
            switch (c)
            {
                case 'ä': sb.Append("ae"); break;
                case 'ö': sb.Append("oe"); break;
                case 'ü': sb.Append("ue"); break;
                case 'ß': sb.Append("ss"); break;
                default:
                    if (char.IsLetterOrDigit(c))
                    {
                        sb.Append(c);
                    }

                    break;
            }
        }

        return sb.ToString();
    }

    /// <summary>
    /// Liest eigene Begriffe aus den Einstellungen: eine Gruppe pro Zeile, "Begriff = Synonym, Synonym".
    /// Erlaubte Trenner: "=", ",", ";", "|". Zeilen mit "//" am Anfang sind Kommentare.
    /// </summary>
    /// <param name="text">Der Text aus den Einstellungen.</param>
    /// <returns>Die Gruppen.</returns>
    internal static List<string[]> ParseCustomTerms(string? text)
    {
        var result = new List<string[]>();
        if (string.IsNullOrWhiteSpace(text))
        {
            return result;
        }

        foreach (var rawLine in text.Split('\n'))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith("//", StringComparison.Ordinal))
            {
                continue;
            }

            var words = line
                .Split(['=', ',', ';', '|'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(w => w.TrimStart('#').Trim())
                .Where(w => w.Length > 0)
                .ToArray();
            if (words.Length > 0)
            {
                result.Add(words);
            }
        }

        return result;
    }

    /// <summary>
    /// Liest eigene Tags aus den Einstellungen: "Name|Art|Wert1;Wert2" pro Zeile.
    /// </summary>
    /// <param name="text">Der Text aus den Einstellungen.</param>
    /// <returns>Die eigenen Tags.</returns>
    internal static List<CustomLink> ParseCustomLinks(string? text)
    {
        var result = new List<CustomLink>();
        if (string.IsNullOrWhiteSpace(text))
        {
            return result;
        }

        foreach (var rawLine in text.Split('\n'))
        {
            var parts = rawLine.Split('|');
            if (parts.Length < 3)
            {
                continue;
            }

            var name = parts[0].Trim().TrimStart('#').Trim();
            var kind = parts[1].Trim().ToLowerInvariant() switch
            {
                "person" or "schauspieler" or "people" => CustomLinkKind.Person,
                "collection" or "filmreihe" or "boxset" or "sammlung" => CustomLinkKind.Collection,
                "title" or "titel" => CustomLinkKind.Title,
                _ => (CustomLinkKind?)null,
            };
            var values = parts[2]
                .Split([';', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(v => v.Length > 0)
                .ToArray();
            if (name.Length > 0 && kind is not null && values.Length > 0)
            {
                result.Add(new CustomLink(name, kind.Value, values));
            }
        }

        return result;
    }

    /// <summary>
    /// Alle eigenen Tags laut Einstellungen.
    /// </summary>
    /// <returns>Die eigenen Tags.</returns>
    internal static List<CustomLink> ActiveLinks() => ParseCustomLinks(SafeConfig()?.CustomLinks);

    /// <summary>
    /// Alle aktiven Synonym-Gruppen laut Einstellungen.
    /// </summary>
    /// <returns>Die Gruppen.</returns>
    internal static List<string[]> ActiveGroups()
    {
        var config = SafeConfig();
        var groups = new List<string[]>();
        if (config?.UseBuiltInTerms ?? true)
        {
            groups.AddRange(AliasGroups);
        }

        groups.AddRange(ParseCustomTerms(config?.CustomTerms));
        return groups;
    }

    /// <summary>
    /// Die Einstellungen, oder null, falls sie nicht geladen werden können.
    /// </summary>
    /// <returns>Die Einstellungen oder null.</returns>
    internal static Configuration.PluginConfiguration? SafeConfig()
    {
        try
        {
            return Plugin.Instance?.Configuration;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// Baut aus den Gruppen eine Nachschlagetabelle: vereinheitlichter Begriff → alle gleichwertigen Begriffe.
    /// </summary>
    /// <param name="groups">Die Gruppen.</param>
    /// <returns>Die Tabelle.</returns>
    internal static Dictionary<string, HashSet<string>> BuildAliasLookup(IEnumerable<string[]> groups)
    {
        var lookup = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var group in groups)
        {
            var set = group.Select(Normalize).Where(s => s.Length > 0).ToHashSet(StringComparer.Ordinal);
            foreach (var key in set)
            {
                if (lookup.TryGetValue(key, out var existing))
                {
                    existing.UnionWith(set);
                }
                else
                {
                    lookup[key] = new HashSet<string>(set, StringComparer.Ordinal);
                }
            }
        }

        return lookup;
    }

    /// <summary>
    /// Alle Schreibweisen, die für einen Suchbegriff als Treffer zählen.
    /// </summary>
    /// <param name="term">Der Suchbegriff.</param>
    /// <param name="aliasLookup">Die Synonym-Tabelle.</param>
    /// <returns>Die vereinheitlichten Schreibweisen.</returns>
    internal static HashSet<string> Expand(string term, Dictionary<string, HashSet<string>> aliasLookup)
    {
        var norm = Normalize(term);
        var result = new HashSet<string>(StringComparer.Ordinal) { norm };
        if (aliasLookup.TryGetValue(norm, out var aliases))
        {
            result.UnionWith(aliases);
        }

        return result;
    }

    /// <summary>
    /// Ein Genre/Tag als Vergleichswerte: der ganze Name und seine Teile.
    /// "Sci-Fi &amp; Fantasy" → "scififantasy", "scifi", "fantasy".
    /// </summary>
    /// <param name="value">Genre oder Tag.</param>
    /// <returns>Die Vergleichswerte.</returns>
    internal static IEnumerable<string> ValueKeys(string value)
    {
        yield return Normalize(value);

        var spaced = value.Replace(" und ", "&", StringComparison.OrdinalIgnoreCase)
            .Replace(" and ", "&", StringComparison.OrdinalIgnoreCase);
        var parts = spaced.Split(PartSeparators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length > 1)
        {
            foreach (var part in parts)
            {
                yield return Normalize(part);
            }
        }
    }
}

/// <summary>
/// Woran ein eigener Tag gebunden ist.
/// </summary>
internal enum CustomLinkKind
{
    /// <summary>Schauspieler/Regie/Mitwirkende.</summary>
    Person,

    /// <summary>Filmreihe (Jellyfin-Sammlung).</summary>
    Collection,

    /// <summary>Titel enthält.</summary>
    Title,
}

/// <summary>
/// Ein eigener Tag, z. B. "buddy" → Personen "Bud Spencer", "Terence Hill".
/// </summary>
/// <param name="Name">Name des Tags (ohne #).</param>
/// <param name="Kind">Art der Bindung.</param>
/// <param name="Values">Personen, Sammlungen oder Titelteile.</param>
internal sealed record CustomLink(string Name, CustomLinkKind Kind, string[] Values);
