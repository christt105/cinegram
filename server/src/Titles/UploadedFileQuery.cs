using System.Text.Json.Serialization;

namespace Cinegram.Titles;

/// <summary>
/// A Jellyfin file the title page asks about: its file name and, when known, its size in bytes,
/// the path Jellyfin reports for it and, for an episode, its season and episode numbers.
/// </summary>
public sealed record UploadedFileQuery(
    [property: JsonPropertyName("name")] string? Name,
    [property: JsonPropertyName("size")] long? Size,
    [property: JsonPropertyName("path")] string? Path = null,
    [property: JsonPropertyName("season")] int? Season = null,
    [property: JsonPropertyName("episode")] int? Episode = null);
