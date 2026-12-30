using Cinegram.TelegramBot;

namespace Cinegram.Tests.TelegramBot;

/// <summary>An account whose probes and resumes answer as the test queues them.</summary>
public sealed class FakeAccountConnection : IAccountConnection
{
    public AccountSession Session { get; set; } = AccountSession.Restored;
    public bool IsAuthenticated { get; set; } = true;
    public Queue<Exception?> ProbeResults { get; } = new();
    public Queue<bool> ReconnectResults { get; } = new();
    public Exception? ReconnectFailure { get; set; }
    public int Probes { get; private set; }
    public int Reconnects { get; private set; }

    public Task ProbeAsync(TimeSpan timeout, CancellationToken ct)
    {
        Probes++;
        return ProbeResults.TryDequeue(out var error) && error is not null
            ? Task.FromException(error)
            : Task.CompletedTask;
    }

    public Task<bool> ReconnectAsync(CancellationToken ct)
    {
        Reconnects++;
        if (ReconnectFailure is not null)
            return Task.FromException<bool>(ReconnectFailure);
        var restored = ReconnectResults.TryDequeue(out var result) && result;
        Session = restored ? AccountSession.Restored : AccountSession.Failed;
        IsAuthenticated = restored;
        return Task.FromResult(restored);
    }
}
