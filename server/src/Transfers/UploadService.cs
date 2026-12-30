using System.Diagnostics;
using System.IO;
using UploadTask = Cinegram.Data.UploadTask;
using Telegram.Bot.Types;
using File = System.IO.File;
using Cinegram.Data;
using Cinegram.Infrastructure;
using Cinegram.Jellyfin;
using Cinegram.Library;
using Cinegram.Tmdb;
using Cinegram.MediaFiles;
using Cinegram.TelegramBot;

namespace Cinegram.Transfers;

public class ProgressStream : Stream
{
    private readonly Stream _baseStream;
    private readonly Action<long> _onProgress;
    private long _totalRead = 0;

    public ProgressStream(Stream baseStream, Action<long> onProgress)
    {
        _baseStream = baseStream;
        _onProgress = onProgress;
    }

    public override bool CanRead => _baseStream.CanRead;
    public override bool CanSeek => _baseStream.CanSeek;
    public override bool CanWrite => _baseStream.CanWrite;
    public override long Length => _baseStream.Length;
    public override long Position
    {
        get => _baseStream.Position;
        set => _baseStream.Position = value;
    }

    public override void Flush() => _baseStream.Flush();

    public override int Read(byte[] buffer, int offset, int count)
    {
        int read = _baseStream.Read(buffer, offset, count);
        if (read > 0)
        {
            _totalRead += read;
            _onProgress(_totalRead);
        }
        return read;
    }

    public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        int read = await _baseStream.ReadAsync(buffer, offset, count, cancellationToken);
        if (read > 0)
        {
            _totalRead += read;
            _onProgress(_totalRead);
        }
        return read;
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        int read = await _baseStream.ReadAsync(buffer, cancellationToken);
        if (read > 0)
        {
            _totalRead += read;
            _onProgress(_totalRead);
        }
        return read;
    }

    public override long Seek(long offset, SeekOrigin origin) => _baseStream.Seek(offset, origin);
    public override void SetLength(long value) => _baseStream.SetLength(value);
    public override void Write(byte[] buffer, int offset, int count) => _baseStream.Write(buffer, offset, count);
}

/// <summary>
/// A stored file, as the two identities number it. <paramref name="MessageId"/> is the bot's
/// own and is always there; <paramref name="UserMessageId"/> is only filled in when the account
/// carried the upload, and merely makes reading the file back faster.
/// </summary>
public readonly record struct StoredUpload(int MessageId, int? UserMessageId);

public class UploadService
{
    private readonly WTelegram.Bot _bot;
    private readonly Catalog _catalog;
    private readonly TransferTasks _tasks;
    private readonly TaskQueue _queue;
    private readonly UserClientService? _userClient;
    private readonly UploadEchoRegistry? _echoes;
    private readonly TransferTuning _tuning;
    private readonly DataPaths _paths;
    private readonly TelegramOptions _telegram;
    private readonly IReadOnlyList<PathMapping> _pathMappings;
    private readonly LibraryPaths _library;
    private readonly TransferCancellation _cancellation;

    /// <summary>
    /// How long to wait for the bot's copy of a file the account sent. It normally lands within
    /// seconds of the send finishing; this only has to outlast a hiccup in the update stream.
    /// </summary>
    private static readonly TimeSpan EchoTimeout = TimeSpan.FromMinutes(2);

    /// <summary>How long to wait before reading the queue again after the database failed.</summary>
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(30);

    public UploadService(WTelegram.Bot bot, Catalog catalog, TransferTasks tasks, TaskQueue queue,
        TransferTuning tuning, DataPaths paths, TelegramOptions telegram, JellyfinSettings jellyfin,
        LibraryPaths library, TransferCancellation cancellation, UserClientService? userClient = null, UploadEchoRegistry? echoes = null)
    {
        _cancellation = cancellation;
        _telegram = telegram;
        _pathMappings = jellyfin.PathMappings;
        _library = library;
        _tuning = tuning;
        _paths = paths;
        _bot = bot;
        _catalog = catalog;
        _tasks = tasks;
        _queue = queue;
        _userClient = userClient;
        _echoes = echoes;
    }

    /// <summary>
    /// Hands every pending upload to the queue, then again each time one is enqueued.
    /// </summary>
    public async Task RunAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                foreach (var task in await _tasks.ClaimPendingUploadsAsync(stoppingToken))
                {
                    Log.Info($"[Uploader] Found pending upload task {task.Id} for Jellyfin item {task.JellyfinId}");
                    await _queue.Enqueue(() => ProcessUploadTask(task));
                }

                await _tasks.Uploads.WaitAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                Log.Error("[Uploader] Failed to claim pending uploads", ex);
                await Task.Delay(RetryDelay, stoppingToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
        }
    }

    private async Task ProcessUploadTask(UploadTask task)
    {
        using var running = _cancellation.Start(TransferKind.Upload, task.Id);
        var ct = running.Token;
        if (!await _tasks.UploadExistsAsync(task.Id))
        {
            Log.Info($"[Uploader] Task {task.Id} was cancelled before it started.");
            return;
        }

        var tempDir = Path.Combine(_paths.TempUploads, task.Id.ToString());
        var partial = new PartialUpload();
        try
        {
            Log.Info($"[Uploader] Starting task {task.Id} ({task.Title})");
            Directory.CreateDirectory(tempDir);

            // 1. Translate the path Jellyfin reported into a container path
            var mapped = PathTranslator.TryTranslate(task.Path, _pathMappings, out var localPath);
            Log.Info($"[Uploader] Translated path: {task.Path} -> {localPath}");

            if (!UploadSourcePath.TryResolve(task.Path, _pathMappings, _library, out localPath))
                throw new Exception($"Refusing to upload {task.Path}: it is not inside a mapped Jellyfin library.");

            if (!File.Exists(localPath) && !Directory.Exists(localPath))
            {
                var hint = mapped
                    ? " (a mapping matched the path Jellyfin reported, but its target does not exist here: check JELLYFIN_PATH_MAP)"
                    : " (no JELLYFIN_PATH_MAP entry or MEDIA_ROOT prefix matched the path Jellyfin reported)";
                throw new Exception($"Local file or directory not found: {localPath}{hint}");
            }

            // 2. Discover video files to upload
            var filesToUpload = new List<string>();

            if (File.Exists(localPath))
            {
                if (UploadFiles.IsVideo(localPath))
                {
                    filesToUpload.Add(localPath);
                }
            }
            else if (Directory.Exists(localPath))
            {
                var discovered = Directory.GetFiles(localPath, "*.*", SearchOption.AllDirectories)
                    .Where(UploadFiles.IsVideo)
                    .OrderBy(f => f)
                    .ToList();
                filesToUpload.AddRange(discovered);
            }

            if (filesToUpload.Count == 0)
            {
                throw new Exception("No video files found to upload.");
            }

            Log.Info($"[Uploader] Found {filesToUpload.Count} video file(s) to process.");

            // Calculate total size for progress reporting
            long totalBytesToUpload = 0;
            var fileSizes = new Dictionary<string, long>();
            foreach (var videoFile in filesToUpload)
            {
                var len = new FileInfo(videoFile).Length;
                totalBytesToUpload += len;
                fileSizes[videoFile] = len;
            }

            long totalUploadedBytes = 0;
            long lastReportedTime = DateTime.UtcNow.Ticks;
            var accountFailed = false;

            // 3. Process and upload each video file
            for (int fileIndex = 0; fileIndex < filesToUpload.Count; fileIndex++)
            {
                var videoFile = filesToUpload[fileIndex];
                var fileInfo = new FileInfo(videoFile);
                var fileSize = fileInfo.Length;

                ct.ThrowIfCancellationRequested();
                if (await AlreadyUploadedAsync(task, fileInfo))
                {
                    Log.Info($"[Uploader] {fileInfo.Name} is already stored for this title, skipping it.");
                    totalUploadedBytes += fileSize;
                    continue;
                }
                
                string? technicalMetadata = null;
                try
                {
                    technicalMetadata = await MediaProbe.ReadMetadataAsync(videoFile, ct);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    Log.Error($"[Uploader] Failed to extract metadata for {videoFile}: {ex.Message}");
                }

                Log.Info($"[Uploader] Processing file {fileIndex + 1}/{filesToUpload.Count}: {fileInfo.Name} ({fileSize} bytes)");

                // The account can send parts the bot API would refuse, so the size a file is cut
                // into follows whichever identity is going to carry it.
                var useUserClient = !accountFailed && _echoes != null && _userClient?.IsAuthenticated == true;
                var before = totalUploadedBytes;
                long[] progress = [totalUploadedBytes, lastReportedTime];
                try
                {
                    await UploadVideoFileAsync(task, videoFile, fileIndex, technicalMetadata, tempDir, partial,
                        TaskProgressReporter(task.Id, progress, totalBytesToUpload, ct), useUserClient, ct);
                }
                catch (Exception ex) when (useUserClient && ex is not UploadEchoMissingException && !ct.IsCancellationRequested)
                {
                    Log.Warning($"[Uploader] The account could not upload {fileInfo.Name}, sending it through the bot instead: {ex.Message}");
                    accountFailed = true;
                    await UndoUnfinishedFileAsync(task.Id, partial);
                    progress[0] = before;
                    await UploadVideoFileAsync(task, videoFile, fileIndex, technicalMetadata, tempDir, partial,
                        TaskProgressReporter(task.Id, progress, totalBytesToUpload, ct), useUserClient: false, ct);
                }

                totalUploadedBytes = progress[0];
                lastReportedTime = progress[1];
                partial.Complete();
            }

            // 4. Update Status
            await _tasks.UpdateUploadAsync(task.Id, "completed", 100);
            Log.Info($"[Uploader] Upload task {task.Id} completed successfully.");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            Log.Info($"[Uploader] Task {task.Id} cancelled; files it finished stay, the unfinished one is removed.");
            await UndoUnfinishedFileAsync(task.Id, partial);
        }
        catch (Exception ex)
        {
            Log.Error($"[Uploader] Failed to process upload task {task.Id}", ex);
            await UndoUnfinishedFileAsync(task.Id, partial);
            await _tasks.UpdateUploadAsync(task.Id, "failed", 0, ex.Message);
        }
        finally
        {
            // 5. Cleanup temp folder
            try
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, recursive: true);
                }
            }
            catch (Exception ex)
            {
                Log.Error($"[Uploader] Failed to clean up temp folder: {tempDir}", ex);
            }
        }
    }

    /// <summary>
    /// Sends one video file as the account or as the bot, cut into 7z volumes when it is over what
    /// that identity can send in one message, and registers it in the catalog.
    /// </summary>
    private async Task UploadVideoFileAsync(UploadTask task, string videoFile, int fileIndex, string? technicalMetadata,
        string tempDir, PartialUpload partial, Action<long> onProgressDelta, bool useUserClient, CancellationToken ct)
    {
        var fileInfo = new FileInfo(videoFile);
        var fileSize = fileInfo.Length;
        var splitLimit = useUserClient
            ? _userClient!.SplitLimitBytes
            : _tuning.SplitLimitBytes(premiumAccount: false);

        if (fileSize > splitLimit)
        {
            Log.Info($"[Uploader] File exceeds split limit ({splitLimit / 1_000_000} MB). Splitting with 7z store-only...");
            var partsDir = Path.Combine(tempDir, $"file_{fileIndex}");
            if (Directory.Exists(partsDir))
                Directory.Delete(partsDir, true);
            Directory.CreateDirectory(partsDir);

            var archiveBaseName = Path.GetFileNameWithoutExtension(videoFile) + ".zip";
            var archivePath = Path.Combine(partsDir, archiveBaseName);
            await SevenZip.SplitAsync(videoFile, archivePath, splitLimit, ct);

            var parts = Directory.GetFiles(partsDir, "*.*")
                .Where(f => !f.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase))
                .OrderBy(f => f)
                .ToList();

            Log.Info($"[Uploader] Split complete. Created {parts.Count} parts.");

            int? partsCollectionId = null;
            for (int partIndex = 0; partIndex < parts.Count; partIndex++)
            {
                var partPath = parts[partIndex];
                var partInfo = new FileInfo(partPath);
                Log.Info($"[Uploader] Uploading part {partIndex + 1}/{parts.Count}: {partInfo.Name}");

                var stored = await SendSingleFileWithRetryAsync(
                    partPath, partInfo.Name, "application/zip", _telegram.OwnerUserId,
                    onProgressDelta, useUserClient, ct: ct);
                partial.Sent(stored);

                var added = await _catalog.AddFileAsync(new Catalog.FileUpload(
                    stored.MessageId, partInfo.Name, partInfo.Length, "application/zip", DateTime.UtcNow,
                    UserMessageId: stored.UserMessageId,
                    TmdbId: task.TmdbId,
                    TechnicalMetadata: partIndex == 0 ? technicalMetadata : null,
                    MediaType: TmdbMediaType.Normalize(task.MediaType),
                    CollectionId: partsCollectionId));
                partsCollectionId ??= added.CollectionId;
                partial.Registered(added.FileId);
            }
        }
        else
        {
            Log.Info($"[Uploader] File is within limit. Uploading directly...");
            var mime = GuessMime(videoFile);

            var stored = await SendSingleFileWithRetryAsync(
                videoFile, fileInfo.Name, mime, _telegram.OwnerUserId,
                onProgressDelta, useUserClient, ct: ct);
            partial.Sent(stored);

            var added = await _catalog.AddFileAsync(new Catalog.FileUpload(
                stored.MessageId, fileInfo.Name, fileInfo.Length, mime, DateTime.UtcNow,
                UserMessageId: stored.UserMessageId,
                TmdbId: task.TmdbId,
                TechnicalMetadata: technicalMetadata,
                MediaType: TmdbMediaType.Normalize(task.MediaType)));
            partial.Registered(added.FileId);
        }
    }

    /// <summary>
    /// Sends a file that belongs to no upload task, as the bot, splitting it into 7z parts first
    /// when it is over what a single message carries. Parts go up one after another in name
    /// order, exactly like the media transfers do.
    /// </summary>
    /// <remarks>
    /// The account identity is deliberately left out: it can only send to the chat it shares with
    /// the bot, and its uploads arrive at the bot as incoming documents that the file handler
    /// would take for media waiting to be identified.
    /// </remarks>
    /// <returns>The bot's message id for every part sent, in upload order.</returns>
    public async Task<IReadOnlyList<int>> SendLocalFileAsync(string filePath, long chatId, string? caption = null,
        string mimeType = "application/octet-stream")
    {
        var fileInfo = new FileInfo(filePath);
        if (!fileInfo.Exists) throw new FileNotFoundException("File to send not found.", filePath);

        var splitLimit = _tuning.SplitLimitBytes(premiumAccount: false);
        if (fileInfo.Length <= splitLimit)
        {
            var stored = await SendSingleFileWithRetryAsync(filePath, fileInfo.Name, mimeType, chatId,
                onProgressDelta: null, useUserClient: false, caption: caption);
            return [stored.MessageId];
        }

        var partsDir = Path.Combine(
            Path.GetDirectoryName(Path.GetFullPath(filePath))!, $"{fileInfo.Name}.parts");
        try
        {
            if (Directory.Exists(partsDir)) Directory.Delete(partsDir, true);
            Directory.CreateDirectory(partsDir);

            Log.Info($"[Uploader] {fileInfo.Name} exceeds the split limit ({splitLimit / 1_000_000} MB). Splitting with 7z store-only...");
            await SevenZip.SplitAsync(filePath, Path.Combine(partsDir, fileInfo.Name + ".zip"), splitLimit, CancellationToken.None);

            var parts = Directory.GetFiles(partsDir, "*.*")
                .Where(f => !f.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase))
                .OrderBy(f => f)
                .ToList();

            var messageIds = new List<int>(parts.Count);
            for (int partIndex = 0; partIndex < parts.Count; partIndex++)
            {
                var partInfo = new FileInfo(parts[partIndex]);
                Log.Info($"[Uploader] Uploading part {partIndex + 1}/{parts.Count}: {partInfo.Name}");

                var partCaption = caption == null
                    ? partInfo.Name
                    : $"{caption} (part {partIndex + 1}/{parts.Count})";

                var partStored = await SendSingleFileWithRetryAsync(parts[partIndex], partInfo.Name, "application/zip",
                    chatId, onProgressDelta: null, useUserClient: false, caption: partCaption);
                messageIds.Add(partStored.MessageId);
            }

            return messageIds;
        }
        finally
        {
            try
            {
                if (Directory.Exists(partsDir)) Directory.Delete(partsDir, recursive: true);
            }
            catch (Exception ex)
            {
                Log.Error($"[Uploader] Failed to clean up parts folder: {partsDir}", ex);
            }
        }
    }

    /// <summary>
    /// Reports an upload task's progress from the bytes each send adds. Rollbacks after a failed
    /// attempt arrive as a negative delta and only correct the count, without publishing a
    /// percentage that goes backwards.
    /// </summary>
    // progress[0] = totalUploadedBytes, progress[1] = lastReportedTime
    private Action<long> TaskProgressReporter(int taskId, long[] progress, long totalBytesToUpload,
        CancellationToken ct) =>
        delta =>
        {
            progress[0] += delta;
            if (delta <= 0) return;
            ct.ThrowIfCancellationRequested();

            var nowTicks = DateTime.UtcNow.Ticks;
            var elapsed = (nowTicks - progress[1]) / (double)TimeSpan.TicksPerSecond;
            if (elapsed >= 3 || progress[0] == totalBytesToUpload)
            {
                progress[1] = nowTicks;
                var percent = (int)(progress[0] * 100 / totalBytesToUpload);
                _ = _tasks.ReportUploadProgressAsync(taskId, percent);
            }
        };

    private async Task<StoredUpload> SendSingleFileWithRetryAsync(
        string filePath, string fileName, string mimeType, long chatId,
        Action<long>? onProgressDelta, bool useUserClient, string? caption = null, CancellationToken ct = default)
    {
        const int maxRetries = 3;
        int attempt = 0;

        while (true)
        {
            attempt++;
            long lastBytes = 0;
            try
            {
                if (useUserClient)
                {
                    // Registered before sending: Telegram can deliver the bot its copy while the
                    // account is still finishing the call that reports the account's own id.
                    using var echo = _echoes!.Expect(fileName, new FileInfo(filePath).Length);

                    var userMessageId = await _userClient!.SendDocumentToBotChatAsync(filePath, fileName, mimeType,
                        (transmitted, totalSize) =>
                        {
                            var delta = transmitted - lastBytes;
                            lastBytes = transmitted;
                            onProgressDelta?.Invoke(delta);
                        });

                    var botMessageId = await echo.WaitAsync(EchoTimeout)
                        ?? throw new UploadEchoMissingException(
                            $"The account uploaded {fileName} but the bot did not see its copy within " +
                            $"{EchoTimeout.TotalMinutes:F0} minutes, so there is no id it could read the file " +
                            "back with. The file is in the chat: check whether it arrived late and was " +
                            "registered on its own before uploading it again.");

                    Log.Info($"[Uploader] {fileName} stored as {botMessageId} (bot) / {userMessageId} (account).");
                    return new StoredUpload(botMessageId, userMessageId);
                }
                else
                {
                    WTelegram.Types.Message? sent;
                    await using (var fileStream = File.OpenRead(filePath))
                    {
                        var progressStream = new ProgressStream(fileStream, transmitted =>
                        {
                            var delta = transmitted - lastBytes;
                            lastBytes = transmitted;
                            onProgressDelta?.Invoke(delta);
                        });

                        sent = await _bot.SendDocument(
                            chatId,
                            new InputFileStream(progressStream, fileName),
                            caption: caption ?? fileName
                        );
                    }
                    return new StoredUpload(sent!.MessageId, null);
                }
            }
            catch (UploadEchoMissingException)
            {
                // The file did reach the chat, only unannounced. Sending it again would leave
                // two copies behind, so this one is not worth a retry.
                throw;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                Log.Error($"[Uploader] Attempt {attempt}/{maxRetries} failed for {fileName}: {ex.Message}");
                onProgressDelta?.Invoke(-lastBytes);

                if (attempt >= maxRetries) throw;

                await Task.Delay((int)Math.Pow(2, attempt) * 1000, ct);
            }
        }
    }

    /// <summary>
    /// A file that is over the split limit is stored as 7z volumes named after it, so the first
    /// volume stands for the whole file; whole files are matched by name and size.
    /// </summary>
    private async Task<bool> AlreadyUploadedAsync(UploadTask task, FileInfo file)
    {
        if (task.TmdbId is not { } tmdbId) return false;

        var firstVolume = Path.GetFileNameWithoutExtension(file.Name) + ".zip.001";
        return await _catalog.HasUploadedFileAsync(task.MediaType, tmdbId, file.Name, file.Length)
               || await _catalog.HasUploadedFileAsync(task.MediaType, tmdbId, firstVolume, filesize: null);
    }

    private async Task UndoUnfinishedFileAsync(int taskId, PartialUpload partial)
    {
        try
        {
            await partial.UndoAsync(
                sent => _bot.DeleteMessages(_telegram.OwnerUserId, sent.Select(s => s.MessageId).ToArray()),
                _catalog);
        }
        catch (Exception ex)
        {
            Log.Error($"[Uploader] Could not remove the unfinished file of task {taskId}", ex);
        }
    }

    private static string GuessMime(string path) =>
        Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".mkv" => "video/x-matroska",
            ".mp4" => "video/mp4",
            ".avi" => "video/x-msvideo",
            ".mov" => "video/quicktime",
            ".wmv" => "video/x-ms-wmv",
            ".webm" => "video/webm",
            _ => "video/octet-stream"
        };

}
