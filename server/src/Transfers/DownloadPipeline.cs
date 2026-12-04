using Cinegram.Infrastructure;

namespace Cinegram.Transfers;

/// <summary>
/// The two stages of a download: fetching from Telegram (network) and finishing (extract, move,
/// metadata; disk). Each runs at most one task, and the next task may fetch while the previous one
/// finishes, as long as <see cref="DownloadSpaceGuard"/> says the temp folder has room for both.
/// </summary>
public sealed class DownloadPipeline(DownloadSpaceGuard guard, TimeSpan pollInterval)
{
    private readonly SemaphoreSlim _finishSlot = new(1, 1);
    private long _finishingBytes;

    public bool IsFinishing => _finishSlot.CurrentCount == 0;

    /// <summary>
    /// Runs the fetch stage of one task, waiting first for room in the temp folder when another task is
    /// finishing. When the fetch succeeds (<paramref name="download"/> returns true) the task waits for
    /// the finish stage to be free and <paramref name="finish"/> is started in the background. A
    /// cancellation while waiting calls <paramref name="abandon"/> instead. Returns true when the
    /// finish stage took over the task, so the caller no longer owns it.
    /// </summary>
    public async Task<bool> EnterAsync(
        string tempRoot, long sizeBytes, Func<Task<bool>> download, Func<Task> finish, Func<Task> abandon, CancellationToken ct)
    {
        try
        {
            await WaitForRoomAsync(tempRoot, sizeBytes, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            await abandon();
            return false;
        }

        if (!await download()) return false;

        try
        {
            await _finishSlot.WaitAsync(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            await abandon();
            return false;
        }

        Interlocked.Exchange(ref _finishingBytes, sizeBytes);
        _ = Task.Run(async () =>
        {
            try
            {
                await finish();
            }
            catch (Exception ex)
            {
                Log.Error("[Downloader] The finish stage failed unexpectedly", ex);
            }
            finally
            {
                Interlocked.Exchange(ref _finishingBytes, 0);
                _finishSlot.Release();
            }
        }, CancellationToken.None);
        return true;
    }

    private async Task WaitForRoomAsync(string tempRoot, long sizeBytes, CancellationToken ct)
    {
        var logged = false;
        while (IsFinishing && !guard.Fits(tempRoot, sizeBytes, Interlocked.Read(ref _finishingBytes)))
        {
            if (!logged)
            {
                logged = true;
                Log.Info($"[Downloader] Waiting for temp space: another task is finishing and {guard.RequiredBytes(sizeBytes, Interlocked.Read(ref _finishingBytes)) / 1_000_000} MB are needed.");
            }
            await Task.Delay(pollInterval, ct);
        }
    }
}
