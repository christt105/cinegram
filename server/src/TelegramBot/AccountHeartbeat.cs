using Cinegram.Infrastructure;

namespace Cinegram.TelegramBot;

/// <summary>
/// Checks every minute that the account still answers a request that needs its session, so the
/// health report and the transfers see a session that broke while running, not only one that
/// failed at startup. A session that Telegram stops authorizing, or that misses
/// <see cref="MissesBeforeReconnect"/> checks in a row, is resumed again from the saved file, which
/// is what a restart used to be needed for. While it is down, transfers go through the bot, and
/// another resume is tried after a pause that doubles up to <see cref="MaxChecksBetweenReconnects"/> checks.
/// </summary>
public sealed class AccountHeartbeat
{
    public static readonly TimeSpan Interval = BotHeartbeat.Interval;
    public static readonly TimeSpan Timeout = BotHeartbeat.Timeout;

    public const int MissesBeforeReconnect = 2;
    public const int MaxChecksBetweenReconnects = 30;

    private readonly IAccountConnection _account;
    private int _misses;
    private int _failedReconnects;
    private int _checksUntilReconnect;

    public AccountHeartbeat(IAccountConnection account) => _account = account;

    public async Task RunAsync(CancellationToken stoppingToken)
    {
        while (true)
        {
            await Task.Delay(Interval, stoppingToken);
            await CheckAsync(stoppingToken);
        }
    }

    /// <summary>One check: probes a restored session, or resumes a lost one when its turn comes.</summary>
    public async Task CheckAsync(CancellationToken ct)
    {
        switch (_account.Session)
        {
            case AccountSession.NotChecked or AccountSession.Missing:
                return;
            case AccountSession.Restored when _account.IsAuthenticated:
                await ProbeAsync(ct);
                return;
            default:
                if (--_checksUntilReconnect <= 0)
                    await ReconnectAsync(ct);
                return;
        }
    }

    private async Task ProbeAsync(CancellationToken ct)
    {
        try
        {
            await _account.ProbeAsync(Timeout, ct);
            if (_misses > 0)
                Log.Info("[AccountHeartbeat] The account answers again.");
            _misses = 0;
            return;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _misses++;
            if (_misses == 1)
                Log.Warning($"[AccountHeartbeat] The account did not answer: {ex.Message}");
            if (!TelegramErrors.IsUnauthorized(ex) && _misses < MissesBeforeReconnect)
                return;
        }

        await ReconnectAsync(ct);
    }

    private async Task ReconnectAsync(CancellationToken ct)
    {
        Log.Info("[AccountHeartbeat] Resuming the account session again.");
        bool restored;
        try
        {
            restored = await _account.ReconnectAsync(ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            Log.Error("[AccountHeartbeat] Resuming the account session threw", ex);
            restored = false;
        }

        if (restored)
        {
            Log.Info("[AccountHeartbeat] The account session is back.");
            _misses = 0;
            _failedReconnects = 0;
            _checksUntilReconnect = 0;
            return;
        }

        _failedReconnects++;
        _checksUntilReconnect = Math.Min(1 << Math.Min(_failedReconnects, 10), MaxChecksBetweenReconnects);
        Log.Warning($"[AccountHeartbeat] The account session did not come back; transfers go through the bot. Next try in {_checksUntilReconnect} minute(s).");
    }
}
