using Cinegram.Infrastructure;
using Cinegram.Transfers;

namespace Cinegram.TelegramBot;

/// <summary>The real <see cref="ITelegramStartupSteps"/>, through the bot, the account and the transfer tables.</summary>
public sealed class TelegramStartupSteps : ITelegramStartupSteps
{
    private readonly BotDispatcher _dispatcher;
    private readonly UserClientService _userClient;
    private readonly TransferTasks _transfers;
    private readonly TelegramOptions _options;

    public TelegramStartupSteps(BotDispatcher dispatcher, UserClientService userClient, TransferTasks transfers,
        TelegramOptions options)
    {
        _dispatcher = dispatcher;
        _userClient = userClient;
        _transfers = transfers;
        _options = options;
    }

    public Task<string> ConnectBotAsync(CancellationToken ct) => _dispatcher.ConnectAsync();

    public async Task ResumeAccountAsync(string botUsername, CancellationToken ct)
    {
        if (!await _userClient.TryResumeSessionAsync(_options.ApiId, _options.ApiHash, botUsername))
            Log.Info($"[Startup] No saved user session. Authenticate with `{UserClientService.ReauthInstructions}`.");
    }

    public async Task RecoverInterruptedTransfersAsync(CancellationToken ct)
    {
        var (restartedDownloads, failedUploads) = await _transfers.RecoverInterruptedAsync(ct);
        if (restartedDownloads + failedUploads > 0)
            Log.Info($"[Startup] A restart cut off {restartedDownloads} download(s), queued again, and {failedUploads} upload(s), marked failed.");
    }

    public Task GreetOwnerAsync(CancellationToken ct) => _dispatcher.GreetOwnerAsync(ct);
}
