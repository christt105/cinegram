namespace Cinegram.Titles;

/// <summary>A collection a relink leaves as it is, and the <see cref="TitleRelink"/> reason why.</summary>
public sealed record RelinkUnresolved(int CollectionId, string? Name, int? Season, int? Episode, string? LocalPath, string Reason);
