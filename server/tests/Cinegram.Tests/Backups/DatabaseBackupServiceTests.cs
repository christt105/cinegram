using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Xunit;
using Cinegram.Backups;
using Cinegram.Data;
using Cinegram.Infrastructure;

namespace Cinegram.Tests.Backups;

public class DatabaseBackupServiceTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("database-backup-service-test-").FullName;
    private readonly string _destination;
    private readonly DataPaths _paths;

    public DatabaseBackupServiceTests()
    {
        _destination = Directory.CreateDirectory(Path.Combine(_root, "backups")).FullName;
        _paths = new DataPaths(_root, Path.Combine(_root, "db", "database.db"), Path.Combine(_root, "temp"));
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_root, recursive: true);
    }

    private (DatabaseBackupService Service, DatabaseBackupStatus Status) Service(string destination, int retain)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_paths.Database)!);
        var factory = new PooledDbContextFactory<CinegramDb>(CinegramDb.Options(_paths.Database));
        using (var db = factory.CreateDbContext())
        {
            db.Database.ExecuteSqlRaw("CREATE TABLE IF NOT EXISTS sample (id INTEGER PRIMARY KEY)");
            db.Database.ExecuteSqlRaw("INSERT INTO sample DEFAULT VALUES");
        }

        var writer = new DatabaseBackupWriter(new DatabaseBackup(factory).WriteSnapshotAsync, _paths.BotDatabase,
            _paths.UserSession);
        var status = new DatabaseBackupStatus();
        return (new DatabaseBackupService(new DatabaseBackupOptions(destination, TimeSpan.FromHours(24), retain),
            writer, status, _paths), status);
    }

    [Fact]
    public async Task A_run_writes_a_snapshot_prunes_old_sets_and_reports_success()
    {
        for (var day = 1; day <= 3; day++)
            Directory.CreateDirectory(Path.Combine(_destination,
                DatabaseBackupSets.Name(new DateTime(2026, 1, day, 0, 0, 0, DateTimeKind.Utc))));
        Directory.CreateDirectory(Path.Combine(_destination, "jellyfin-test-copy"));
        var (service, status) = Service(_destination, retain: 2);

        await service.RunOnceAsync(CancellationToken.None);

        var sets = DatabaseBackupSets.List(_destination);
        Assert.Equal(2, sets.Count);
        Assert.Equal("cinegram-20260103-000000", sets[0]);
        Assert.True(Directory.Exists(Path.Combine(_destination, "jellyfin-test-copy")));
        var snapshot = Path.Combine(_destination, sets[1], "database.db");
        await using (var copy = new SqliteConnection($"Data Source={snapshot};Pooling=False"))
        {
            copy.Open();
            await using var command = copy.CreateCommand();
            command.CommandText = "SELECT COUNT(*) FROM sample";
            Assert.Equal(1L, await command.ExecuteScalarAsync());
        }
        Assert.Null(status.Current.Problem);
        Assert.Equal(Path.Combine(_destination, sets[1]), status.Current.LastSet);
    }

    [Fact]
    public async Task A_failed_run_is_reported_without_throwing()
    {
        var (service, status) = Service(Path.Combine(_root, "not-mounted"), retain: 2);

        await service.RunOnceAsync(CancellationToken.None);

        Assert.NotNull(status.Current.LastAttempt);
        Assert.Null(status.Current.LastSuccess);
        Assert.Contains("does not exist", status.Current.Problem);
    }

    [Fact]
    public async Task A_partial_set_is_kept_counted_by_retention_and_reported_as_a_problem()
    {
        Directory.CreateDirectory(_destination);
        Directory.CreateDirectory(Path.GetDirectoryName(_paths.BotDatabase)!);
        await File.WriteAllTextAsync(_paths.BotDatabase, "this is not a SQLite database, just enough bytes to be checked");
        var (service, status) = Service(_destination, retain: 1);

        await service.RunOnceAsync(CancellationToken.None);

        var set = Assert.Single(DatabaseBackupSets.List(_destination));
        Assert.True(File.Exists(Path.Combine(_destination, set, "database.db")));
        Assert.False(File.Exists(Path.Combine(_destination, set, "bot.sqlite")));
        Assert.NotNull(status.Current.LastSuccess);
        Assert.Equal(Path.Combine(_destination, set), status.Current.LastSet);
        Assert.StartsWith("Incomplete set, missing bot.sqlite: ", status.Current.Problem);
    }
}
