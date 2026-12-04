using Xunit;
using Cinegram.Backups;

namespace Cinegram.Tests.Backups;

public class BackupLoopTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("backup-loop-test-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private LastRunFile LastRun() => new(Path.Combine(_dir, "last-run"), "Test");

    [Fact]
    public async Task A_backup_that_never_ran_is_due_at_once_and_records_the_attempt()
    {
        var lastRun = LastRun();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var runs = 0;

        await BackupLoop.RunAsync(lastRun, TimeSpan.FromHours(24), _ =>
        {
            runs++;
            cts.Cancel();
            return Task.CompletedTask;
        }, cts.Token);

        Assert.Equal(1, runs);
        Assert.NotNull(lastRun.Read());
        Assert.True(DateTime.UtcNow - lastRun.Read()!.Value < TimeSpan.FromMinutes(1));
    }

    [Fact]
    public async Task A_backup_that_ran_recently_is_not_due_after_a_restart()
    {
        var lastRun = LastRun();
        var previous = DateTime.UtcNow.AddHours(-1);
        lastRun.Write(previous);
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
        var runs = 0;

        await BackupLoop.RunAsync(lastRun, TimeSpan.FromHours(24), _ =>
        {
            runs++;
            return Task.CompletedTask;
        }, cts.Token);

        Assert.Equal(0, runs);
        Assert.Equal(previous, lastRun.Read()!.Value, TimeSpan.FromMilliseconds(1));
    }

    [Fact]
    public async Task A_backup_whose_interval_has_passed_is_due_at_once()
    {
        var lastRun = LastRun();
        lastRun.Write(DateTime.UtcNow.AddHours(-25));
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var runs = 0;

        await BackupLoop.RunAsync(lastRun, TimeSpan.FromHours(24), _ =>
        {
            runs++;
            cts.Cancel();
            return Task.CompletedTask;
        }, cts.Token);

        Assert.Equal(1, runs);
    }
}
