namespace Cinegram.Transfers;

/// <summary>A document found in the chat the account shares with the bot, and the message that carries it, in the account's numbering.</summary>
public sealed record ChatDocument(int MessageId, long DocumentId);
