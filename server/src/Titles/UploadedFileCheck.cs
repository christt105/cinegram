namespace Cinegram.Titles;

/// <summary>Whether a Jellyfin file of a title already has a copy on Telegram.</summary>
public sealed record UploadedFileCheck(string Name, long? Size, bool Uploaded);
