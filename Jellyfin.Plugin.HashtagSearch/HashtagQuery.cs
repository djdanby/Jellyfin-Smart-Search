using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Jellyfin.Plugin.HashtagSearch;

/// <summary>
/// Art eines Suchbausteins.
/// </summary>
internal enum TermKind
{
    /// <summary>Genre oder Tag (inkl. Synonyme).</summary>
    Tag,

    /// <summary>Altersfreigabe, z. B. #FSK12.</summary>
    Fsk,

    /// <summary>Auflösung 4K.</summary>
    Uhd,

    /// <summary>Auflösung 1080p.</summary>
    FullHd,

    /// <summary>Auflösung HD (720p und 1080p).</summary>
    Hd,

    /// <summary>Auflösung SD.</summary>
    Sd,

    /// <summary>Gesehen.</summary>
    Played,

    /// <summary>Nicht gesehen.</summary>
    Unplayed,

    /// <summary>Favorit.</summary>
    Favorite,

    /// <summary>In den letzten 30 Tagen hinzugekommen.</summary>
    New,

    /// <summary>Jahr oder Jahresbereich.</summary>
    Years,

    /// <summary>Bewertung (Sterne 0–10), z. B. #Sterne&lt;3.</summary>
    Rating,

    /// <summary>Dateiformat, Video- oder Tonformat, z. B. #mkv, #hevc, #dts (nur Admins/Moderatoren).</summary>
    Format,

    /// <summary>Auflösung (Bildhöhe), z. B. #&lt;720 oder #&gt;=1080 (nur Admins/Moderatoren).</summary>
    Height,
}

/// <summary>
/// Ein einzelner Suchbaustein, z. B. "Action", "FSK12" oder "1990-1999".
/// </summary>
/// <param name="Kind">Art.</param>
/// <param name="Text">Originaltext (für Tags).</param>
/// <param name="Number">Zahl (FSK-Alter).</param>
/// <param name="FromYear">Jahr von.</param>
/// <param name="ToYear">Jahr bis.</param>
/// <param name="Op">Vergleich für die Bewertung: "&lt;", "&lt;=", "&gt;", "&gt;=" oder "=".</param>
/// <param name="Value">Vergleichswert für die Bewertung.</param>
internal sealed record Term(TermKind Kind, string Text, int Number = 0, int FromYear = 0, int ToYear = 0, string Op = "", double Value = 0);

/// <summary>
/// Eine Gruppe von Alternativen ("#Action|#Thriller"), optional ausgeschlossen ("-#Horror").
/// </summary>
/// <param name="Negate">Ausschließen.</param>
/// <param name="Alternatives">Die Alternativen (ODER).</param>
internal sealed record TermGroup(bool Negate, IReadOnlyList<Term> Alternatives);

/// <summary>
/// Zerlegt die Eingabe der Suchleiste.
/// "#Action|#Thriller -#Horror 1990-1999" → Filme, (Action ODER Thriller) UND NICHT Horror, Jahre 1990–1999.
/// </summary>
internal sealed partial class HashtagQuery
{
    private HashtagQuery(bool series, IReadOnlyList<TermGroup> groups)
    {
        Series = series;
        Groups = groups;
    }

    /// <summary>Gets a value indicating whether Serien statt Filme gesucht werden ("##").</summary>
    public bool Series { get; }

    /// <summary>Gets the term groups (UND-verknüpft).</summary>
    public IReadOnlyList<TermGroup> Groups { get; }

    /// <summary>
    /// Zerlegt den Suchtext. Liefert null, wenn er nicht mit "#" oder "-#" beginnt.
    /// </summary>
    /// <param name="searchTerm">Der Suchtext.</param>
    /// <returns>Die zerlegte Suche oder null.</returns>
    public static HashtagQuery? Parse(string? searchTerm)
    {
        var text = searchTerm?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        var start = text.StartsWith('-') ? text[1..] : text;
        if (!start.StartsWith('#'))
        {
            return null;
        }

        var series = start.StartsWith("##", StringComparison.Ordinal);
        var groups = new List<TermGroup>();
        List<Term>? orGroup = null;
        var orNegate = false;

        foreach (Match m in SegmentRegex().Matches(text))
        {
            var negate = m.Groups["neg"].Value.Length > 0;
            var body = m.Groups["body"].Value.Trim();
            var continuesWithOr = m.Groups["or"].Value.Length > 0;

            // Jahreszahl am Ende abtrennen: "#Action 1990-1999" → Tag "Action" + Jahre.
            Term? yearTerm = null;
            var yearMatch = TrailingYearsRegex().Match(body);
            if (yearMatch.Success && yearMatch.Index > 0)
            {
                yearTerm = ParseYears(yearMatch.Value.Trim());
                body = body[..yearMatch.Index].Trim();
            }

            var terms = new List<Term>();
            if (body.Length > 0)
            {
                terms.Add(ParseTerm(body));
            }

            if (terms.Count > 0)
            {
                if (orGroup is null)
                {
                    orGroup = [];
                    orNegate = negate;
                }

                orGroup.AddRange(terms);

                if (!continuesWithOr)
                {
                    groups.Add(new TermGroup(orNegate, orGroup));
                    orGroup = null;
                }
            }

            if (yearTerm is not null)
            {
                if (orGroup is not null)
                {
                    groups.Add(new TermGroup(orNegate, orGroup));
                    orGroup = null;
                }

                groups.Add(new TermGroup(false, [yearTerm]));
            }
        }

        if (orGroup is { Count: > 0 })
        {
            groups.Add(new TermGroup(orNegate, orGroup));
        }

        return groups.Count == 0 ? null : new HashtagQuery(series, groups);
    }

    private static Term ParseTerm(string body)
    {
        var norm = TermCatalog.Normalize(body);

        var years = ParseYears(body);
        if (years is not null)
        {
            return years;
        }

        // "#<720", "#>=1080", "#>360p" → Bildhöhe (nur Admins/Moderatoren)
        var height = HeightRegex().Match(body.Trim());
        if (height.Success)
        {
            return new Term(TermKind.Height, body, Op: height.Groups[1].Value, Value: int.Parse(height.Groups[2].Value, CultureInfo.InvariantCulture));
        }

        // "#Sterne<3", "#Sterne >= 7,5", "#Stars>7", "#Bewertung<=4"
        var rating = RatingRegex().Match(body.Trim());
        if (rating.Success
            && double.TryParse(rating.Groups[2].Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var ratingValue))
        {
            return new Term(TermKind.Rating, body, Op: rating.Groups[1].Value, Value: ratingValue);
        }

        var fsk = FskRegex().Match(norm);
        if (fsk.Success)
        {
            return new Term(TermKind.Fsk, body, Number: int.Parse(fsk.Groups[2].Value, CultureInfo.InvariantCulture));
        }

        if (MediaFormats.IsKnown(norm))
        {
            return new Term(TermKind.Format, body);
        }

        return norm switch
        {
            "4k" or "uhd" or "2160p" => new Term(TermKind.Uhd, body),
            "fullhd" or "1080p" or "fhd" => new Term(TermKind.FullHd, body),
            "hd" or "720p" => new Term(TermKind.Hd, body),
            "sd" or "480p" or "576p" => new Term(TermKind.Sd, body),
            "gesehen" or "played" or "watched" => new Term(TermKind.Played, body),
            "ungesehen" or "unplayed" or "unwatched" or "neufuermich" => new Term(TermKind.Unplayed, body),
            "favorit" or "favoriten" or "favorite" or "favorites" or "fav" => new Term(TermKind.Favorite, body),
            "neu" or "new" or "neuhinzugefuegt" => new Term(TermKind.New, body),
            _ => new Term(TermKind.Tag, body),
        };
    }

    /// <summary>
    /// "1995", "1990-1999", "90er", "1990er", "80s" → Jahresbereich, sonst null.
    /// </summary>
    private static Term? ParseYears(string text)
    {
        var t = text.Trim().ToLowerInvariant().Replace(" ", string.Empty, StringComparison.Ordinal);

        var range = YearRangeRegex().Match(t);
        if (range.Success)
        {
            var from = int.Parse(range.Groups[1].Value, CultureInfo.InvariantCulture);
            var to = range.Groups[2].Success ? int.Parse(range.Groups[2].Value, CultureInfo.InvariantCulture) : from;
            if (from is >= 1880 and <= 2100 && to is >= 1880 and <= 2100)
            {
                return new Term(TermKind.Years, text, FromYear: Math.Min(from, to), ToYear: Math.Max(from, to));
            }
        }

        var decade = DecadeRegex().Match(t);
        if (decade.Success)
        {
            var n = int.Parse(decade.Groups[1].Value, CultureInfo.InvariantCulture);
            if (decade.Groups[1].Value.Length == 2)
            {
                n += n < 30 ? 2000 : 1900;
            }

            if (n % 10 == 0 && n is >= 1880 and <= 2100)
            {
                return new Term(TermKind.Years, text, FromYear: n, ToYear: n + 9);
            }
        }

        return null;
    }

    // Ein Baustein: optional "-", dann "#" oder "##", dann Text bis zum nächsten "#", "|" oder " -#".
    [GeneratedRegex(@"(?<neg>-?)##?(?<body>(?:(?!\s-#)[^#|])*)(?<or>\|?)")]
    private static partial Regex SegmentRegex();

    [GeneratedRegex(@"\s(\d{4}(\s*-\s*\d{4})?|\d{2,4}(er|s))\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex TrailingYearsRegex();

    [GeneratedRegex(@"^(\d{4})(?:-(\d{4}))?$")]
    private static partial Regex YearRangeRegex();

    [GeneratedRegex(@"^(\d{2}|\d{4})(er|s)$")]
    private static partial Regex DecadeRegex();

    [GeneratedRegex(@"^(fsk|ab|usk)(\d{1,2})$")]
    private static partial Regex FskRegex();

    [GeneratedRegex(@"^(?:sterne?|stars?|rating|bewertung|wertung)\s*(<=|>=|=<|=>|<|>|=)\s*(\d{1,2}(?:[.,]\d+)?)$", RegexOptions.IgnoreCase)]
    private static partial Regex RatingRegex();

    [GeneratedRegex(@"^(<=|>=|=<|=>|<|>|=)\s*(\d{3,4})\s*p?$", RegexOptions.IgnoreCase)]
    private static partial Regex HeightRegex();
}
