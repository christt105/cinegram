namespace Cinegram.Transfers;

/// <summary>
/// One page of the chat history, newest message first. <see cref="MessageCount"/> counts every message
/// on the page, documents or not; an empty page means the start of the chat was reached.
/// </summary>
public sealed record HistoryPage(
    IReadOnlyList<ChatDocument> Documents, int MessageCount, int NewestMessageId, int OldestMessageId)
{
    public static HistoryPage Empty { get; } = new([], 0, 0, 0);
}
