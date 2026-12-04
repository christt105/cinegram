namespace Cinegram.Transfers;

/// <summary>A file row that has a document but no account message id yet.</summary>
public sealed record MissingUserMessage(int FileId, long DocumentId);
