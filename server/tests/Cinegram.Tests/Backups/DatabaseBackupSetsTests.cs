using Xunit;
using Cinegram.Backups;

namespace Cinegram.Tests.Backups;

public class DatabaseBackupSetsTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("database-backup-sets-test-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private string Set(int day)
    {
        var name = DatabaseBackupSets.Name(new DateTime(2026, 12, day, 3, 0, 0, DateTimeKind.Utc));
        var path = Directory.CreateDirectory(Path.Combine(_dir, name)).FullName;
        File.WriteAllText(Path.Combine(path, "database.db"), "x");
        return name;
    }

    [Fact]
    public void Names_are_dated_and_sort_in_time_order()
    {
        var utc = new DateTime(2026, 12, 4, 13, 5, 9, DateTimeKind.Utc);

        Assert.Equal("cinegram-20261204-130509", DatabaseBackupSets.Name(utc));
        Assert.Equal(".cinegram-20261204-130509.tmp", DatabaseBackupSets.TemporaryName(utc));
        Assert.True(DatabaseBackupSets.IsSet(DatabaseBackupSets.Name(utc)));
        Assert.True(DatabaseBackupSets.IsTemporary(DatabaseBackupSets.TemporaryName(utc)));
    }

    [Fact]
    public void Prune_deletes_only_its_own_oldest_sets()
    {
        var sets = Enumerable.Range(1, 5).Select(Set).ToList();
        string[] foreignDirectories =
        [
            "jellyfin-2026-09-24", "cinegram-2026", "cinegram-20261201-030000-copy", "Cinegram-20261201-030000",
            "cinegram-backup-20261201-030000",
        ];
        foreach (var name in foreignDirectories) Directory.CreateDirectory(Path.Combine(_dir, name));
        string[] foreignFiles = ["cinegram-20261201-020000", "cinegram-backup-20261201-030000.db", "notes.txt"];
        foreach (var name in foreignFiles) File.WriteAllText(Path.Combine(_dir, name), "keep");

        var deleted = DatabaseBackupSets.Prune(_dir, 2);

        Assert.Equal(sets.Take(3), deleted);
        Assert.Equal(sets.Skip(3), DatabaseBackupSets.List(_dir));
        Assert.All(foreignDirectories, name => Assert.True(Directory.Exists(Path.Combine(_dir, name))));
        Assert.All(foreignFiles, name => Assert.True(File.Exists(Path.Combine(_dir, name))));
    }

    [Fact]
    public void Prune_keeps_everything_when_retain_is_not_positive_or_not_exceeded()
    {
        var sets = Enumerable.Range(1, 3).Select(Set).ToList();

        Assert.Empty(DatabaseBackupSets.Prune(_dir, 0));
        Assert.Empty(DatabaseBackupSets.Prune(_dir, 3));
        Assert.Equal(sets, DatabaseBackupSets.List(_dir));
    }

    [Fact]
    public void DeleteTemporary_removes_only_interrupted_runs()
    {
        var kept = Set(1);
        var leftover = DatabaseBackupSets.TemporaryName(new DateTime(2026, 12, 2, 3, 0, 0, DateTimeKind.Utc));
        Directory.CreateDirectory(Path.Combine(_dir, leftover));
        Directory.CreateDirectory(Path.Combine(_dir, ".other.tmp"));

        var deleted = DatabaseBackupSets.DeleteTemporary(_dir);

        Assert.Equal([leftover], deleted);
        Assert.True(Directory.Exists(Path.Combine(_dir, kept)));
        Assert.True(Directory.Exists(Path.Combine(_dir, ".other.tmp")));
    }

    [Fact]
    public void A_missing_directory_lists_nothing()
    {
        var missing = Path.Combine(_dir, "missing");

        Assert.Empty(DatabaseBackupSets.List(missing));
        Assert.Empty(DatabaseBackupSets.DeleteTemporary(missing));
    }
}
