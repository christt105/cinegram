namespace Cinegram.Transfers;

/// <summary>
/// Finds the account's messages for rows an incremental pass cannot reach because their message
/// sits below the watermark. It reads the chat around each row's date, a page or two at a time,
/// and gives up after <see cref="MaxPages"/> reads; it never scans the whole chat.
/// </summary>
public sealed class UserMessageDateLookup(IBotChatHistory history)
{
    public const int MaxPages = 10;
    public const int PageSize = 100;

    /// <summary>The page is read from slightly after the row's date so a message stamped a little later still lands on it.</summary>
    public static readonly TimeSpan Margin = TimeSpan.FromMinutes(2);

    /// <summary>Reads the documents near the date of each row that has one, newest rows first. Returns the documents and how many messages were read.</summary>
    public async Task<(List<ChatDocument> Documents, int Scanned)> ReadAroundAsync(
        IEnumerable<MissingUserMessage> rows, CancellationToken ct)
    {
        var documents = new List<ChatDocument>();
        var found = new HashSet<long>();
        var scanned = 0;
        var pages = 0;

        foreach (var row in rows.Where(r => r.CreatedAt is not null).OrderByDescending(r => r.CreatedAt))
        {
            if (found.Contains(row.DocumentId)) continue;

            var page = await history.GetPageBeforeDateAsync(row.CreatedAt!.Value + Margin, PageSize, ct);
            pages++;
            scanned += Take(page, documents, found);

            if (!found.Contains(row.DocumentId) && page.MessageCount > 0 && pages < MaxPages)
            {
                page = await history.GetPageAsync(page.OldestMessageId, PageSize, ct);
                pages++;
                scanned += Take(page, documents, found);
            }

            if (pages >= MaxPages) break;
        }

        return (documents, scanned);
    }

    private static int Take(HistoryPage page, List<ChatDocument> documents, HashSet<long> found)
    {
        documents.AddRange(page.Documents);
        foreach (var document in page.Documents) found.Add(document.DocumentId);
        return page.MessageCount;
    }
}
