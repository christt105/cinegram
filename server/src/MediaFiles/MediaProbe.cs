using System.Text.Json;
using Cinegram.Infrastructure;
using Cinegram.Library;

namespace Cinegram.MediaFiles;

/// <summary>
/// Reads technical metadata from media files with ffprobe.
/// </summary>
public static class MediaProbe
{
    public record struct Summary(string? AudioLanguages, string? SubtitleLanguages);

    /// <summary>
    /// Pulls a collection-ready summary out of ffprobe's raw JSON: the distinct language
    /// tags of the audio and subtitle streams, normalized to the collection vocabulary (codes
    /// outside it are dropped). Null fields mean the file said nothing usable for that piece
    /// (no streams of that type, or none with a known "language"/"LANGUAGE" tag). Resolution is deliberately not extracted here:
    /// <see cref="Services.Catalog.UpdateCollectionAsync"/> derives quality and codec from the
    /// technical metadata itself, as long as the same change doesn't also set them.
    /// </summary>
    public static Summary Summarize(string ffprobeJson)
    {
        using var doc = JsonDocument.Parse(ffprobeJson);
        var streams = doc.RootElement.TryGetProperty("streams", out var s) ? s : default;

        return new Summary(
            JoinLanguages(streams, "audio"),
            JoinLanguages(streams, "subtitle"));
    }

    private static string? JoinLanguages(JsonElement streams, string codecType)
    {
        if (streams.ValueKind != JsonValueKind.Array) return null;

        var languages = streams.EnumerateArray()
            .Where(stream => GetString(stream, "codec_type") == codecType)
            .Select(stream => stream.TryGetProperty("tags", out var tags)
                ? GetString(tags, "language") ?? GetString(tags, "LANGUAGE")
                : null)
            .Where(lang => !string.IsNullOrWhiteSpace(lang))
            .Select(lang => lang!)
            .Distinct()
            .ToList();

        return CollectionMetadata.KnownLanguages(string.Join(",", languages));
    }

    private static string? GetString(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    /// <summary>How long ffprobe may take on one file before it is killed.</summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromMinutes(2);

    /// <summary>
    /// Runs ffprobe on a file and returns its raw JSON report (format + streams),
    /// which is what the catalogue stores as the collection's technical metadata.
    /// </summary>
    /// <param name="filePath">Path of the media file to inspect.</param>
    /// <param name="ct">Kills ffprobe when cancelled.</param>
    /// <returns>The ffprobe JSON output.</returns>
    /// <exception cref="Exception">Thrown when ffprobe cannot start or exits with an error.</exception>
    /// <exception cref="TimeoutException">Thrown when ffprobe runs longer than <see cref="Timeout"/>.</exception>
    public static Task<string> ReadMetadataAsync(string filePath, CancellationToken ct = default) =>
        ExternalTool.RunAsync("ffprobe",
            ["-v", "quiet", "-print_format", "json", "-show_format", "-show_streams", "-i", filePath],
            "probe", ct, Timeout);
}
