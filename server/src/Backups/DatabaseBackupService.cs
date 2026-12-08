using Cinegram.Infrastructure;

namespace Cinegram.Backups;

/// <summary>
/// Periodically writes a <see cref="DatabaseBackupWriter"/> set to the configured directory and
/// prunes the oldest ones, on the same schedule rules as the Jellyfin backup. Runs whether or not
/// the bot is configured; never sends anything to Telegram.
/// </summary>
public sealed class DatabaseBackupService : SupervisedBackgroundService
{
    private readonly DatabaseBackupOptions _options;
    private readonly DatabaseBackupWriter _writer;
    private readonly DatabaseBackupStatus _status;
    private readonly LastRunFile _lastRun;

    public DatabaseBackupService(DatabaseBackupOptions options, DatabaseBackupWriter writer,
        DatabaseBackupStatus status, DataPaths paths)
    {
        _options = options;
        _writer = writer;
        _status = status;
        _lastRun = new LastRunFile(paths.DatabaseBackupLastRun, "DatabaseBackup");
    }

    public override string Name => "DatabaseBackup";

    protected override Task RunAsync(CancellationToken stoppingToken)
    {
        Log.Info($"[DatabaseBackup] Enabled: writing to {_options.Directory} every {_options.Interval.TotalHours}h, " +
                 $"keeping the last {_options.Retain}.");

        return BackupLoop.RunAsync(_lastRun, _options.Interval, RunOnceAsync, stoppingToken);
    }

    public async Task RunOnceAsync(CancellationToken stoppingToken)
    {
        var started = DateTimeOffset.UtcNow;
        try
        {
            foreach (var leftover in DatabaseBackupSets.DeleteTemporary(_options.Directory))
                Log.Warning($"[DatabaseBackup] Removed {leftover}, left behind by an interrupted run.");

            var result = await _writer.WriteAsync(_options.Directory, started.UtcDateTime, stoppingToken);
            var pruned = DatabaseBackupSets.Prune(_options.Directory, _options.Retain);

            if (result.IsComplete) _status.Succeeded(started, result.Path);
            else _status.Partial(started, result.Path, $"Incomplete set, missing {string.Join("; ", result.Problems)}");
            Log.Info($"[DatabaseBackup] Wrote {result.Path} ({string.Join(", ", result.Files)})" +
                     (pruned.Count > 0 ? $", removed {string.Join(", ", pruned)}." : "."));
            foreach (var problem in result.Problems)
                Log.Warning($"[DatabaseBackup] {result.Path} is missing a file: {problem}");
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            _status.Failed(started, ex.Message);
            Log.Error("[DatabaseBackup] Backup run failed", ex);
        }
    }
}
