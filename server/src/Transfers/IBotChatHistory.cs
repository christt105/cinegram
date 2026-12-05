namespace Cinegram.Transfers;

/// <summary>The account's view of the chat it shares with the bot, read a page at a time.</summary>
public interface IBotChatHistory
{
    /// <summary>False when there is no usable account session; reading is then pointless.</summary>
    bool IsAvailable { get; }

    /// <summary>
    /// Reads up to <paramref name="limit"/> messages older than <paramref name="offsetId"/>,
    /// or the newest ones when it is 0.
    /// </summary>
    Task<HistoryPage> GetPageAsync(int offsetId, int limit, CancellationToken ct);

    /// <summary>Reads up to <paramref name="limit"/> messages sent before <paramref name="beforeUtc"/>, newest first.</summary>
    Task<HistoryPage> GetPageBeforeDateAsync(DateTime beforeUtc, int limit, CancellationToken ct);
}
