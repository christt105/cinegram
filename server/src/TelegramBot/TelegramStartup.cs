using Cinegram.Infrastructure;

namespace Cinegram.TelegramBot;

/// <summary>
/// Brings the bot up: connects and starts taking updates, resumes the account's saved session and
/// puts back the transfers a restart cut off. Only then is <see cref="TelegramStatus"/> ready, so
/// no queue claims a task before that recovery.
/// <para>
/// A step that fails is tried again with a growing pause, so a network that is down at boot only
/// delays the bot; <see cref="TelegramStatus.Problem"/> says what it is waiting on meanwhile. Only a
/// bot token or api id that Telegram rejects fails the startup for good. The greeting to the owner
/// comes last and cannot undo any of it.
/// </para>
/// </summary>
public sealed class TelegramStartup : SupervisedBackgroundService
{
    /// <summary>The pause before the first retry; each further one doubles it up to <see cref="MaxRetryDelay"/>.</summary>
    public static readonly TimeSpan FirstRetryDelay = TimeSpan.FromSeconds(5);

    public static readonly TimeSpan MaxRetryDelay = TimeSpan.FromMinutes(5);

    /// <summary>How long the greeting may take; past that the bot simply goes on without it.</summary>
    public static readonly TimeSpan GreetingTimeout = TimeSpan.FromSeconds(30);

    private readonly ITelegramStartupSteps _steps;
    private readonly TelegramStatus _status;
    private readonly Func<int, TimeSpan> _retryDelay;

    /// <param name="retryDelay">The pause after the given failed attempt (1 for the first); <see cref="RetryDelay"/> by default.</param>
    public TelegramStartup(ITelegramStartupSteps steps, TelegramStatus status, Func<int, TimeSpan>? retryDelay = null)
    {
        _steps = steps;
        _status = status;
        _retryDelay = retryDelay ?? RetryDelay;
    }

    public override string Name => "Telegram";

    protected override bool RunsUntilShutdown => false;

    public static TimeSpan RetryDelay(int failedAttempts)
    {
        var doublings = Math.Clamp(failedAttempts - 1, 0, 16);
        var delay = FirstRetryDelay * Math.Pow(2, doublings);
        return delay < MaxRetryDelay ? delay : MaxRetryDelay;
    }

    protected override async Task RunAsync(CancellationToken stoppingToken)
    {
        string botUsername;
        try
        {
            botUsername = await RetryAsync("connecting the bot", _steps.ConnectBotAsync, stoppingToken);
        }
        catch (Exception ex) when (TelegramErrors.IsInvalidCredential(ex))
        {
            Log.Error("[Startup] Telegram rejected the bot's credentials; check TELEGRAM_BOT_TOKEN, TELEGRAM_API_ID and TELEGRAM_API_HASH", ex);
            _status.MarkFailed(ex.Message);
            return;
        }

        try
        {
            await _steps.ResumeAccountAsync(botUsername, stoppingToken);
        }
        catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
        {
            Log.Error("[Startup] Could not resume the account session; transfers go through the bot", ex);
        }

        await RetryAsync("recovering interrupted transfers", async ct =>
        {
            await _steps.RecoverInterruptedTransfersAsync(ct);
            return true;
        }, stoppingToken);

        _status.MarkReady();

        try
        {
            await _steps.GreetOwnerAsync(stoppingToken).WaitAsync(GreetingTimeout, stoppingToken);
        }
        catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
        {
            Log.Warning($"[Startup] Could not greet the owner (has the owner started the bot, or blocked it?): {ex.Message}");
        }
    }

    /// <summary>Runs a step until it succeeds; a rejected credential is thrown at once.</summary>
    private async Task<T> RetryAsync<T>(string step, Func<CancellationToken, Task<T>> run, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                var result = await run(ct);
                if (attempt > 1)
                    Log.Info($"[Startup] {Capitalize(step)} succeeded on attempt {attempt}.");
                return result;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested && !TelegramErrors.IsInvalidCredential(ex))
            {
                _status.MarkRetrying($"{Capitalize(step)} failed {attempt} time(s): {ex.Message}");
                var delay = _retryDelay(attempt);
                Log.Warning($"[Startup] Attempt {attempt} at {step} failed, retrying in {delay.TotalSeconds:0} s: {ex.Message}");
                await Task.Delay(delay, ct);
            }
        }
    }

    private static string Capitalize(string text) => char.ToUpperInvariant(text[0]) + text[1..];
}
