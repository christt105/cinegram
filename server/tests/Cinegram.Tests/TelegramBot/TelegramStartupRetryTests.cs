using TL;
using Xunit;
using Cinegram.Infrastructure;
using Cinegram.TelegramBot;

namespace Cinegram.Tests.TelegramBot;

public class TelegramStartupRetryTests
{
    private readonly TelegramStatus _status = new();
    private readonly List<(int Attempt, TelegramStatus.State State, string? Problem)> _pauses = [];

    private TelegramStartup Startup(FakeStartupSteps steps) =>
        new(steps, _status, attempt =>
        {
            _pauses.Add((attempt, _status.Current, _status.Problem));
            return TimeSpan.Zero;
        });

    private static async Task RunAsync(TelegramStartup startup)
    {
        await startup.StartAsync(CancellationToken.None);
        await startup.ExecuteTask!.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task A_bot_that_fails_to_connect_twice_starts_on_the_third_attempt()
    {
        var steps = new FakeStartupSteps();
        steps.ConnectFailures.Enqueue(new HttpRequestException("Network is unreachable"));
        steps.ConnectFailures.Enqueue(new TimeoutException("The operation has timed out."));
        var startup = Startup(steps);

        await RunAsync(startup);

        Assert.Equal(TelegramStatus.State.Ready, _status.Current);
        Assert.Null(_status.Problem);
        Assert.Equal(["connect", "connect", "connect", "resume @cinegram_bot", "recover", "greet"], steps.Calls);
        Assert.Equal(
            [
                (1, TelegramStatus.State.Starting, "Connecting the bot failed 1 time(s): Network is unreachable"),
                (2, TelegramStatus.State.Starting, "Connecting the bot failed 2 time(s): The operation has timed out."),
            ],
            _pauses);
        Assert.Equal(LoopState.Done, startup.Status.State);
    }

    [Theory]
    [InlineData(400, "ACCESS_TOKEN_INVALID")]
    [InlineData(401, "ACCESS_TOKEN_EXPIRED")]
    [InlineData(400, "API_ID_INVALID")]
    public async Task A_rejected_credential_fails_the_startup_without_retrying(int code, string message)
    {
        var steps = new FakeStartupSteps();
        steps.ConnectFailures.Enqueue(new RpcException(code, message));

        await RunAsync(Startup(steps));

        Assert.Equal(TelegramStatus.State.Failed, _status.Current);
        Assert.Equal(message, _status.Problem);
        Assert.Equal(["connect"], steps.Calls);
        Assert.Empty(_pauses);
    }

    [Fact]
    public async Task A_failed_recovery_is_retried_without_connecting_the_bot_again_and_is_reported_meanwhile()
    {
        var steps = new FakeStartupSteps();
        steps.RecoveryFailures.Enqueue(new InvalidOperationException("database is locked"));
        steps.RecoveryFailures.Enqueue(new InvalidOperationException("database is locked"));

        await RunAsync(Startup(steps));

        Assert.Equal(["connect", "resume @cinegram_bot", "recover", "recover", "recover", "greet"], steps.Calls);
        Assert.Equal(
            "Recovering interrupted transfers failed 2 time(s): database is locked",
            _pauses[^1].Problem);
        Assert.All(_pauses, pause => Assert.Equal(TelegramStatus.State.Starting, pause.State));
        Assert.Equal(TelegramStatus.State.Ready, _status.Current);
    }

    [Fact]
    public async Task The_greeting_comes_after_the_handlers_and_cannot_undo_the_startup()
    {
        var steps = new FakeStartupSteps { GreetingFailure = new RpcException(403, "USER_IS_BLOCKED") };
        var startup = Startup(steps);

        await RunAsync(startup);

        Assert.Equal(TelegramStatus.State.Ready, _status.Current);
        Assert.Equal("greet", steps.Calls[^1]);
        Assert.Equal(LoopState.Done, startup.Status.State);
    }

    [Fact]
    public async Task An_account_that_cannot_be_resumed_does_not_hold_the_bot_back()
    {
        var steps = new FakeStartupSteps { ResumeFailure = new IOException("session file locked") };

        await RunAsync(Startup(steps));

        Assert.Equal(TelegramStatus.State.Ready, _status.Current);
        Assert.Equal(["connect", "resume @cinegram_bot", "recover", "greet"], steps.Calls);
    }

    [Fact]
    public void The_pause_between_attempts_doubles_up_to_the_cap()
    {
        Assert.Equal(TimeSpan.FromSeconds(5), TelegramStartup.RetryDelay(1));
        Assert.Equal(TimeSpan.FromSeconds(10), TelegramStartup.RetryDelay(2));
        Assert.Equal(TimeSpan.FromSeconds(40), TelegramStartup.RetryDelay(4));
        Assert.Equal(TelegramStartup.MaxRetryDelay, TelegramStartup.RetryDelay(10));
        Assert.Equal(TelegramStartup.MaxRetryDelay, TelegramStartup.RetryDelay(1000));
    }

    [Fact]
    public void A_settled_bot_ignores_a_late_retry_report()
    {
        _status.MarkReady();
        _status.MarkRetrying("Connecting the bot failed 1 time(s): late");

        Assert.Equal(TelegramStatus.State.Ready, _status.Current);
        Assert.Null(_status.Problem);
    }
}
