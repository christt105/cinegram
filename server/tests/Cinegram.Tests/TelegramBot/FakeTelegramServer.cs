using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using TL;

namespace Cinegram.Tests.TelegramBot;

/// <summary>
/// A data centre on localhost that speaks just enough MTProto for a real <see cref="WTelegram.Bot"/>
/// with a saved session to start, behind a network that can be down.
/// </summary>
public sealed class FakeTelegramServer : IAsyncDisposable
{
    private const uint InvokeWithLayer = 0xDA9B0D0D;
    private const uint GetUsers = 0x0D91A548;
    private const uint ImportBotAuthorization = 0x67A3FF2C;
    private const uint GetState = 0xEDD4882A;
    private const uint SetBotCommands = 0x0517165A;
    private const uint Container = 0x73F1F8DC;
    private const uint RpcResult = 0xF35C6D01;
    private const uint Vector = 0x1CB5C415;
    private const uint True = 0x997275B5;

    private static readonly uint[] Unanswered = [0x62D6B459, 0xF3427B8C, 0xB921BD04];

    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stopping = new();
    private readonly MtProtoCipher _cipher;
    private readonly DcOption _dataCentre;
    private readonly long _botId;
    private readonly Task _accepting;
    private long _lastMessageId;

    public FakeTelegramServer(byte[] authKey, DcOption dataCentre, long botId)
    {
        _cipher = new MtProtoCipher(authKey);
        _dataCentre = dataCentre;
        _botId = botId;
        _listener.Start();
        _accepting = AcceptAsync();
    }

    public bool Reachable { get; set; } = true;

    /// <summary>How many of the next connections are closed as soon as they open.</summary>
    public int ConnectionsToDrop { get; set; }

    /// <summary>What Telegram answers to a request instead of its result, by constructor.</summary>
    public ConcurrentDictionary<uint, RpcError> Rejections { get; } = new();

    /// <summary>Every address the client tried, whether or not the network was up.</summary>
    public ConcurrentQueue<string> Dialed { get; } = new();

    public ConcurrentQueue<uint> Requests { get; } = new();

    public ConcurrentQueue<Exception> Errors { get; } = new();

    public void RejectConnections(int code, string message) => Reject(InvokeWithLayer, code, message);

    public void RejectBotToken(int code, string message) => Reject(ImportBotAuthorization, code, message);

    public bool RegisteredCommands => Requests.Contains(SetBotCommands);

    public async Task<TcpClient> DialAsync(string host, int port)
    {
        Dialed.Enqueue($"{host}:{port}");
        if (!Reachable)
            throw new SocketException((int)SocketError.NetworkUnreachable);

        var client = new TcpClient();
        await client.ConnectAsync((IPEndPoint)_listener.LocalEndpoint);
        return client;
    }

    public async ValueTask DisposeAsync()
    {
        await _stopping.CancelAsync();
        _listener.Stop();
        await _accepting;
        _stopping.Dispose();
    }

    private void Reject(uint request, int code, string message) =>
        Rejections[request] = new RpcError { error_code = code, error_message = message };

    private async Task AcceptAsync()
    {
        var connections = new List<Task>();
        try
        {
            while (true)
                connections.Add(ServeAsync(await _listener.AcceptTcpClientAsync(_stopping.Token)));
        }
        catch (Exception) when (_stopping.IsCancellationRequested)
        {
        }

        await Task.WhenAll(connections);
    }

    private async Task ServeAsync(TcpClient client)
    {
        using var _ = client;
        if (ConnectionsToDrop > 0)
        {
            ConnectionsToDrop--;
            return;
        }

        try
        {
            var stream = client.GetStream();
            var preamble = new byte[64];
            await stream.ReadExactlyAsync(preamble, _stopping.Token);
            var reversed = preamble[8..56].Reverse().ToArray();
            using var incoming = new AesCtr(preamble[8..40], preamble[40..56]);
            using var outgoing = new AesCtr(reversed[..32], reversed[32..]);
            incoming.Apply(preamble);

            while (true)
            {
                var length = new byte[4];
                await stream.ReadExactlyAsync(length, _stopping.Token);
                incoming.Apply(length);
                var packet = new byte[BitConverter.ToInt32(length)];
                await stream.ReadExactlyAsync(packet, _stopping.Token);
                incoming.Apply(packet);

                foreach (var answer in Answer(_cipher.Decrypt(packet)))
                {
                    var encrypted = _cipher.Encrypt(answer);
                    byte[] frame = [.. BitConverter.GetBytes(encrypted.Length), .. encrypted];
                    outgoing.Apply(frame);
                    await stream.WriteAsync(frame, _stopping.Token);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            Errors.Enqueue(ex);
        }
    }

    private IEnumerable<byte[]> Answer(byte[] message)
    {
        var saltAndSession = message[..16];
        var messageId = BitConverter.ToInt64(message, 16);
        foreach (var (requestId, request) in Requested(messageId, message[32..]))
        {
            if (Unanswered.Contains(request))
                continue;
            Requests.Enqueue(request);

            using var body = new MemoryStream();
            using var writer = new BinaryWriter(body);
            writer.Write(RpcResult);
            writer.Write(requestId);
            WriteResult(writer, request);

            _lastMessageId = Math.Max(_lastMessageId + 4, (DateTimeOffset.UtcNow.ToUnixTimeSeconds() << 32) | 1);
            yield return
            [
                .. saltAndSession, .. BitConverter.GetBytes(_lastMessageId), .. BitConverter.GetBytes(1),
                .. BitConverter.GetBytes((int)body.Length), .. body.ToArray(),
            ];
        }
    }

    private static IEnumerable<(long Id, uint Request)> Requested(long messageId, byte[] body)
    {
        var constructor = BitConverter.ToUInt32(body);
        if (constructor != Container)
        {
            yield return (messageId, constructor);
            yield break;
        }

        var at = 8;
        for (var left = BitConverter.ToInt32(body, 4); left > 0; left--)
        {
            yield return (BitConverter.ToInt64(body, at), BitConverter.ToUInt32(body, at + 16));
            at += 16 + BitConverter.ToInt32(body, at + 12);
        }
    }

    private void WriteResult(BinaryWriter writer, uint request)
    {
        if (Rejections.TryGetValue(request, out var rejection))
        {
            writer.WriteTLObject(rejection);
            return;
        }

        switch (request)
        {
            case InvokeWithLayer:
                writer.WriteTLObject(new Config
                {
                    date = DateTime.UtcNow,
                    expires = DateTime.UtcNow.AddHours(1),
                    this_dc = _dataCentre.id,
                    dc_options = [_dataCentre],
                });
                break;
            case GetUsers:
                writer.Write(Vector);
                writer.Write(1);
                writer.WriteTLObject(new User
                {
                    flags = User.Flags.self | User.Flags.bot | User.Flags.has_access_hash
                        | User.Flags.has_first_name | User.Flags.has_username,
                    id = _botId,
                    access_hash = 1,
                    first_name = "Cinegram",
                    username = "cinegram_bot",
                });
                break;
            case GetState:
                writer.WriteTLObject(new Updates_State { pts = 1, date = DateTime.UtcNow, seq = 1 });
                break;
            case SetBotCommands:
                writer.Write(True);
                break;
            default:
                writer.WriteTLObject(new RpcError { error_code = 400, error_message = "NOT_FAKED" });
                break;
        }
    }
}
