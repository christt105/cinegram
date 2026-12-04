namespace Cinegram.Titles;

/// <summary>
/// A file Jellyfin has for a title: its path translated into this container (null when the caller
/// did not say it), its size and, for an episode, its season and episode numbers.
/// </summary>
public sealed record TitleFile(string? Path, long? Size, int? Season, int? Episode);
