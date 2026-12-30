using TL;
using Xunit;
using Cinegram.TelegramBot;

namespace Cinegram.Tests.TelegramBot;

public class AccountHeartbeatTests
{
    private readonly FakeAccountConnection _account = new();
    private readonly AccountHeartbeat _heartbeat;

    public AccountHeartbeatTests() => _heartbeat = new AccountHeartbeat(_account);

    private async Task CheckAsync(int times = 1)
    {
        for (var i = 0; i < times; i++)
            await _heartbeat.CheckAsync(CancellationToken.None);
    }

    [Fact]
    public async Task An_answering_account_is_only_probed()
    {
        await CheckAsync(3);

        Assert.Equal(3, _account.Probes);
        Assert.Equal(0, _account.Reconnects);
    }

    [Fact]
    public async Task A_single_missed_probe_is_tolerated_and_two_in_a_row_resume_the_session()
    {
        _account.ProbeResults.Enqueue(new TimeoutException());
        _account.ProbeResults.Enqueue(null);
        _account.ProbeResults.Enqueue(new TimeoutException());
        _account.ProbeResults.Enqueue(new TimeoutException());
        _account.ReconnectResults.Enqueue(true);

        await CheckAsync(2);
        Assert.Equal(0, _account.Reconnects);

        await CheckAsync(2);
        Assert.Equal(1, _account.Reconnects);
        Assert.Equal(AccountSession.Restored, _account.Session);
    }

    [Fact]
    public async Task A_session_telegram_stops_authorizing_is_resumed_at_once()
    {
        _account.ProbeResults.Enqueue(new RpcException(401, "AUTH_KEY_UNREGISTERED"));
        _account.ReconnectResults.Enqueue(true);

        await CheckAsync();

        Assert.Equal(1, _account.Reconnects);
        Assert.True(_account.IsAuthenticated);
    }

    [Fact]
    public async Task A_session_that_does_not_come_back_is_tried_again_after_a_growing_pause()
    {
        _account.ProbeResults.Enqueue(new RpcException(401, "AUTH_KEY_UNREGISTERED"));

        await CheckAsync();
        Assert.Equal(1, _account.Reconnects);
        Assert.False(_account.IsAuthenticated);

        await CheckAsync();
        Assert.Equal(1, _account.Reconnects);
        await CheckAsync();
        Assert.Equal(2, _account.Reconnects);

        await CheckAsync(3);
        Assert.Equal(2, _account.Reconnects);
        await CheckAsync();
        Assert.Equal(3, _account.Reconnects);
    }

    [Fact]
    public async Task A_session_that_failed_at_startup_is_resumed_once_it_can_be()
    {
        _account.Session = AccountSession.Failed;
        _account.IsAuthenticated = false;
        _account.ReconnectResults.Enqueue(true);

        await CheckAsync();

        Assert.Equal(1, _account.Reconnects);
        Assert.Equal(AccountSession.Restored, _account.Session);
    }

    [Fact]
    public async Task A_resume_that_throws_counts_as_one_that_failed()
    {
        _account.Session = AccountSession.Failed;
        _account.IsAuthenticated = false;
        _account.ReconnectFailure = new IOException("session file locked");

        await CheckAsync(2);

        Assert.Equal(1, _account.Reconnects);
    }

    [Theory]
    [InlineData(AccountSession.Missing)]
    [InlineData(AccountSession.NotChecked)]
    public async Task Without_a_saved_session_there_is_nothing_to_check(AccountSession session)
    {
        _account.Session = session;
        _account.IsAuthenticated = false;

        await CheckAsync(3);

        Assert.Equal(0, _account.Probes);
        Assert.Equal(0, _account.Reconnects);
    }
}
