namespace Cinegram.Versions;

/// <summary>An episode the chosen version lacks, taken from another version.</summary>
public sealed record FilledGap(int Episode, string VersionKey, string VersionLabel);
