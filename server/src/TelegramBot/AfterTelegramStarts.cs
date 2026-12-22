using Cinegram.Infrastructure;

namespace Cinegram.TelegramBot;

/// <summary>
/// A background loop that needs the bot: it starts once <see cref="TelegramStartup"/> is done, and
/// not at all when the bot is disabled or failed to start.
/// </summary>
public sealed class AfterTelegramStarts : SupervisedBackgroundService
{
    private readonly TelegramStatus _status;
    private readonly Func<CancellationToken, Task> _run;
    private readonly bool _runsUntilShutdown;

    public AfterTelegramStarts(string name, TelegramStatus status, Func<CancellationToken, Task> run,
        bool runsUntilShutdown = true)
    {
        Name = name;
        _status = status;
        _run = run;
        _runsUntilShutdown = runsUntilShutdown;
    }

    public override string Name { get; }

    protected override bool RunsUntilShutdown => _runsUntilShutdown;

    protected override Task<bool> WaitToStartAsync(CancellationToken stoppingToken) =>
        _status.WaitUntilSettledAsync(stoppingToken);

    protected override Task RunAsync(CancellationToken stoppingToken) => _run(stoppingToken);
}
