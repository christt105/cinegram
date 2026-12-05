namespace Cinegram.Transfers;

/// <summary>
/// A file row that has a document but no account message id yet. <paramref name="CreatedAt"/> is the
/// row's creation time (UTC), which for forwarded files is the message date and so locates the message in the chat.
/// </summary>
public sealed record MissingUserMessage(int FileId, long DocumentId, DateTime? CreatedAt = null);
