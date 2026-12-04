namespace Cinegram.Versions;

/// <summary>A collection a download plan takes, with the version it comes from.</summary>
public sealed record PlannedCollection(int Id, int? EpisodeNumber, string? Name, long SizeBytes, string VersionKey);
