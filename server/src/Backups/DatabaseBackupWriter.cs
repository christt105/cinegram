using Microsoft.Data.Sqlite;

namespace Cinegram.Backups;

/// <summary>
/// Writes one backup set: a <c>VACUUM INTO</c> snapshot of the main database, a copy of the bot's
/// SQLite state through the SQLite backup API, and a copy of the account session. The set is
/// built in a temporary directory next to its final place and renamed into it only once complete,
/// so the destination never holds a half-written file. The main database is the one file a set
/// cannot do without; when the bot state or the session cannot be copied the set is still written
/// with the rest and the failure is reported in <see cref="DatabaseBackupResult.Problems"/>. Every file is readable by the owner only: the
/// bot state and the session are credentials.
/// </summary>
public sealed class DatabaseBackupWriter
{
    public const string DatabaseFile = "database.db";
    public const string BotDatabaseFile = "bot.sqlite";
    public const string SessionFile = "user_client.session";

    private const UnixFileMode PrivateFile = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    private const UnixFileMode PrivateDirectory = PrivateFile | UnixFileMode.UserExecute;

    private readonly Func<string, CancellationToken, Task> _snapshotDatabase;
    private readonly string _botDatabase;
    private readonly string _userSession;
    private readonly Func<CancellationToken, Task<byte[]?>>? _readRunningSession;

    /// <param name="snapshotDatabase">Writes a consistent copy of the main database to the given
    /// path, normally <see cref="DatabaseBackup.WriteSnapshotAsync"/>.</param>
    /// <param name="botDatabase">The bot's SQLite state; skipped when it does not exist.</param>
    /// <param name="userSession">The account session; skipped when it does not exist.</param>
    /// <param name="readRunningSession">Returns the session bytes from the client that holds the
    /// file open, or null when no client is running. The client may hold the file exclusively, so
    /// it cannot be opened from here while it runs.</param>
    public DatabaseBackupWriter(Func<string, CancellationToken, Task> snapshotDatabase, string botDatabase,
        string userSession, Func<CancellationToken, Task<byte[]?>>? readRunningSession = null)
    {
        _readRunningSession = readRunningSession;
        _snapshotDatabase = snapshotDatabase;
        _botDatabase = botDatabase;
        _userSession = userSession;
    }

    public async Task<DatabaseBackupResult> WriteAsync(string destination, DateTime utc, CancellationToken ct = default)
    {
        if (!Directory.Exists(destination))
            throw new DirectoryNotFoundException($"The backup directory {destination} does not exist.");

        var finalPath = Path.Combine(destination, DatabaseBackupSets.Name(utc));
        if (Path.Exists(finalPath))
            throw new IOException($"{finalPath} already exists.");

        var tempPath = Path.Combine(destination, DatabaseBackupSets.TemporaryName(utc));
        if (Directory.Exists(tempPath)) Directory.Delete(tempPath, recursive: true);
        CreatePrivateDirectory(tempPath);

        try
        {
            var files = new List<string>();

            var database = Path.Combine(tempPath, DatabaseFile);
            await _snapshotDatabase(database, ct);
            MakePrivate(database);
            files.Add(DatabaseFile);

            var problems = new List<string>();

            if (File.Exists(_botDatabase))
            {
                var botCopy = Path.Combine(tempPath, BotDatabaseFile);
                try
                {
                    CopySqlite(_botDatabase, botCopy);
                    MakePrivate(botCopy);
                    files.Add(BotDatabaseFile);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    File.Delete(botCopy);
                    problems.Add($"{BotDatabaseFile}: {ex.Message}");
                }
            }

            try
            {
                var session = await ReadSessionAsync(ct);
                if (session is not null)
                {
                    WritePrivate(Path.Combine(tempPath, SessionFile), session);
                    files.Add(SessionFile);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                problems.Add($"{SessionFile}: {ex.Message}");
            }

            ct.ThrowIfCancellationRequested();
            Directory.Move(tempPath, finalPath);
            return new DatabaseBackupResult(finalPath, files, problems);
        }
        catch
        {
            try
            {
                if (Directory.Exists(tempPath)) Directory.Delete(tempPath, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }

            throw;
        }
    }

    /// <summary>Copies through a separate connection with the SQLite backup API, which reads a
    /// consistent state even while the bot keeps its own connection open.</summary>
    private static void CopySqlite(string source, string target)
    {
        using var from = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = source,
            Mode = SqliteOpenMode.ReadWrite,
            Pooling = false,
            DefaultTimeout = 15,
        }.ToString());
        using var to = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = target,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = false,
        }.ToString());

        from.Open();
        to.Open();
        from.BackupDatabase(to);
    }

    private async Task<byte[]?> ReadSessionAsync(CancellationToken ct)
    {
        var running = _readRunningSession is null ? null : await _readRunningSession(ct);
        if (running is not null) return running;
        if (!File.Exists(_userSession)) return null;
        return await StableRead.ReadAsync(() => StableRead.ReadShared(_userSession), ct);
    }

    private static void WritePrivate(string target, byte[] content)
    {
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
        if (!OperatingSystem.IsWindows()) options.UnixCreateMode = PrivateFile;

        using (var output = new FileStream(target, options))
        {
            output.Write(content);
            output.Flush(flushToDisk: true);
        }

        MakePrivate(target);
    }

    private static void CreatePrivateDirectory(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(path);
            return;
        }

        Directory.CreateDirectory(path, PrivateDirectory);
        File.SetUnixFileMode(path, PrivateDirectory);
    }

    private static void MakePrivate(string file)
    {
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(file, PrivateFile);
    }
}
