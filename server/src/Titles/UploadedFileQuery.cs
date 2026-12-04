using System.Text.Json.Serialization;

namespace Cinegram.Titles;

/// <summary>A Jellyfin file the title page asks about: its file name and, when known, its size in bytes.</summary>
public sealed record UploadedFileQuery(
    [property: JsonPropertyName("name")] string? Name,
    [property: JsonPropertyName("size")] long? Size);
