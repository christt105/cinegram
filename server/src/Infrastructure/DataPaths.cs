namespace Cinegram.Infrastructure;

/// <summary>
/// Where Cinegram keeps its own state, all under one data directory (<c>/data</c> in the image):
/// the database, the Telegram sessions, transfer scratch space and the backup bookkeeping.
/// </summary>
public sealed record DataPaths(string Root, string Database, string Temp)
{
    public const string DefaultRoot = "/data";

    /// <summary>The database lives in <c>db/</c> under the root unless <c>DATABASE_PATH</c> says otherwise, and
    /// transfer scratch space in <c>temp/</c> under the root unless <c>TEMP_DIR</c> says otherwise.</summary>
    public static DataPaths Read(Func<string, string?> read, string root = DefaultRoot) =>
        new(root,
            read("DATABASE_PATH") is { Length: > 0 } database ? database : Path.Combine(root, "db", "database.db"),
            read("TEMP_DIR") is { Length: > 0 } temp ? temp : Path.Combine(root, "temp"));

    public string BotDatabase => Path.Combine(Root, "bot.sqlite");

    public string UserSession => Path.Combine(Root, "user_client.session");

    public string TempDownloads => Path.Combine(Temp, "downloads");

    public string TempUploads => Path.Combine(Temp, "uploads");

    public string TempBackups => Path.Combine(Temp, "backups");

    public string JellyfinBackupLastRun => Path.Combine(Root, "jellyfin-backup-last-run");

    public string JellyfinBackupHistory => Path.Combine(Root, "jellyfin-backup-history.json");

    public string UserMessageScanWatermark => Path.Combine(Root, "user-message-scan-watermark");

    public string DatabaseBackupLastRun => Path.Combine(Root, "database-backup-last-run");
}
