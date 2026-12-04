namespace Cinegram.Titles;

/// <summary>A collection whose local path a relink sets, with the path it had (missing on disk, or none).</summary>
public sealed record RelinkChange(int CollectionId, string? Name, int? Season, int? Episode, string? OldPath, string NewPath);
