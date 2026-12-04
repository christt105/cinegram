namespace Cinegram.Backups;

/// <summary>
/// The schedule every periodic backup follows: wait until the next run is due according to
/// <see cref="BackupSchedule"/>, run once, record the attempt in the <see cref="LastRunFile"/>,
/// and repeat until shutdown.
/// </summary>
public static class BackupLoop
{
    /// <param name="runOnce">One backup run. It is expected to handle and log its own failures;
    /// the attempt is recorded either way.</param>
    public static async Task RunAsync(LastRunFile lastRun, TimeSpan interval,
        Func<CancellationToken, Task> runOnce, CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var delay = BackupSchedule.DelayUntilNextRun(lastRun.Read(), DateTime.UtcNow, interval);
            try
            {
                await Task.Delay(delay, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            try
            {
                await runOnce(stoppingToken);
            }
            finally
            {
                lastRun.Write(DateTime.UtcNow);
            }
        }
    }
}
