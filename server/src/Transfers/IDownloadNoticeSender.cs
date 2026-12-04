namespace Cinegram.Transfers;

/// <summary>The chat operations the download notices need.</summary>
public interface IDownloadNoticeSender
{
    /// <summary>Sends a message and returns its id.</summary>
    Task<int> SendAsync(string html);

    Task EditAsync(int messageId, string html);

    Task DeleteAsync(int messageId);
}
