namespace Cinegram.Titles;

/// <summary>A Jellyfin file of a title with its name and the result of the upload rule, ready to pair.</summary>
public sealed record JellyfinFileCheck(string Name, TitleFile File, bool Uploaded, bool SizeMatch);
