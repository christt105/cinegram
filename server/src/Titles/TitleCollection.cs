namespace Cinegram.Titles;

/// <summary>
/// A catalogue collection of a movie or series as file pairing and relinking see it. A series
/// collection has its <see cref="Season"/>, and its <see cref="Episode"/> unless it is a season pack.
/// </summary>
public sealed record TitleCollection(
    int Id, string? Name, string? LocalPath, int? Season, int? Episode, IReadOnlyList<TitleCollectionFile> Files);
