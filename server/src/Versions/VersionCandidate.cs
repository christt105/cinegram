namespace Cinegram.Versions;

/// <summary>
/// A collection with files in one season, as the version grouping sees it. A null
/// <see cref="EpisodeNumber"/> marks a season pack. <see cref="LocalExists"/> says whether
/// <see cref="LocalPath"/> is a file on disk.
/// </summary>
public sealed record VersionCandidate(
    int Id,
    int? EpisodeNumber,
    string? Name,
    string? Quality,
    string? Codec,
    string? AudioLanguages,
    string? SubtitleLanguages,
    string? Notes,
    string? LocalPath,
    long SizeBytes,
    bool LocalExists = false);
