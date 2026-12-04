namespace Cinegram.Versions;

/// <summary>A collection inside a version. A duplicate repeats a newer collection with the same
/// episode and name, so downloading the version leaves it out. <see cref="OnDisk"/> when its local
/// path is a file on disk; <see cref="LocalMissing"/> when it has a local path that is not.</summary>
public sealed record VersionCollection(
    int Id, int? EpisodeNumber, string? Name, long SizeBytes, bool Duplicate, bool OnDisk, bool LocalMissing);
