namespace Cinegram.Versions;

/// <summary>A download plan over one or more seasons, with the totals the confirmation shows.</summary>
public sealed record SeriesDownloadPlan(
    int SeriesId,
    bool FillGaps,
    IReadOnlyList<SeasonDownloadPlan> Seasons,
    int CollectionCount,
    long SizeBytes,
    int AlreadyOnDiskCount,
    int AlreadyQueuedCount);
