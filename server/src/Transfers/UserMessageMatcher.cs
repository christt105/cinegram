namespace Cinegram.Transfers;

/// <summary>
/// Pairs file rows with the account's messages by document id, which the bot and the account share.
/// </summary>
public static class UserMessageMatcher
{
    /// <summary>
    /// A document held by several messages is the same file in each, so the newest message wins.
    /// Rows whose document was not scanned produce no update.
    /// </summary>
    public static List<UserMessageUpdate> Match(IEnumerable<ChatDocument> scanned, IEnumerable<MissingUserMessage> missing)
    {
        var newestByDocument = new Dictionary<long, int>();
        foreach (var document in scanned)
        {
            if (!newestByDocument.TryGetValue(document.DocumentId, out var known) || document.MessageId > known)
                newestByDocument[document.DocumentId] = document.MessageId;
        }

        var updates = new List<UserMessageUpdate>();
        foreach (var row in missing)
        {
            if (newestByDocument.TryGetValue(row.DocumentId, out var messageId))
                updates.Add(new UserMessageUpdate(row.FileId, messageId));
        }

        return updates;
    }
}
