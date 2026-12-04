namespace Cinegram.Versions;

/// <summary>
/// What downloading one season with a chosen version takes. <see cref="Collections"/> are the ones
/// still to queue; those already on disk or already queued are listed apart and left out.
/// <see cref="SkippedGaps"/> are episodes another version has but the plan leaves out because gaps
/// are not filled.
/// </summary>
public sealed record SeasonDownloadPlan(
    int Season,
    string? VersionKey,
    string? VersionLabel,
    IReadOnlyList<PlannedCollection> Collections,
    long SizeBytes,
    IReadOnlyList<int> AlreadyOnDisk,
    IReadOnlyList<int> AlreadyQueued,
    IReadOnlyList<FilledGap> FilledGaps,
    IReadOnlyList<int> SkippedGaps,
    int DuplicatesSkipped);
