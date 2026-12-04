namespace Cinegram.Titles;

/// <summary>
/// Whether a Jellyfin file of a title already has a copy on Telegram. <see cref="SizeMatch"/> is true
/// when a Telegram file of the same size but another name is stored under the same title, which
/// usually means the same file renamed; it never counts as <see cref="Uploaded"/>.
/// </summary>
public sealed record UploadedFileCheck(string Name, long? Size, bool Uploaded, bool SizeMatch);
