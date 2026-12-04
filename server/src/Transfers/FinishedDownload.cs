namespace Cinegram.Transfers;

/// <summary>
/// The videos a download placed in the library, and the path recorded as the collection's local
/// copy: the only video when there is one, none when a season pack placed several episodes.
/// </summary>
public sealed record FinishedDownload(IReadOnlyList<VideoPlacement> Placed, string? LocalPath);
