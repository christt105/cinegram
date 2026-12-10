using Cinegram.Backups;
using Cinegram.Infrastructure;
using Cinegram.TelegramBot;

namespace Cinegram.Health;

/// <summary>
/// The state of the bot, the account and every loop that works through them, with the verdict
/// the container's health check acts on. Only what stops the bot from doing its job counts as a
/// problem: a bot disabled on purpose or an account without a saved session do not.
/// </summary>
public sealed record HealthReport(
    HealthVerdict Status,
    IReadOnlyList<string> Problems,
    IReadOnlyList<string> Warnings,
    BotReport Bot,
    AccountReport? Account,
    IReadOnlyList<LoopReport> Loops,
    DatabaseBackupState? DatabaseBackup = null)
{
    /// <summary>How long the bot may take to start before that counts as a problem.</summary>
    public static readonly TimeSpan StartupGrace = TimeSpan.FromMinutes(5);

    /// <summary>How long Telegram may go without answering the bot's or the account's heartbeat.</summary>
    public static readonly TimeSpan SilenceLimit = TimeSpan.FromMinutes(3);

    public bool Healthy => Problems.Count == 0;

    /// <param name="databaseBackup">The periodic database backup's latest outcome, when it is configured.
    /// A failed run is a warning: the bot keeps working without it.</param>
    public static HealthReport Build(BotReport bot, AccountReport? account, IReadOnlyList<LoopReport> loops,
        DateTimeOffset now, DatabaseBackupState? databaseBackup = null)
    {
        var problems = new List<string>();
        var warnings = new List<string>();
        bot = bot with
        {
            Answering = bot.State == TelegramStatus.State.Ready && bot.LastAnswer is { } last
                ? now - last <= SilenceLimit
                : null,
        };
        if (account is not null)
        {
            account = account with
            {
                Answering = bot.State == TelegramStatus.State.Ready && account.Session == AccountSession.Restored
                            && account.LastAnswer is { } lastAccountAnswer
                    ? now - lastAccountAnswer <= SilenceLimit
                    : null,
            };
        }

        switch (bot.State)
        {
            case TelegramStatus.State.Failed:
                problems.Add($"The bot failed to start: {bot.Problem}");
                break;
            case TelegramStatus.State.Starting when now - bot.Since > StartupGrace:
                problems.Add($"The bot has been starting for more than {StartupGrace.TotalMinutes:0} minutes"
                             + (bot.Problem is { } stillRetrying ? $": {stillRetrying}" : ""));
                break;
            case TelegramStatus.State.Starting when bot.Problem is { } retrying:
                warnings.Add($"The bot is still starting: {retrying}");
                break;
            case TelegramStatus.State.Ready when bot.Answering == false:
                problems.Add($"Telegram has not answered the bot since {bot.LastAnswer:yyyy-MM-dd HH:mm:ss} UTC");
                break;
            case TelegramStatus.State.Disabled:
                warnings.Add($"The bot is disabled: {bot.Problem}");
                break;
        }

        foreach (var loop in loops)
        {
            if (loop.State == LoopState.Crashed)
                problems.Add($"{loop.Name} stopped by an error: {loop.Problem}");
            else if (loop.State == LoopState.Stopped)
                problems.Add($"{loop.Name} stopped before shutdown");
        }

        if (account?.Answering == false)
            problems.Add($"Telegram has not answered the account since {account.LastAnswer:yyyy-MM-dd HH:mm:ss} UTC");
        else if (account?.Session == AccountSession.Missing)
            warnings.Add("No saved account session: transfers go through the bot alone");
        else if (account?.Session == AccountSession.Failed)
            warnings.Add($"The account session could not be resumed: {account.Problem}");

        if (databaseBackup?.Problem is { } backupProblem)
            warnings.Add($"The last database backup failed: {backupProblem}");

        var status = problems.Count > 0 ? HealthVerdict.Unhealthy
            : bot.State == TelegramStatus.State.Starting ? HealthVerdict.Starting
            : bot.State == TelegramStatus.State.Disabled ? HealthVerdict.Disabled
            : HealthVerdict.Ok;

        return new HealthReport(status, problems, warnings, bot, account, loops, databaseBackup);
    }
}

public enum HealthVerdict
{
    Ok,
    Starting,
    /// <summary>The bot is off on purpose (no Telegram settings); the web works.</summary>
    Disabled,
    Unhealthy,
}

/// <param name="LastAnswer">When Telegram last answered the bot's heartbeat; null until it starts.</param>
/// <param name="Answering">Whether that was recent enough; filled in by <see cref="HealthReport.Build"/>.</param>
public sealed record BotReport(TelegramStatus.State State, string? Problem, DateTimeOffset Since,
    DateTimeOffset? LastAnswer, bool? Answering = null);

/// <param name="LastAnswer">When Telegram last answered the account's session; null until it is restored.</param>
/// <param name="Answering">Whether that was recent enough; filled in by <see cref="HealthReport.Build"/>.</param>
public sealed record AccountReport(AccountSession Session, bool Premium, string? Problem,
    DateTimeOffset? LastAnswer = null, bool? Answering = null);

public sealed record LoopReport(string Name, LoopState State, string? Problem, DateTimeOffset Since);
