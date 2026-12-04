using System.Text.Json.Serialization;

namespace Cinegram.Versions;

/// <summary>
/// One version of a season: the collections sharing a technical tuple (quality, codec, audio and
/// subtitle languages) or the same hand-written <c>notes</c>, or a single season pack.
/// <see cref="SizeBytes"/> counts the collections a download takes, duplicates left out.
/// </summary>
public sealed record SeriesVersion(
    string Key,
    string Label,
    bool Manual,
    string Kind,
    string? Quality,
    string? Codec,
    string? AudioLanguages,
    string? SubtitleLanguages,
    IReadOnlyList<int> Episodes,
    long SizeBytes,
    IReadOnlyList<int> CollectionIds,
    IReadOnlyList<int> DuplicateIds,
    int DuplicateCount,
    IReadOnlyList<VersionCollection> Collections)
{
    public const string EpisodesKind = "episodes";
    public const string PackKind = "pack";

    [JsonIgnore]
    public bool IsPack => Kind == PackKind;

    /// <summary>The collections a download of the given episode takes from this version.</summary>
    public IEnumerable<VersionCollection> Downloads(int? episodeNumber) =>
        Collections.Where(c => !c.Duplicate && c.EpisodeNumber == episodeNumber);
}
