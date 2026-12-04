namespace Cinegram.Versions;

/// <summary>A collection inside a version. A duplicate repeats a newer collection with the same
/// episode and name, so downloading the version leaves it out.</summary>
public sealed record VersionCollection(
    int Id, int? EpisodeNumber, string? Name, long SizeBytes, bool Duplicate, bool OnDisk);
