namespace Cinegram.Titles;

/// <summary>
/// Whether a Jellyfin file of a title already has a copy on Telegram. <see cref="SizeMatch"/> is true
/// when a Telegram file of the same size but another name is stored under the same title, which
/// usually means the same file renamed; it never counts as <see cref="Uploaded"/>.
/// <see cref="CollectionId"/> is the catalogue collection paired with the file and
/// <see cref="Match"/> the <see cref="TitleFileMatch"/> rule that paired it, or null.
/// </summary>
public sealed record UploadedFileCheck(
    string Name, long? Size, bool Uploaded, bool SizeMatch, int? CollectionId = null, string? Match = null);
