namespace Cinegram.Titles;

/// <summary>The catalogue collection paired with a Jellyfin file and the <see cref="TitleFileMatch"/> rule.</summary>
public sealed record FilePairing(int? CollectionId, string? Match);
