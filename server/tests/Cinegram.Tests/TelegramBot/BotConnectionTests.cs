using System.Net.Sockets;
using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using TL;
using Xunit;
using Cinegram.Data;
using Cinegram.TelegramBot;

namespace Cinegram.Tests.TelegramBot;

/// <summary>The startup with the real <see cref="WTelegram.Bot"/> against a local server.</summary>
public sealed class BotConnectionTests : IAsyncLifetime
{
    private const int ApiId = 12345;
    private const string ApiHash = "0123456789abcdef0123456789abcdef";
    private const long BotId = 123;
    private const string BotToken = "123:token";
    private const string SavedAddress = "149.154.167.91:443";

    private static readonly DcOption DataCentre = new() { id = 4, ip_address = "149.154.167.91", port = 443 };

    private readonly string _dir = Directory.CreateTempSubdirectory("cinegram-bot-connection-test-").FullName;
    private readonly byte[] _authKey = RandomNumberGenerator.GetBytes(256);
    private readonly List<int> _failedAttempts = [];
    private readonly FakeTelegramServer _server;
    private readonly CinegramSettings _settings;

    public BotConnectionTests()
    {
        _server = new FakeTelegramServer(_authKey, DataCentre, BotId);
        _settings = CinegramSettings.Read(new Dictionary<string, string?>
        {
            ["TELEGRAM_API_ID"] = ApiId.ToString(),
            ["TELEGRAM_API_HASH"] = ApiHash,
            ["TELEGRAM_BOT_TOKEN"] = BotToken,
            ["TELEGRAM_AUTH_USER_ID"] = "111",
        }.GetValueOrDefault, _dir);
    }

    public async Task InitializeAsync() => await DatabaseSchema.MigrateAsync(_settings.Paths.Database);

    public async Task DisposeAsync()
    {
        await _server.DisposeAsync();
        SqliteConnection.ClearAllPools();
        Directory.Delete(_dir, recursive: true);
    }

    private void SaveSession(string path, long userId = BotId) =>
        SavedBotSession.Write(path, ApiId, ApiHash, _authKey, DataCentre, userId);

    private async Task<TelegramStatus> StartAsync(Action<int>? onFailedAttempt = null)
    {
        await using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<WTelegram.Client.TcpFactory>(_server.DialAsync)
            .AddCinegramCore(_settings)
            .AddTelegramBot(_settings)
            .BuildServiceProvider();
        var status = services.GetRequiredService<TelegramStatus>();
        var startup = new TelegramStartup(services.GetRequiredService<ITelegramStartupSteps>(), status, attempt =>
        {
            _failedAttempts.Add(attempt);
            onFailedAttempt?.Invoke(attempt);
            return TimeSpan.Zero;
        });

        await startup.StartAsync(CancellationToken.None);
        try
        {
            await startup.ExecuteTask!.WaitAsync(TimeSpan.FromSeconds(20));
        }
        finally
        {
            await startup.StopAsync(CancellationToken.None);
        }

        Assert.Empty(_server.Errors);
        return status;
    }

    [Fact]
    public async Task A_bot_started_without_a_network_connects_once_the_network_is_back()
    {
        SaveSession(_settings.Paths.BotDatabase);
        _server.Reachable = false;

        var status = await StartAsync(attempt => _server.Reachable = attempt == 3);

        Assert.Equal(TelegramStatus.State.Ready, status.Current);
        Assert.Equal([1, 2, 3], _failedAttempts);
        Assert.True(_server.RegisteredCommands);
        Assert.Equal([SavedAddress, SavedAddress, SavedAddress, SavedAddress], _server.Dialed);
    }

    [Fact]
    public async Task A_connection_dropped_while_logging_in_is_made_again()
    {
        SaveSession(_settings.Paths.BotDatabase);
        _server.ConnectionsToDrop = 1;

        var status = await StartAsync();

        Assert.Equal(TelegramStatus.State.Ready, status.Current);
        Assert.True(_server.RegisteredCommands);
        Assert.All(_server.Dialed, address => Assert.Equal(SavedAddress, address));
    }

    [Fact]
    public async Task A_first_run_without_a_network_dials_again_on_every_attempt()
    {
        _server.Reachable = false;
        var connection = new BotConnection(_settings.Telegram!, new SqliteConnection($"Data Source={_settings.Paths.BotDatabase}"),
            _server.DialAsync);
        using var bot = connection.Bot;

        for (var attempt = 1; attempt <= 3; attempt++)
        {
            await Assert.ThrowsAsync<SocketException>(connection.LogInAsync);
            Assert.Equal(attempt, _server.Dialed.Count);
        }

        Assert.Single(_server.Dialed.Distinct());
    }

    [Theory]
    [InlineData(400, "ACCESS_TOKEN_INVALID")]
    [InlineData(401, "ACCESS_TOKEN_EXPIRED")]
    public async Task A_rejected_token_fails_the_startup_at_once(int code, string message)
    {
        SaveSession(_settings.Paths.BotDatabase, userId: 0);
        _server.RejectBotToken(code, message);

        var status = await StartAsync();

        Assert.Equal((TelegramStatus.State.Failed, message), (status.Current, status.Problem));
        Assert.Empty(_failedAttempts);
    }

    [Fact]
    public async Task An_api_id_rejected_once_the_network_is_back_fails_the_startup_at_once()
    {
        SaveSession(_settings.Paths.BotDatabase);
        _server.Reachable = false;
        _server.RejectConnections(400, "API_ID_INVALID");

        var status = await StartAsync(_ => _server.Reachable = true);

        Assert.Equal((TelegramStatus.State.Failed, "API_ID_INVALID"), (status.Current, status.Problem));
        Assert.Equal([1], _failedAttempts);
    }

    [Fact]
    public async Task A_bot_called_before_its_client_is_logged_in_never_connects_again()
    {
        var path = Path.Combine(_dir, "unprotected.db");
        SaveSession(path);
        _server.Reachable = false;
        using var bot = new WTelegram.Bot(BotToken, ApiId, ApiHash, new SqliteConnection($"Data Source={path}"));
        bot.Client.TcpHandler = _server.DialAsync;
        await Assert.ThrowsAsync<SocketException>(bot.GetMe);
        var dialed = _server.Dialed.Count;

        _server.Reachable = true;

        await Assert.ThrowsAsync<SocketException>(bot.GetMe);
        Assert.Equal(dialed, _server.Dialed.Count);
    }
}
