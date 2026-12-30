using System.Data.Common;
using System.Net;
using System.Net.Sockets;

namespace Cinegram.TelegramBot;

/// <summary>
/// Owns the <see cref="WTelegram.Bot"/> and logs its client in before anything uses the bot.
/// <para>
/// The bot logs itself in once, on its first call, and keeps that outcome for good: a first call made
/// without a network breaks it until the process restarts. Its client can be connected again after a
/// failure, so the retries go through <see cref="LogInAsync"/> and the bot is only called once that
/// has worked.
/// </para>
/// </summary>
public sealed class BotConnection
{
    private readonly string _botToken;
    private readonly WTelegram.Client.TcpFactory _dial;
    private string? _lastEndpoint;
    private bool _attempted;

    /// <param name="dial">Opens the TCP connections; a plain <see cref="TcpClient"/> by default.</param>
    public BotConnection(TelegramOptions options, DbConnection database, WTelegram.Client.TcpFactory? dial = null)
    {
        _botToken = options.BotToken;
        Bot = new WTelegram.Bot(what => what switch
        {
            "api_id" => options.ApiId.ToString(),
            "api_hash" => options.ApiHash,
            "bot_token" => options.BotToken,
            "device_model" => "server",
            "server_address" => _lastEndpoint,
            _ => null,
        }, database);
        _dial = dial ?? Bot.Client.TcpHandler;
        Bot.Client.TcpHandler = DialAsync;
    }

    public WTelegram.Bot Bot { get; }

    /// <summary>
    /// Connects and logs the bot's client in. After a failure it can be called again: the client
    /// remembers its failed connection, so it is reset first, keeping the saved session.
    /// </summary>
    public async Task LogInAsync()
    {
        if (_attempted)
            await Bot.Client.ResetAsync(resetUser: false, resetSessions: false);
        _attempted = true;

        await Bot.Client.LoginBotIfNeeded(_botToken);
    }

    /// <summary>
    /// Remembers the address so it is also the answer to <c>server_address</c>. With no address of the
    /// session's data centre reachable, the client asks for another one and by default moves to data
    /// centre 2, where the bot may not be logged in, and stays there on later attempts. An address it
    /// has already tried makes it give up instead, still on its own data centre.
    /// </summary>
    private Task<TcpClient> DialAsync(string host, int port)
    {
        _lastEndpoint = new IPEndPoint(IPAddress.Parse(host), port).ToString();
        return _dial(host, port);
    }
}
