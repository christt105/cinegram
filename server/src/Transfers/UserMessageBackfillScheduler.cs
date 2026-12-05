using Cinegram.Infrastructure;
using Cinegram.Library;

namespace Cinegram.Transfers;

/// <summary>
/// Runs one incremental backfill pass a short while after the last new file was stored, so a whole
/// season forwarded at once costs a single pass. Signalling never blocks the caller.
/// </summary>
public sealed class UserMessageBackfillScheduler(UserMessageBackfill backfill, TimeSpan delay) : INewFileSignal, IDisposable
{
    public static readonly TimeSpan DefaultDelay = TimeSpan.FromSeconds(30);

    private readonly object _gate = new();
    private CancellationTokenSource? _pending;

    public UserMessageBackfillScheduler(UserMessageBackfill backfill) : this(backfill, DefaultDelay)
    {
    }

    public void FileAdded()
    {
        CancellationTokenSource next;
        lock (_gate)
        {
            _pending?.Cancel();
            next = _pending = new CancellationTokenSource();
        }

        _ = RunAfterDelayAsync(next);
    }

    private async Task RunAfterDelayAsync(CancellationTokenSource source)
    {
        try
        {
            await Task.Delay(delay, source.Token);
            await backfill.RunAsync(full: false, CancellationToken.None, waitIfRunning: true);
        }
        catch (OperationCanceledException) when (source.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            Log.Error("[UserMessageBackfill] Pass after new files failed", ex);
        }
        finally
        {
            lock (_gate)
            {
                if (ReferenceEquals(_pending, source)) _pending = null;
            }

            source.Dispose();
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _pending?.Cancel();
        }
    }
}
