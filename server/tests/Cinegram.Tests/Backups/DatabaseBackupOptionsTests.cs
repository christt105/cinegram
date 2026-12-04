using Xunit;
using Cinegram.Backups;

namespace Cinegram.Tests.Backups;

public class DatabaseBackupOptionsTests
{
    [Fact]
    public void FromEnvironment_ReturnsNullWhenNoDirectoryIsConfigured()
    {
        Assert.Null(DatabaseBackupOptions.FromEnvironment(_ => null));
        Assert.Null(DatabaseBackupOptions.FromEnvironment(_ => "  "));
    }

    [Fact]
    public void FromEnvironment_FillsInDailyAndFourteenWhenOnlyTheDirectoryIsSet()
    {
        var options = DatabaseBackupOptions.FromEnvironment(
            key => key == "DATABASE_BACKUP_DIR" ? "/data/media/backups" : null);

        Assert.NotNull(options);
        Assert.Equal("/data/media/backups", options.Directory);
        Assert.Equal(TimeSpan.FromHours(24), options.Interval);
        Assert.Equal(14, options.Retain);
    }

    [Fact]
    public void FromEnvironment_ParsesIntervalAndRetain()
    {
        var env = new Dictionary<string, string>
        {
            ["DATABASE_BACKUP_DIR"] = "/backups",
            ["DATABASE_BACKUP_INTERVAL_HOURS"] = "6",
            ["DATABASE_BACKUP_RETAIN"] = "30",
        };

        var options = DatabaseBackupOptions.FromEnvironment(key => env.GetValueOrDefault(key));

        Assert.NotNull(options);
        Assert.Equal(TimeSpan.FromHours(6), options.Interval);
        Assert.Equal(30, options.Retain);
    }

    [Fact]
    public void FromEnvironment_FallsBackOnInvalidValuesAndClampsTheInterval()
    {
        var invalid = new Dictionary<string, string>
        {
            ["DATABASE_BACKUP_DIR"] = "/backups",
            ["DATABASE_BACKUP_INTERVAL_HOURS"] = "often",
            ["DATABASE_BACKUP_RETAIN"] = "many",
        };
        var tooShort = new Dictionary<string, string>
        {
            ["DATABASE_BACKUP_DIR"] = "/backups",
            ["DATABASE_BACKUP_INTERVAL_HOURS"] = "0.01",
        };

        var fallback = DatabaseBackupOptions.FromEnvironment(key => invalid.GetValueOrDefault(key));
        var clamped = DatabaseBackupOptions.FromEnvironment(key => tooShort.GetValueOrDefault(key));

        Assert.Equal(TimeSpan.FromHours(DatabaseBackupOptions.DefaultIntervalHours), fallback!.Interval);
        Assert.Equal(DatabaseBackupOptions.DefaultRetain, fallback.Retain);
        Assert.Equal(BackupEnvironment.MinimumInterval, clamped!.Interval);
    }
}
