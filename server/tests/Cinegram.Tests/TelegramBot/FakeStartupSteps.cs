using Cinegram.TelegramBot;

namespace Cinegram.Tests.TelegramBot;

/// <summary>A startup that fails each step as many times as asked, and records the order of the calls.</summary>
public sealed class FakeStartupSteps : ITelegramStartupSteps
{
    public Queue<Exception> ConnectFailures { get; } = new();
    public Queue<Exception> RecoveryFailures { get; } = new();
    public Exception? ResumeFailure { get; init; }
    public Exception? GreetingFailure { get; init; }
    public List<string> Calls { get; } = [];

    public Task<string> ConnectBotAsync(CancellationToken ct)
    {
        Calls.Add("connect");
        return ConnectFailures.TryDequeue(out var error)
            ? Task.FromException<string>(error)
            : Task.FromResult("cinegram_bot");
    }

    public Task ResumeAccountAsync(string botUsername, CancellationToken ct)
    {
        Calls.Add($"resume @{botUsername}");
        return ResumeFailure is null ? Task.CompletedTask : Task.FromException(ResumeFailure);
    }

    public Task RecoverInterruptedTransfersAsync(CancellationToken ct)
    {
        Calls.Add("recover");
        return RecoveryFailures.TryDequeue(out var error) ? Task.FromException(error) : Task.CompletedTask;
    }

    public Task GreetOwnerAsync(CancellationToken ct)
    {
        Calls.Add("greet");
        return GreetingFailure is null ? Task.CompletedTask : Task.FromException(GreetingFailure);
    }
}
