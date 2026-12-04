namespace Cinegram.Backups;

/// <summary>
/// Where the periodic backups of Cinegram's own state go, how often, and how many to keep.
/// Off until <c>DATABASE_BACKUP_DIR</c> names a directory, so an existing deployment does not
/// start writing anywhere it was not told to.
/// </summary>
public sealed record DatabaseBackupOptions(string Directory, TimeSpan Interval, int Retain)
{
    public const double DefaultIntervalHours = 24;

    /// <summary>Two weeks of daily backups.</summary>
    public const int DefaultRetain = 14;

    private const string LogTag = "DatabaseBackup";

    /// <summary>Reads the configuration, or returns null when backups are not configured.</summary>
    /// <param name="read">Environment lookup, injected so tests do not touch the real environment.</param>
    public static DatabaseBackupOptions? FromEnvironment(Func<string, string?> read)
    {
        var directory = read("DATABASE_BACKUP_DIR");
        if (string.IsNullOrWhiteSpace(directory)) return null;

        return new DatabaseBackupOptions(
            directory.Trim(),
            BackupEnvironment.ReadInterval(read("DATABASE_BACKUP_INTERVAL_HOURS"), "DATABASE_BACKUP_INTERVAL_HOURS",
                DefaultIntervalHours, LogTag),
            BackupEnvironment.ReadRetain(read("DATABASE_BACKUP_RETAIN"), "DATABASE_BACKUP_RETAIN", DefaultRetain, LogTag));
    }
}
