namespace Cinegram.Transfers;

/// <summary>The account's message id to store on one file row.</summary>
public sealed record UserMessageUpdate(int FileId, int UserMessageId);
