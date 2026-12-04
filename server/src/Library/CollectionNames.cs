using System.Text.RegularExpressions;
using Cinegram.MediaFiles;

namespace Cinegram.Library;

/// <summary>
/// The collection name a Telegram file belongs under: its filename without the video extension or
/// the archive volume suffix (<c>.zip.001</c>, <c>_7z.002</c>, <c>.part3.rar</c>, <c>.r00</c>,
/// <c>.001</c>), so every volume of a set shares it and dots inside the title survive.
/// </summary>
public static partial class CollectionNames
{
    [GeneratedRegex(@"[._](?:zip|7z|rar|tar)\.\d{2,4}$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SplitArchive();

    [GeneratedRegex(@"\.part\d{1,4}\.rar$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RarPart();

    [GeneratedRegex(@"\.(?:r\d{2,3}|\d{3})$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NumberedVolume();

    [GeneratedRegex(@"\.(?:zip|7z|rar)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SingleArchive();

    /// <summary>A video's extension goes when the name or <paramref name="mimeType"/> says it is
    /// one; any other extension stays.</summary>
    public static string BaseName(string filename, string? mimeType = null)
    {
        foreach (var pattern in (Regex[])[SplitArchive(), RarPart(), NumberedVolume(), SingleArchive()])
        {
            var match = pattern.Match(filename);
            if (match.Success && match.Index > 0) return filename[..match.Index];
        }

        var dot = filename.LastIndexOf('.');
        var video = MediaLibrary.IsVideo(filename) || mimeType?.StartsWith("video/", StringComparison.OrdinalIgnoreCase) == true;
        return video && dot > 0 && filename.Length - dot <= 5 ? filename[..dot] : filename;
    }

    /// <summary>Whether the name is one volume of an archive, which other volumes can join.</summary>
    public static bool IsArchivePart(string filename) =>
        SplitArchive().IsMatch(filename) || RarPart().IsMatch(filename) || NumberedVolume().IsMatch(filename)
        || SingleArchive().IsMatch(filename);
}
