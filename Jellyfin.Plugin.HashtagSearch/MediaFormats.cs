using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Model.Entities;

namespace Jellyfin.Plugin.HashtagSearch;

/// <summary>
/// Datei-, Video- und Tonformate für die Format-Suche (#mkv, #hevc, #dts …), nur für Admins/Moderatoren.
/// </summary>
internal static class MediaFormats
{
    /// <summary>Art eines Formats.</summary>
    internal enum Category
    {
        /// <summary>Dateiformat (Container/Endung).</summary>
        Container,

        /// <summary>Videoformat (Codec der Videospur).</summary>
        Video,

        /// <summary>Tonformat (Codec/Profil einer Tonspur).</summary>
        Audio,
    }

    /// <summary>Ein Format: Suchwörter (vereinheitlicht) und was dazu passt.</summary>
    /// <param name="Name">Anzeigename (für Vorschläge und Hilfe).</param>
    /// <param name="Cat">Art.</param>
    /// <param name="Keys">Suchwörter (vereinheitlicht, siehe <see cref="TermCatalog.Normalize"/>).</param>
    /// <param name="Match">Passende Werte (Endungen, Container- oder Codec-Namen, klein).</param>
    internal sealed record Format(string Name, Category Cat, string[] Keys, string[] Match);

    /// <summary>Alle bekannten Formate.</summary>
    internal static readonly Format[] All =
    [
        // Dateiformate
        new("mkv", Category.Container, ["mkv", "matroska"], ["mkv", "matroska"]),
        new("mp4", Category.Container, ["mp4"], ["mp4"]),
        new("m4v", Category.Container, ["m4v"], ["m4v"]),
        new("m2ts", Category.Container, ["m2ts", "mts", "bdav"], ["m2ts", "mts"]),
        new("ts", Category.Container, ["ts", "mpegts"], ["ts", "mpegts"]),
        new("avi", Category.Container, ["avi"], ["avi"]),
        new("mov", Category.Container, ["mov", "quicktime"], ["mov"]),
        new("wmv", Category.Container, ["wmv", "asf"], ["wmv", "asf"]),
        new("webm", Category.Container, ["webm"], ["webm"]),
        new("flv", Category.Container, ["flv"], ["flv"]),
        new("mpg", Category.Container, ["mpg", "mpeg"], ["mpg", "mpeg"]),
        new("vob", Category.Container, ["vob"], ["vob"]),
        new("iso", Category.Container, ["iso"], ["iso"]),
        new("ogv", Category.Container, ["ogv", "ogm", "ogg"], ["ogv", "ogm", "ogg"]),
        new("3gp", Category.Container, ["3gp"], ["3gp", "3g2"]),
        new("rmvb", Category.Container, ["rmvb", "rm", "realmedia"], ["rmvb", "rm"]),
        new("wtv", Category.Container, ["wtv"], ["wtv"]),
        new("mxf", Category.Container, ["mxf"], ["mxf"]),

        // Videoformate
        new("h264", Category.Video, ["h264", "avc", "x264"], ["h264", "avc"]),
        new("hevc", Category.Video, ["hevc", "h265", "x265"], ["hevc", "h265"]),
        new("av1", Category.Video, ["av1"], ["av1"]),
        new("vp9", Category.Video, ["vp9"], ["vp9"]),
        new("vp8", Category.Video, ["vp8"], ["vp8"]),
        new("mpeg2", Category.Video, ["mpeg2", "mpeg2video"], ["mpeg2video", "mpeg2"]),
        new("mpeg4", Category.Video, ["mpeg4", "xvid", "divx"], ["mpeg4", "xvid", "divx", "msmpeg4v3", "msmpeg4"]),
        new("vc1", Category.Video, ["vc1"], ["vc1", "wmv3"]),
        new("prores", Category.Video, ["prores"], ["prores"]),
        new("theora", Category.Video, ["theora"], ["theora"]),
        new("mjpeg", Category.Video, ["mjpeg"], ["mjpeg"]),

        // Tonformate (die Jellyfin abspielen kann)
        new("aac", Category.Audio, ["aac"], ["aac"]),
        new("mp3", Category.Audio, ["mp3"], ["mp3"]),
        new("mp2", Category.Audio, ["mp2"], ["mp2"]),
        new("ac3", Category.Audio, ["ac3", "dolbydigital", "dd"], ["ac3"]),
        new("eac3", Category.Audio, ["eac3", "ddplus", "ddp"], ["eac3"]),
        new("dts", Category.Audio, ["dts"], ["dts"]),
        new("dtshd", Category.Audio, ["dtshd", "dtshdma"], ["dts-hd"]),
        new("dtsx", Category.Audio, ["dtsx"], ["dts:x", "dts-x"]),
        new("truehd", Category.Audio, ["truehd"], ["truehd"]),
        new("atmos", Category.Audio, ["atmos", "dolbyatmos"], ["atmos"]),
        new("flac", Category.Audio, ["flac"], ["flac"]),
        new("opus", Category.Audio, ["opus"], ["opus"]),
        new("vorbis", Category.Audio, ["vorbis"], ["vorbis"]),
        new("pcm", Category.Audio, ["pcm", "lpcm"], ["pcm"]),
        new("alac", Category.Audio, ["alac"], ["alac"]),
        new("wma", Category.Audio, ["wma"], ["wma"]),
    ];

    private static readonly Dictionary<string, Format> ByKey = All
        .SelectMany(f => f.Keys.Select(k => (k, f)))
        .ToDictionary(x => x.k, x => x.f, StringComparer.Ordinal);

    /// <summary>Ist das (vereinheitlichte) Wort ein bekanntes Format?</summary>
    /// <param name="norm">Vereinheitlichtes Wort.</param>
    /// <returns>True, wenn bekannt.</returns>
    internal static bool IsKnown(string norm) => ByKey.ContainsKey(norm);

    /// <summary>Format zu einem Suchwort.</summary>
    /// <param name="text">Suchwort, z. B. "MKV" oder "H.265".</param>
    /// <returns>Das Format oder null.</returns>
    internal static Format? Find(string text) => ByKey.GetValueOrDefault(TermCatalog.Normalize(text));

    /// <summary>Passt ein Titel (mit seinen Spuren) zu einem Format?</summary>
    /// <param name="item">Film oder Folge.</param>
    /// <param name="streams">Seine Video- und Tonspuren.</param>
    /// <param name="format">Das gesuchte Format.</param>
    /// <returns>True, wenn passend.</returns>
    internal static bool Matches(BaseItem item, IReadOnlyList<MediaStream> streams, Format format)
    {
        switch (format.Cat)
        {
            case Category.Container:
            {
                var ext = Path.GetExtension(item.Path ?? string.Empty).TrimStart('.').ToLowerInvariant();
                if (format.Match.Contains(ext))
                {
                    return true;
                }

                if (format.Name == "iso" && item is Video { VideoType: VideoType.Iso })
                {
                    return true;
                }

                // Container wie "mov,mp4,m4a,3gp" nur nutzen, wenn die Endung nichts verrät.
                if (ext.Length == 0 && !string.IsNullOrEmpty(item.Container))
                {
                    return item.Container.ToLowerInvariant().Split(',').Any(c => format.Match.Contains(c.Trim()));
                }

                return false;
            }

            case Category.Video:
                return streams.Any(s => s.Type == MediaStreamType.Video
                    && s.Codec is { } c
                    && format.Match.Any(m => c.Equals(m, StringComparison.OrdinalIgnoreCase)));

            case Category.Audio:
                return streams.Any(s => s.Type == MediaStreamType.Audio && AudioMatches(s, format));

            default:
                return false;
        }
    }

    private static bool AudioMatches(MediaStream s, Format format)
    {
        var codec = (s.Codec ?? string.Empty).ToLowerInvariant();
        var profile = (s.Profile ?? string.Empty).ToLowerInvariant();
        var title = ((s.Title ?? string.Empty) + " " + (s.DisplayTitle ?? string.Empty)).ToLowerInvariant();

        return format.Name switch
        {
            "dtshd" => codec == "dts" && profile.Contains("dts-hd", StringComparison.Ordinal),
            "dtsx" => codec == "dts" && (profile.Contains("dts:x", StringComparison.Ordinal) || profile.Contains("dts-x", StringComparison.Ordinal) || title.Contains("dts:x", StringComparison.Ordinal)),
            "atmos" => profile.Contains("atmos", StringComparison.Ordinal) || title.Contains("atmos", StringComparison.Ordinal),
            "pcm" => codec.StartsWith("pcm", StringComparison.Ordinal),
            "wma" => codec.StartsWith("wma", StringComparison.Ordinal),
            "mp3" => codec is "mp3" or "mp3float",
            _ => format.Match.Contains(codec),
        };
    }
}
