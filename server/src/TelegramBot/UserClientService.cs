using TL;
using Cinegram.Backups;
using Cinegram.Infrastructure;
using Cinegram.Transfers;

namespace Cinegram.TelegramBot;

/// <summary>
/// Wraps a WTelegram.Client user session alongside the bot.
/// Used for file transfers when the owner has Telegram Premium (4 GB limit, higher speed).
/// The session is created out of band by <see cref="Cinegram.TelegramBot.ConsoleAuth"/>; this service only
/// restores it, because Telegram invalidates login codes sent through a chat. The state is live:
/// <see cref="AccountHeartbeat"/> keeps checking the session and resumes it again when it breaks.
/// </summary>
public class UserClientService : IBotChatHistory, IAccountConnection, IDisposable
{
    private WTelegram.Client? _client;
    private Stream? _sessionStream;
    private byte[]? _sessionSnapshot;
    private InputPeerUser? _botPeer;
    private ConnectionPool<WTelegram.Client>? _extraConnections;

    private int _apiId;
    private string _apiHash = "";
    private string? _botUsername;
    private readonly SemaphoreSlim _resumeGate = new(1, 1);
    private long _lastAnswerTicks;

    private const int DefaultParallelTransfers = 8;

    /// <summary>How long the extra download connections stay open once no download is using them.</summary>
    private static readonly TimeSpan ExtraConnectionIdleTimeout = TimeSpan.FromMinutes(5);

    /// <summary>How long resuming the session may take before it counts as failed.</summary>
    private static readonly TimeSpan ResumeTimeout = TimeSpan.FromMinutes(2);

    public bool IsAuthenticated { get; private set; }
    public bool IsPremium { get; private set; }

    /// <summary>When Telegram last answered the account; null while no session has been restored.</summary>
    public DateTimeOffset? LastAnswer
    {
        get
        {
            var ticks = Interlocked.Read(ref _lastAnswerTicks);
            return ticks == 0 ? null : new DateTimeOffset(ticks, TimeSpan.Zero);
        }
    }

    /// <summary>What the last attempt to resume the saved session found.</summary>
    public AccountSession Session { get; private set; } = AccountSession.NotChecked;

    /// <summary>Why <see cref="Session"/> is <see cref="AccountSession.Failed"/>.</summary>
    public string? SessionProblem { get; private set; }

    public const string ReauthInstructions = "docker compose run --rm -it cinegram auth";

    private readonly TransferTuning _tuning;
    private readonly string _sessionPath;

    public UserClientService(TransferTuning tuning, DataPaths paths)
    {
        _tuning = tuning;
        _sessionPath = paths.UserSession;
    }

    public long SplitLimitBytes => _tuning.SplitLimitBytes(premiumAccount: IsAuthenticated && IsPremium);

    /// <summary>
    /// Only ever resumes: "-1" tells WTelegram to accept whichever account the saved session
    /// belongs to, so it validates the session without asking for the phone number. Being asked
    /// for a credential means the session is unusable and a new one has to be created out of band.
    /// </summary>
    private string? ConfigFunc(string what) => what switch
    {
        "api_id" => _apiId.ToString(),
        "api_hash" => _apiHash,
        "user_id" => "-1",
        "phone_number" or "verification_code" or "password" =>
            throw new InvalidOperationException(
                $"The saved session is missing or expired; re-authenticate with `{ReauthInstructions}`"),
        _ => null
    };

    private void DisposeClient()
    {
        _extraConnections?.Dispose();
        _extraConnections = null;
        _client?.Dispose();
        _sessionStream?.Dispose();
        _client = null;
        _sessionStream = null;
        _sessionSnapshot = null;
        _botPeer = null;
    }

    /// <summary>
    /// Tries to restore a saved session on startup. Returns false if no session exists,
    /// if it has expired, or if the bot chat cannot be resolved (caller should prompt /auth).
    /// A false here is never fatal: everything falls back to the bot's own transfers.
    /// </summary>
    public async Task<bool> TryResumeSessionAsync(int apiId, string apiHash, string botUsername)
    {
        await _resumeGate.WaitAsync();
        try
        {
            _apiId = apiId;
            _apiHash = apiHash;
            _botUsername = botUsername;
            return await ResumeAsync(botUsername);
        }
        finally
        {
            _resumeGate.Release();
        }
    }

    /// <summary>Resumes the session again with what the startup resumed it with.</summary>
    public async Task<bool> ReconnectAsync(CancellationToken ct)
    {
        await _resumeGate.WaitAsync(ct);
        try
        {
            if (_botUsername is not { } botUsername)
                return false;
            return await ResumeAsync(botUsername);
        }
        finally
        {
            _resumeGate.Release();
        }
    }

    /// <summary>
    /// Asks for the account's own user, which only an authorized session can, and keeps its
    /// Premium flag current with the answer.
    /// </summary>
    public async Task ProbeAsync(TimeSpan timeout, CancellationToken ct)
    {
        var (client, _) = EnsureReady();
        var users = await client.Users_GetUsers(InputUser.Self).WaitAsync(timeout, ct);
        if (users.FirstOrDefault() is User me)
            IsPremium = (me.flags & User.Flags.premium) != 0;
        MarkAnswered();
    }

    private void MarkAnswered() => Interlocked.Exchange(ref _lastAnswerTicks, DateTimeOffset.UtcNow.UtcTicks);

    private async Task<bool> ResumeAsync(string botUsername)
    {
        IsAuthenticated = false;
        DisposeClient();

        if (!File.Exists(_sessionPath))
        {
            Session = AccountSession.Missing;
            return false;
        }

        try
        {
            // Read before the client takes the file for itself: extra download connections are built
            // from these bytes, and the client holds the file without sharing it.
            _sessionSnapshot = await File.ReadAllBytesAsync(_sessionPath);

            _sessionStream = File.Open(_sessionPath, FileMode.Open, FileAccess.ReadWrite);
            _client = new WTelegram.Client(ConfigFunc, _sessionStream);
            _tuning.Apply(_client, "UserClient", DefaultParallelTransfers);

            var user = await _client.LoginUserIfNeeded().WaitAsync(ResumeTimeout);

            // The account and the bot are the two participants of the same private chat, which
            // is where every file is stored. Without that peer the account has nothing to say.
            var resolved = await _client.Contacts_ResolveUsername(botUsername.TrimStart('@')).WaitAsync(ResumeTimeout);
            var botUser = resolved.users.Values.First();
            _botPeer = new InputPeerUser(botUser.id, botUser.access_hash);

            _extraConnections?.Dispose();
            _extraConnections = new ConnectionPool<WTelegram.Client>(
                OpenExtraConnectionAsync, Math.Max(_tuning.PremiumConnections - 1, 0), ExtraConnectionIdleTimeout);

            IsAuthenticated = true;
            IsPremium = (user.flags & User.Flags.premium) != 0;
            Session = AccountSession.Restored;
            SessionProblem = null;
            MarkAnswered();
            Log.Info($"[UserClient] Session restored. Premium={IsPremium}, chat with @{botUsername} resolved.");
            return true;
        }
        catch (Exception ex)
        {
            Log.Info($"[UserClient] Session resume failed: {ex.Message}");
            IsAuthenticated = false;
            DisposeClient();
            Session = AccountSession.Failed;
            SessionProblem = ex.Message;
            return false;
        }
    }

    /// <summary>
    /// The session as the running client has saved it, or null when no client holds it. The client
    /// owns the file exclusively, so it is read through the client's own handle with positional
    /// reads, which leave the stream position WTelegram writes at untouched, and only returned once
    /// two reads agree.
    /// </summary>
    public async Task<byte[]?> ReadRunningSessionAsync(CancellationToken ct)
    {
        if (_sessionStream is not FileStream stream || stream.SafeFileHandle.IsClosed) return null;

        var handle = stream.SafeFileHandle;
        var read = () => StableRead.ReadHandle(handle);

        try
        {
            return await StableRead.ReadAsync(read, ct);
        }
        catch (ObjectDisposedException)
        {
            return null;
        }
    }

    bool IBotChatHistory.IsAvailable => IsAuthenticated && _client != null && _botPeer != null;

    /// <summary>
    /// Reads a page of the chat with the bot, newest first, keeping the messages that carry a document.
    /// Telegram's flood waits are served by the client itself, so a call can take a while.
    /// </summary>
    public async Task<HistoryPage> GetPageAsync(int offsetId, int limit, CancellationToken ct)
    {
        var (client, botPeer) = EnsureReady();

        var history = await client.Messages_GetHistory(botPeer, offset_id: offsetId, limit: limit)
            .WaitAsync(ct);
        return ToPage(history);
    }

    /// <summary>Reads a page of the chat with the bot made of the messages sent before a moment.</summary>
    public async Task<HistoryPage> GetPageBeforeDateAsync(DateTime beforeUtc, int limit, CancellationToken ct)
    {
        var (client, botPeer) = EnsureReady();

        var history = await client.Messages_GetHistory(
                botPeer, offset_date: DateTime.SpecifyKind(beforeUtc, DateTimeKind.Utc), limit: limit)
            .WaitAsync(ct);
        return ToPage(history);
    }

    private static HistoryPage ToPage(Messages_MessagesBase history)
    {
        var messages = history.Messages;
        if (messages.Length == 0)
            return HistoryPage.Empty;

        var documents = messages
            .OfType<Message>()
            .Where(m => m.media is MessageMediaDocument { document: Document })
            .Select(m => new ChatDocument(m.id, ((Document)((MessageMediaDocument)m.media).document).id))
            .ToList();

        return new HistoryPage(documents, messages.Length, messages.Max(m => m.ID), messages.Min(m => m.ID));
    }

    // ── File operations ─────────────────────────────────────────────────────

    /// <summary>
    /// Uploads a file to the chat the account shares with the bot, and returns the message ID
    /// <b>in the account's own numbering</b>. The bot knows the very same message under a
    /// different ID, which it only learns from the copy Telegram delivers to it; storing this
    /// one alone would leave a file the bot could never read.
    /// </summary>
    public async Task<int> SendDocumentToBotChatAsync(
        string filePath,
        string fileName,
        string mimeType,
        Action<long, long>? onProgress = null)
    {
        var (client, botPeer) = EnsureReady();

        WTelegram.Client.ProgressCallback? cb = onProgress != null
            ? (transmitted, total) => onProgress(transmitted, total)
            : null;

        var inputFile = await client.UploadFileAsync(filePath, cb);
        var sent = await client.SendMediaAsync(botPeer, fileName, inputFile, mimeType);
        return sent.id;
    }

    /// <summary>
    /// Fetches a document from the bot chat by the message ID the account numbers it with.
    /// Returns null if the message doesn't exist or has no document.
    /// </summary>
    public Task<Document?> GetDocumentFromBotChatAsync(int messageId) =>
        GetDocumentAsync(EnsureReady().BotPeer, messageId);

    /// <summary>
    /// Fetches a document from Saved Messages by message ID, for the handful of files older
    /// builds parked there. Returns null if the message doesn't exist or has no document.
    /// </summary>
    public Task<Document?> GetDocumentFromSavedAsync(int messageId) =>
        GetDocumentAsync(InputPeer.Self, messageId);

    private async Task<Document?> GetDocumentAsync(InputPeer peer, int messageId)
    {
        var (client, _) = EnsureReady();

        var result = await client.GetMessages(
            peer,
            new InputMessage[] { new InputMessageID { id = messageId } }
        );

        var msg = result.Messages.OfType<Message>().FirstOrDefault();
        if (msg?.media is MessageMediaDocument { document: Document doc })
            return doc;

        return null;
    }

    /// <summary>
    /// Downloads a document to a stream.
    /// </summary>
    public async Task DownloadDocumentAsync(Document doc, Stream output, Action<long, long>? onProgress = null)
    {
        var (client, _) = EnsureReady();

        WTelegram.Client.ProgressCallback? cb = onProgress != null
            ? (transmitted, total) => onProgress(transmitted, total)
            : null;

        await client.DownloadFileAsync(doc, output, progress: cb);
    }

    /// <summary>
    /// Downloads a document to a file, spreading its byte ranges over several connections when
    /// <c>PREMIUM_DOWNLOAD_CONNECTIONS</c> asks for more than one. The account's throughput is
    /// capped per connection rather than by a rate limit, so this is the only axis that lifts it.
    /// The extra connections are kept open from one file to the next, and one that drops mid-file
    /// leaves its range to the others; only when every connection fails does the file start over
    /// on the main connection alone. One connection, or no usable extra one, is the
    /// single-connection download as it was.
    /// </summary>
    public async Task DownloadDocumentToFileAsync(Document doc, string destinationPath, Action<long, long>? onProgress = null,
        CancellationToken ct = default)
    {
        var (client, _) = EnsureReady();

        var connections = _tuning.PremiumConnections;
        var pool = _extraConnections;
        if (!PremiumDownloadTuning.UseMultipleConnections(IsAuthenticated, connections) || pool == null)
        {
            await DownloadOverOneConnectionAsync(doc, destinationPath, onProgress);
            return;
        }

        using (var lease = await pool.RentAsync(connections - 1))
        {
            try
            {
                var readers = new List<IFilePartReader> { await TelegramPartReader.CreateAsync(client, doc) };
                var readerConnections = new List<WTelegram.Client?> { null };
                foreach (var extra in lease.Connections)
                {
                    try
                    {
                        readers.Add(await TelegramPartReader.CreateAsync(extra, doc));
                        readerConnections.Add(extra);
                    }
                    catch (Exception ex)
                    {
                        Log.Info($"[UserClient] An extra connection could not reach the file, leaving it out: {ex.Message}");
                        lease.MarkBroken(extra);
                    }
                }

                if (readers.Count > 1)
                {
                    void OnReaderDropped(int index, Exception error)
                    {
                        Log.Info($"[UserClient] Connection {index + 1} of {readers.Count} dropped, the others take over its parts: {error.Message}");
                        if (readerConnections[index] is { } broken)
                            lease.MarkBroken(broken);
                    }

                    var downloader = new RangedFileDownloader(
                        _tuning.FilePartSizeBytes,
                        _tuning.ParallelTransfers(DefaultParallelTransfers));

                    Log.Info($"[UserClient] Downloading {doc.size} bytes over {readers.Count} connections.");
                    await downloader.DownloadAsync(readers, doc.size, destinationPath, onProgress, OnReaderDropped, ct);
                    return;
                }

                Log.Info("[UserClient] No extra connection available, downloading over one.");
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                Log.Error($"[UserClient] Multi-connection download failed, retrying over one connection: {ex.Message}");
            }
        }

        await DownloadOverOneConnectionAsync(doc, destinationPath, onProgress);
    }

    private async Task DownloadOverOneConnectionAsync(Document doc, string destinationPath, Action<long, long>? onProgress)
    {
        await using var output = File.Create(destinationPath);
        await DownloadDocumentAsync(doc, output, onProgress);
    }

    /// <summary>
    /// Opens a further connection for the same account: a client of its own restored from a copy of
    /// the session taken at startup. The copy carries the MTProto session id along with the
    /// authorisation key, which two live connections cannot share, so <c>DisableUpdates</c> is called
    /// first: it renews that id, and a download connection has no use for the update stream anyway.
    /// The copies never write back, so the session file on disk stays the property of the main client.
    /// </summary>
    private async Task<WTelegram.Client> OpenExtraConnectionAsync(int number)
    {
        var snapshot = _sessionSnapshot ?? throw new InvalidOperationException("No session to open a connection from.");
        var client = new WTelegram.Client(ConfigFunc, (byte[])snapshot.Clone(), _ => { });
        try
        {
            client.DisableUpdates(true);
            _tuning.Apply(client, $"UserClient+{number}", DefaultParallelTransfers);
            await client.LoginUserIfNeeded();
            Log.Info($"[UserClient] Extra connection {number} opened.");
            return client;
        }
        catch (Exception ex)
        {
            Log.Info($"[UserClient] Extra connection {number} could not be opened: {ex.Message}");
            client.Dispose();
            throw;
        }
    }

    /// <summary>The client and the bot chat as they are now; a resume that runs meanwhile replaces both.</summary>
    private (WTelegram.Client Client, InputPeerUser BotPeer) EnsureReady()
    {
        var client = _client;
        var botPeer = _botPeer;
        if (!IsAuthenticated || client == null || botPeer == null)
            throw new InvalidOperationException("User client is not authenticated.");
        return (client, botPeer);
    }

    public void Dispose() => DisposeClient();
}

public enum AccountSession
{
    /// <summary>The bot has not tried to resume it yet.</summary>
    NotChecked,
    Restored,
    /// <summary>No session saved; transfers go through the bot alone.</summary>
    Missing,
    Failed,
}
