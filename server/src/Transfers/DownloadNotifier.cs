using Cinegram.Infrastructure;

namespace Cinegram.Transfers;

/// <summary>
/// Tells the owner in Telegram how downloads are going. Nothing here may disturb a download, so
/// every failure while notifying is logged and swallowed.
/// </summary>
public class DownloadNotifier(DownloadNoticeTracker tracker, IDownloadNoticeSender sender)
{
    private readonly SemaphoreSlim _order = new(1, 1);

    public void Claimed(DownloadJob job) => tracker.Register(job);

    public Task CompletedAsync(DownloadJob job, int placedEpisodes) =>
        DeliverAsync(() => tracker.Completed(job, placedEpisodes));

    public Task FailedAsync(DownloadJob job, string error) =>
        DeliverAsync(() => tracker.Failed(job, error));

    public Task CancelledAsync(DownloadJob job) =>
        DeliverAsync(() => tracker.Cancelled(job));

    private async Task DeliverAsync(Func<IReadOnlyList<DownloadNotice>> decide)
    {
        await _order.WaitAsync();
        try
        {
            foreach (var notice in decide())
                await PerformAsync(notice);
        }
        catch (Exception ex)
        {
            Log.Error("[DownloadNotifier] Failed to deliver download notices", ex);
        }
        finally
        {
            _order.Release();
        }
    }

    private async Task PerformAsync(DownloadNotice notice)
    {
        try
        {
            switch (notice.Kind)
            {
                case DownloadNoticeKind.Send:
                    await sender.SendAsync(notice.Text);
                    break;
                case DownloadNoticeKind.SendProgress:
                    await SendProgressAsync(notice);
                    break;
                case DownloadNoticeKind.EditProgress:
                    try
                    {
                        await sender.EditAsync(notice.MessageId!.Value, notice.Text);
                    }
                    catch (Exception ex)
                    {
                        Log.Info($"[DownloadNotifier] Progress message could not be edited, sending a new one: {ex.Message}");
                        await SendProgressAsync(notice);
                    }
                    break;
                case DownloadNoticeKind.DeleteProgress:
                    try
                    {
                        await sender.DeleteAsync(notice.MessageId!.Value);
                    }
                    catch (Exception ex)
                    {
                        Log.Info($"[DownloadNotifier] Progress message could not be deleted: {ex.Message}");
                    }
                    break;
            }
        }
        catch (Exception ex)
        {
            Log.Error("[DownloadNotifier] Failed to send a download notice", ex);
        }
    }

    private async Task SendProgressAsync(DownloadNotice notice)
    {
        var id = await sender.SendAsync(notice.Text);
        tracker.ProgressSent(notice.Group!.Value, id);
    }
}
