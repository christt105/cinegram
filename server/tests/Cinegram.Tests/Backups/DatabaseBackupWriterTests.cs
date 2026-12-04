using Microsoft.Data.Sqlite;
using Xunit;
using Cinegram.Backups;

namespace Cinegram.Tests.Backups;

public class DatabaseBackupWriterTests : IDisposable
{
    private static readonly DateTime When = new(2026, 12, 4, 3, 0, 0, DateTimeKind.Utc);

    private readonly string _root = Directory.CreateTempSubdirectory("database-backup-writer-test-").FullName;
    private readonly string _appData;
    private readonly string _destination;

    public DatabaseBackupWriterTests()
    {
        _appData = Directory.CreateDirectory(Path.Combine(_root, "appdata")).FullName;
        _destination = Directory.CreateDirectory(Path.Combine(_root, "backups")).FullName;
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_root, recursive: true);
    }

    private string BotDatabase => Path.Combine(_appData, "bot.sqlite");

    private string Session => Path.Combine(_appData, "user_client.session");

    private DatabaseBackupWriter Writer(Func<string, CancellationToken, Task>? snapshot = null) =>
        new(snapshot ?? ((path, _) => File.WriteAllTextAsync(path, "main")), BotDatabase, Session);

    private static SqliteConnection Open(string path)
    {
        var connection = new SqliteConnection($"Data Source={path};Pooling=False");
        connection.Open();
        return connection;
    }

    private static void Execute(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static long Count(string path, string table)
    {
        using var connection = Open(path);
        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT COUNT(*) FROM {table}";
        return (long)command.ExecuteScalar()!;
    }

    private void ExpectNothingWritten() => Assert.Empty(Directory.EnumerateFileSystemEntries(_destination));

    [Fact]
    public async Task Writes_a_dated_set_with_every_file()
    {
        using (var bot = Open(BotDatabase))
        {
            Execute(bot, "CREATE TABLE state (id INTEGER PRIMARY KEY, value TEXT)");
            Execute(bot, "INSERT INTO state (value) VALUES ('a'), ('b'), ('c')");
        }
        await File.WriteAllBytesAsync(Session, [1, 2, 3, 4]);

        var result = await Writer().WriteAsync(_destination, When);

        Assert.Equal(Path.Combine(_destination, "cinegram-20261204-030000"), result.Path);
        Assert.Equal(["database.db", "bot.sqlite", "user_client.session"], result.Files);
        Assert.Equal(["cinegram-20261204-030000"], Directory.EnumerateFileSystemEntries(_destination).Select(Path.GetFileName));
        Assert.Equal("main", await File.ReadAllTextAsync(Path.Combine(result.Path, "database.db")));
        Assert.Equal(3, Count(Path.Combine(result.Path, "bot.sqlite"), "state"));
        Assert.Equal([1, 2, 3, 4], await File.ReadAllBytesAsync(Path.Combine(result.Path, "user_client.session")));
    }

    [Fact]
    public async Task Copies_the_bot_database_consistently_while_another_connection_holds_it_open()
    {
        using var bot = Open(BotDatabase);
        Execute(bot, "PRAGMA journal_mode=WAL");
        Execute(bot, "CREATE TABLE state (id INTEGER PRIMARY KEY, value TEXT)");
        Execute(bot, "INSERT INTO state (value) VALUES ('a'), ('b')");

        var result = await Writer().WriteAsync(_destination, When);

        Assert.Equal(2, Count(Path.Combine(result.Path, "bot.sqlite"), "state"));
        Assert.False(File.Exists(Path.Combine(result.Path, "bot.sqlite-wal")));
    }

    [Fact]
    public async Task Skips_the_bot_database_and_session_when_they_do_not_exist()
    {
        var result = await Writer().WriteAsync(_destination, When);

        Assert.Equal(["database.db"], result.Files);
        Assert.Equal(["database.db"], Directory.EnumerateFiles(result.Path).Select(Path.GetFileName));
    }

    [Fact]
    public async Task Every_file_and_the_set_itself_are_private_to_the_owner()
    {
        if (OperatingSystem.IsWindows()) return;

        using (var bot = Open(BotDatabase)) Execute(bot, "CREATE TABLE state (id INTEGER)");
        await File.WriteAllBytesAsync(Session, [9]);
        File.SetUnixFileMode(Session, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead |
                                      UnixFileMode.OtherRead);

        var result = await Writer().WriteAsync(_destination, When);

        const UnixFileMode privateFile = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        Assert.Equal(privateFile, File.GetUnixFileMode(Path.Combine(result.Path, "user_client.session")));
        Assert.Equal(privateFile, File.GetUnixFileMode(Path.Combine(result.Path, "bot.sqlite")));
        Assert.Equal(privateFile, File.GetUnixFileMode(Path.Combine(result.Path, "database.db")));
        Assert.Equal(privateFile | UnixFileMode.UserExecute, File.GetUnixFileMode(result.Path));
    }

    [Fact]
    public async Task A_snapshot_that_fails_halfway_leaves_no_partial_set()
    {
        var writer = Writer(async (path, _) =>
        {
            await File.WriteAllTextAsync(path, "half a database");
            throw new IOException("disk full");
        });

        await Assert.ThrowsAsync<IOException>(() => writer.WriteAsync(_destination, When));

        ExpectNothingWritten();
    }

    [Fact]
    public async Task A_bot_database_that_cannot_be_read_leaves_no_partial_set()
    {
        await File.WriteAllTextAsync(BotDatabase, "this is not a SQLite database, just enough bytes to be checked");

        await Assert.ThrowsAsync<SqliteException>(() => Writer().WriteAsync(_destination, When));

        ExpectNothingWritten();
    }

    [Fact]
    public async Task A_missing_destination_is_an_error_instead_of_being_created()
    {
        var missing = Path.Combine(_root, "not-mounted");

        await Assert.ThrowsAsync<DirectoryNotFoundException>(() => Writer().WriteAsync(missing, When));

        Assert.False(Directory.Exists(missing));
    }

    [Fact]
    public async Task An_existing_set_with_the_same_name_is_never_overwritten()
    {
        var first = await Writer().WriteAsync(_destination, When);

        await Assert.ThrowsAsync<IOException>(() =>
            Writer((path, _) => File.WriteAllTextAsync(path, "second")).WriteAsync(_destination, When));

        Assert.Equal("main", await File.ReadAllTextAsync(Path.Combine(first.Path, "database.db")));
        Assert.Single(Directory.EnumerateFileSystemEntries(_destination));
    }
}
