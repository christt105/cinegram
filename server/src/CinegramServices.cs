using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Telegram.Bot.Types.Enums;
using Cinegram.Backups;
using Cinegram.Data;
using Cinegram.Health;
using Cinegram.Infrastructure;
using Cinegram.Jellyfin;
using Cinegram.Library;
using Cinegram.TelegramBot;
using Cinegram.TelegramBot.Commands;
using Cinegram.TelegramBot.Handlers;
using Cinegram.Titles;
using Cinegram.Tmdb;
using Cinegram.Transfers;
using Cinegram.Versions;
using Cinegram.Watch;

namespace Cinegram;

/// <summary>
/// The composition root: every service the web and the bot use, and the background loops.
/// </summary>
public static class CinegramServices
{
    /// <summary>The database and everything the web serves, which never depends on Telegram.</summary>
    public static IServiceCollection AddCinegramCore(this IServiceCollection services, CinegramSettings settings)
    {
        services.Configure<HostOptions>(o => o.BackgroundServiceExceptionBehavior = BackgroundServiceExceptionBehavior.Ignore);

        services.AddSingleton(settings.Paths);
        services.AddSingleton(settings.Library);
        services.AddSingleton(settings.Version);
        services.AddSingleton(settings.Transfers);
        services.AddSingleton(settings.Tmdb);
        services.AddSingleton(settings.Jellyfin);
        services.AddSingleton(settings.WebAccess);

        services.AddDbContextFactory<CinegramDb>(options => options.UseSqlite(CinegramDb.ConnectionString(settings.Paths.Database)));
        services.AddSingleton<ITmdbLookup>(sp =>
        {
            var tmdb = sp.GetRequiredService<TmdbSettings>();
            return new TmdbIdentifier(new TmdbApi(tmdb.ApiKey, tmdb.Language));
        });
        services.AddSingleton<WatchedFiles>();
        services.AddSingleton<TransferCancellation>();
        services.AddSingleton<DownloadLiveTracker>();
        services.AddSingleton<TransferTasks>();
        services.AddSingleton<CatalogIdentifier>();
        services.AddSingleton<Catalog>();
        services.AddSingleton<SeriesVersions>();
        services.AddSingleton<DatabaseBackup>();
        services.AddSingleton(sp => new JellyfinProxy(sp.GetRequiredService<JellyfinSettings>()));
        services.AddSingleton(sp => new JellyfinStatusCheck(sp.GetRequiredService<JellyfinSettings>()));
        services.AddSingleton<SystemStatus>();
        if (settings.Jellyfin is { Url: { } jellyfinUrl, Token: { } jellyfinToken })
            services.AddSingleton<IJellyfinClient>(_ => new JellyfinClient(jellyfinUrl, jellyfinToken));
        services.AddSingleton(sp => new JellyfinSeriesDirectory(sp.GetService<IJellyfinClient>()));
        services.AddSingleton<TransferListing>();
        services.AddSingleton(sp => new CoverageReport(sp.GetRequiredService<Catalog>(), sp.GetService<IJellyfinClient>()));
        services.AddTitles(settings.Jellyfin);
        services.AddHostedService<StartupChecks>();
        if (settings.DatabaseBackup is { } databaseBackup)
        {
            services.AddSingleton(databaseBackup);
            services.AddSingleton<DatabaseBackupStatus>();
            services.AddSingleton(sp => new DatabaseBackupWriter(
                sp.GetRequiredService<DatabaseBackup>().WriteSnapshotAsync,
                settings.Paths.BotDatabase, settings.Paths.UserSession,
                sp.GetService<UserClientService>() is { } account ? account.ReadRunningSessionAsync : null));
            services.AddSingleton<DatabaseBackupService>();
            services.AddSingleton<IHostedService>(sp => sp.GetRequiredService<DatabaseBackupService>());
        }

        return services;
    }

    /// <summary>
    /// The bot, the account and every loop that works through them. Without Telegram settings none
    /// of it is registered and <see cref="TelegramStatus"/> says why.
    /// </summary>
    public static IServiceCollection AddTelegramBot(this IServiceCollection services, CinegramSettings settings)
    {
        var options = settings.Telegram;
        var problem = settings.TelegramProblem;
        if (options is null)
        {
            var disabled = new TelegramStatus();
            disabled.MarkDisabled(problem ?? "not configured");
            services.AddSingleton(disabled);
            Log.Error($"[Telegram] The bot will not start: {problem}. The web keeps working.");
            return services;
        }

        services.AddSingleton<TelegramStatus>();
        services.AddSingleton(options);
        services.AddSingleton(_ => new BotSession(settings.Paths.BotDatabase));
        services.AddSingleton(sp =>
        {
            var connection = new BotConnection(options, sp.GetRequiredService<BotSession>().Connection,
                sp.GetService<WTelegram.Client.TcpFactory>());
            settings.Transfers.Apply(connection.Bot.Client, "Bot", defaultParallelTransfers: 4);
            return connection;
        });
        services.AddSingleton(sp => sp.GetRequiredService<BotConnection>().Bot);
        services.AddSingleton<UserClientService>();
        services.AddSingleton<BotHeartbeat>();
        services.AddSingleton(sp => new AccountHeartbeat(sp.GetRequiredService<UserClientService>()));
        services.AddSingleton<TaskQueue>();
        services.AddSingleton<UploadEchoRegistry>();
        services.AddSingleton<IBotChatHistory>(sp => sp.GetRequiredService<UserClientService>());
        services.AddSingleton<UserMessageBackfill>();
        services.AddSingleton<UserMessageBackfillScheduler>();
        services.AddSingleton<INewFileSignal>(sp => sp.GetRequiredService<UserMessageBackfillScheduler>());
        services.AddSingleton<WatchedFileMessageRegistry>();
        services.AddSingleton<PendingActionHandler>();

        services.AddSingleton(sp =>
        {
            var bot = sp.GetRequiredService<WTelegram.Bot>();
            return new JellyfinSeriesIdentifier(
                sp.GetService<IJellyfinClient>(),
                async text => await bot.SendMessage(options.OwnerUserId, text, ParseMode.Html),
                pathMappings: settings.Jellyfin.PathMappings);
        });

        services.AddSingleton<WatchNotificationService>();
        services.AddSingleton<WatchedFolderService>();
        services.AddSingleton<DownloadNoticeTracker>();
        services.AddSingleton<IDownloadNoticeSender, TelegramDownloadNoticeSender>();
        services.AddSingleton<DownloadNotifier>();
        services.AddSingleton(sp => new DownloadPipeline(
            new DownloadSpaceGuard(DownloadSpaceGuard.FreeBytesOf, sp.GetRequiredService<TransferTuning>().DownloadSpaceReserveBytes),
            TimeSpan.FromSeconds(2)));
        services.AddSingleton<DownloadService>();
        services.AddSingleton<UploadService>();
        services.AddSingleton<PreviewService>();
        AddCommands(services);
        services.AddSingleton<CommandHandler>();
        services.AddSingleton<CallbackQueryHandler>();
        services.AddSingleton<FileHandler>();
        services.AddSingleton<MessageHandler>();
        services.AddSingleton<BotDispatcher>();

        services.AddSingleton<ITelegramStartupSteps, TelegramStartupSteps>();
        services.AddSingleton<TelegramStartup>();
        services.AddSingleton<IHostedService>(sp => sp.GetRequiredService<TelegramStartup>());

        AddLoop(services, "Downloader", sp => sp.GetRequiredService<DownloadService>().RunAsync);
        AddLoop(services, "Uploader", sp => sp.GetRequiredService<UploadService>().RunAsync);
        AddLoop(services, "WatchedFolder", sp => sp.GetRequiredService<WatchedFolderService>().RunAsync);
        AddLoop(services, "WatchResume", sp => sp.GetRequiredService<WatchNotificationService>().ResumeResolvedAsync,
            runsUntilShutdown: false);
        AddLoop(services, "Queue", sp => sp.GetRequiredService<TaskQueue>().StartProcessing);
        AddLoop(services, "UserMessageBackfill", sp => sp.GetRequiredService<UserMessageBackfill>().RunAtStartupAsync,
            runsUntilShutdown: false);
        AddLoop(services, "Heartbeat", sp => sp.GetRequiredService<BotHeartbeat>().RunAsync);
        AddLoop(services, "AccountHeartbeat", sp => sp.GetRequiredService<AccountHeartbeat>().RunAsync);

        if (settings.JellyfinBackup is { } backupOptions)
        {
            services.AddSingleton(backupOptions);
            services.AddSingleton<JellyfinBackupService>();
            AddLoop(services, "JellyfinBackup", sp => sp.GetRequiredService<JellyfinBackupService>().RunAsync);
        }

        return services;
    }

    /// <summary>The bot's commands, in the order the "/" menu and /help list them.</summary>
    private static void AddCommands(IServiceCollection services)
    {
        services.AddSingleton<ICommand, StartCommand>();
        services.AddSingleton<ICommand, VersionCommand>();
        services.AddSingleton<ICommand, MoviesCommand>();
        services.AddSingleton<ICommand, SeriesCommand>();
        services.AddSingleton<ICommand, SerieCommand>();
        services.AddSingleton<ICommand, MovieCommand>();
        services.AddSingleton<ICommand, SearchCommand>();
        services.AddSingleton<ICommand, QueueCommand>();
        services.AddSingleton<ICommand, OrphansCommand>();
        services.AddSingleton<ICommand, BackupCommand>();
        services.AddSingleton<ICommand, AddCommand>();
        services.AddSingleton<ICommand, ImportCommand>();
        services.AddSingleton<ICommand, ReidentifyWatchedFilesCommand>();
        services.AddSingleton<ICommand, RescanDownloadsCommand>();
        services.AddSingleton<ICommand, AuthCommand>();
    }

    /// <summary>
    /// Registered as plain <see cref="IHostedService"/> singletons: AddHostedService would keep only
    /// the first of several factories returning the same type.
    /// </summary>
    private static void AddLoop(IServiceCollection services, string name,
        Func<IServiceProvider, Func<CancellationToken, Task>> run, bool runsUntilShutdown = true) =>
        services.AddSingleton<IHostedService>(sp =>
            new AfterTelegramStarts(name, sp.GetRequiredService<TelegramStatus>(), run(sp), runsUntilShutdown));
}

/// <summary>The bot's own state database, kept open for the life of the process.</summary>
public sealed class BotSession : IDisposable
{
    public BotSession(string path) => Connection = new SqliteConnection($"Data Source={path}");

    public SqliteConnection Connection { get; }

    public void Dispose() => Connection.Dispose();
}
