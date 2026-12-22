using TL;
using Cinegram.Infrastructure;
using Cinegram.Library;
using Cinegram.MediaFiles;
using Cinegram.TelegramBot;

namespace Cinegram.Transfers;

public class DownloadService
{
    private readonly WTelegram.Bot _bot;
    private readonly Catalog _catalog;
    private readonly TransferTasks _tasks;
    private readonly TaskQueue _queue;
    private readonly UserClientService? _userClient;
    private readonly DataPaths _paths;
    private readonly TelegramOptions _telegram;
    private readonly TransferCancellation _cancellation;
    private readonly DownloadFinisher _finisher;
    private readonly DownloadNotifier _notifier;
    private readonly DownloadLiveTracker _live;
    private readonly DownloadPipeline _pipeline;
    private readonly UserMessageBackfill? _backfill;

    /// <summary>The longest a download waits for the account message ids of its files before using the bot.</summary>
    public static readonly TimeSpan ResolveTimeout = TimeSpan.FromMinutes(2);

    /// <summary>How long to wait before reading the queue again after the database failed.</summary>
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(30);

    public DownloadService(WTelegram.Bot bot, Catalog catalog, TransferTasks tasks, TaskQueue queue,
        DataPaths paths, LibraryPaths library, TelegramOptions telegram, TransferCancellation cancellation,
        DownloadNotifier notifier, DownloadLiveTracker live, DownloadPipeline pipeline, UserClientService? userClient = null,
        UserMessageBackfill? backfill = null)
    {
        _cancellation = cancellation;
        _notifier = notifier;
        _paths = paths;
        _finisher = new DownloadFinisher(library, live);
        _live = live;
        _pipeline = pipeline;
        _telegram = telegram;
        _bot = bot;
        _catalog = catalog;
        _tasks = tasks;
        _queue = queue;
        _userClient = userClient;
        _backfill = backfill;
    }

    /// <summary>
    /// Hands every pending download to the queue, then again each time one is enqueued.
    /// </summary>
    public async Task RunAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                foreach (var task in await _tasks.ClaimPendingDownloadsAsync(stoppingToken))
                {
                    _notifier.Claimed(task);
                    Log.Info($"[Downloader] Found pending download task {task.TaskId} for collection {task.CollectionId}");
                    await _queue.Enqueue(() => ProcessDownloadTask(task));
                }

                await _tasks.Downloads.WaitAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                Log.Error("[Downloader] Failed to claim pending downloads", ex);
                await Task.Delay(RetryDelay, stoppingToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
        }
    }

    private async Task ResolveUserMessagesAsync(DownloadJob task, CancellationToken ct)
    {
        if (_backfill is null || _userClient?.IsAuthenticated != true) return;

        var lacking = task.Files.Where(f => f.UserMessageId is null && f.StoragePeer == "bot").ToList();
        if (lacking.Count == 0) return;

        var resolved = await _backfill.ResolveAsync(lacking.Select(f => f.Id).ToList(), ResolveTimeout, ct);
        foreach (var file in lacking)
            if (resolved.TryGetValue(file.Id, out var userMessageId)) file.UserMessageId = userMessageId;
    }

    private async Task ProcessDownloadTask(DownloadJob task)
    {
        var running = _cancellation.Start(TransferKind.Download, task.TaskId);
        var ct = running.Token;
        var tempDir = Path.Combine(_paths.TempDownloads, task.TaskId.ToString());
        var taskStopwatch = System.Diagnostics.Stopwatch.StartNew();
        var handedOver = false;
        try
        {
            handedOver = await _pipeline.EnterAsync(
                _paths.TempDownloads,
                task.Files.Sum(f => f.Filesize),
                () => DownloadStageAsync(task, tempDir, ct),
                () => FinishStageAsync(task, tempDir, running, taskStopwatch),
                () => AbandonAsync(task, tempDir),
                ct);
        }
        finally
        {
            if (!handedOver) running.Dispose();
        }
    }

    private async Task AbandonAsync(DownloadJob task, string tempDir)
    {
        Log.Info($"[Downloader] Task {task.TaskId} cancelled while waiting; nothing was downloaded.");
        await _notifier.CancelledAsync(task);
        CleanUp(task, tempDir);
    }

    /// <summary>Fetches every file of the task into its temp folder; false when the task failed or was cancelled.</summary>
    private async Task<bool> DownloadStageAsync(DownloadJob task, string tempDir, CancellationToken ct)
    {
        if (!await _tasks.DownloadExistsAsync(task.TaskId))
        {
            Log.Info($"[Downloader] Task {task.TaskId} was cancelled before it started.");
            await _notifier.CancelledAsync(task);
            return false;
        }

        try
        {
            Log.Info($"[Downloader] Starting task {task.TaskId} ({task.Title})");

            // 1. Refuse payloads we could not unpack, before spending the bandwidth on them
            var announcedNames = task.Files.Select(f => f.Filename).ToList();
            if (!ArchiveDetector.CanProduceVideo(announcedNames))
                throw new Exception(
                    $"Nothing to extract from {DownloadFinisher.DescribeFiles(announcedNames)}: expected a video file " +
                    "or a supported archive (rar, zip, 7z, or their split volumes).");

            Directory.CreateDirectory(tempDir);

            // 2. Download all files
            var totalSize = task.Files.Sum(f => f.Filesize);
            long totalDownloaded = 0;
            _live.Begin(task.TaskId, task.Files.Count(), totalSize);
            long lastReportedTime = DateTime.UtcNow.Ticks;

            await ResolveUserMessagesAsync(task, ct);

            var partIndex = 0;
            foreach (var file in task.Files)
            {
                _live.SetPart(task.TaskId, ++partIndex);
                var route = DownloadRouting.Choose(file, _userClient?.IsAuthenticated == true);
                Log.Info($"[Downloader] Fetching message {route.MessageId} for file {file.Filename} via {route.Identity}");
                var fileStopwatch = System.Diagnostics.Stopwatch.StartNew();

                TL.Document? doc = null;

                if (route.Identity == DownloadIdentity.SavedMessages)
                {
                    // Saved Messages is numbered by the account alone, so there is no bot id to
                    // fall back to: without the session the file simply cannot be read.
                    if (_userClient?.IsAuthenticated != true)
                        throw new Exception(
                            $"{file.Filename} is stored in the account's Saved Messages and needs its " +
                            $"session to be read back; authenticate with `{UserClientService.ReauthInstructions}`.");

                    doc = await _userClient.GetDocumentFromSavedAsync(file.MessageId)
                        ?? throw new Exception($"Message {file.MessageId} not found in Saved Messages.");
                }
                else if (route.Identity == DownloadIdentity.UserAccount)
                {
                    // Purely an optimisation: message_id still points at the bot's own copy, so
                    // anything going wrong here costs speed and nothing else.
                    try
                    {
                        doc = await _userClient!.GetDocumentFromBotChatAsync(route.MessageId);
                    }
                    catch (Exception ex)
                    {
                        Log.Info($"[Downloader] The account could not resolve message {route.MessageId}: {ex.Message}");
                    }

                    if (doc == null)
                    {
                        Log.Info($"[Downloader] Falling back to the bot for {file.Filename}.");
                        route = new DownloadRoute(DownloadIdentity.Bot, file.MessageId);
                    }
                }

                var safeName = UntrustedFileName.Clean(file.Filename)
                    ?? throw new Exception($"Refusing to download message {file.MessageId}: \"{file.Filename}\" is not a plain file name.");
                var filePath = Path.Combine(tempDir, safeName);
                Log.Info($"[Downloader] Downloading {file.Filename} ({file.Filesize} bytes) to {filePath}");

                int maxRetries = 3;
                int attempt = 0;
                bool downloadSuccess = false;

                while (attempt < maxRetries && !downloadSuccess)
                {
                    attempt++;
                    long lastBytes = 0;
                    var progressLock = new object();
                    try
                    {
                        doc ??= await ResolveThroughBotAsync(file.MessageId);

                        void OnProgress(long transmitted, long size)
                        {
                            ct.ThrowIfCancellationRequested();
                            lock (progressLock)
                            {
                                if (transmitted <= lastBytes) return;
                                var delta = transmitted - lastBytes;
                                lastBytes = transmitted;
                                var done = Interlocked.Add(ref totalDownloaded, delta);
                                _live.ReportBytes(task.TaskId, done);

                                var nowTicks = DateTime.UtcNow.Ticks;
                                var elapsedSeconds = (nowTicks - lastReportedTime) / (double)TimeSpan.TicksPerSecond;

                                if (elapsedSeconds >= 3 || done == totalSize)
                                {
                                    lastReportedTime = nowTicks;
                                    var percent = (int)(done * 100 / totalSize);
                                    _ = _tasks.ReportDownloadProgressAsync(task.TaskId, percent);
                                }
                            }
                        }

                        if (route.Identity == DownloadIdentity.Bot)
                        {
                            await using var fileStream = System.IO.File.Create(filePath);
                            await _bot.Client.DownloadFileAsync(doc, fileStream, progress: OnProgress);
                        }
                        else
                        {
                            // The account owns the file itself: with more than one connection the
                            // parts are written where they belong instead of in arrival order.
                            await _userClient!.DownloadDocumentToFileAsync(doc, filePath, OnProgress, ct);
                        }
                        downloadSuccess = true;
                    }
                    catch (Exception ex) when (!ct.IsCancellationRequested)
                    {
                        Log.Error($"[Downloader] Attempt {attempt}/{maxRetries} failed to download {file.Filename}: {ex.Message}");
                        long afterRollback;
                        lock (progressLock)
                        {
                            afterRollback = Interlocked.Add(ref totalDownloaded, -lastBytes);
                            lastBytes = 0;
                        }
                        _live.ResetBytes(task.TaskId, afterRollback);

                        if (attempt >= maxRetries) throw;

                        // The account is only ever the faster of two ways to the same file, so a
                        // transfer that breaks on it spends its remaining attempts on the bot.
                        if (route.Identity == DownloadIdentity.UserAccount)
                        {
                            Log.Info($"[Downloader] Retrying {file.Filename} through the bot instead of the account.");
                            route = new DownloadRoute(DownloadIdentity.Bot, file.MessageId);
                            doc = null;
                        }

                        var delayMs = (int)Math.Pow(2, attempt) * 1000;
                        Log.Info($"[Downloader] Waiting {delayMs}ms before retrying...");
                        await Task.Delay(delayMs, ct);
                    }
                }
                fileStopwatch.Stop();
                var fileMb = file.Filesize / 1_000_000.0;
                var fileSec = fileStopwatch.Elapsed.TotalSeconds;
                var fileMbps = fileSec > 0 ? fileMb / fileSec : 0;
                Log.Info($"[Downloader] Finished {file.Filename} — {fileMb:F1} MB in {fileSec:F1}s ({fileMbps:F1} MB/s) via {route.Identity}");
            }

            return true;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            Log.Info($"[Downloader] Task {task.TaskId} cancelled; nothing was moved to the library.");
            await _notifier.CancelledAsync(task);
        }
        catch (Exception ex)
        {
            Log.Error($"[Downloader] Failed to process task {task.TaskId}", ex);
            await _tasks.UpdateDownloadAsync(task.TaskId, "failed", 0, ex.Message);
            await _notifier.FailedAsync(task, ex.Message);
        }

        CleanUp(task, tempDir);
        return false;
    }

    /// <summary>Extracts, places the video in the library, records its metadata and completes the task.</summary>
    private async Task FinishStageAsync(
        DownloadJob task, string tempDir, TransferCancellation.Running running, System.Diagnostics.Stopwatch taskStopwatch)
    {
        var ct = running.Token;
        try
        {
            // 3. Extract, place every video in the library and record where it went
            var collection = await _catalog.GetCollectionAsync(task.CollectionId);
            var finished = await _finisher.FinishAsync(task, tempDir, collection?.LocalPath, ct);

            // 4. Read technical metadata from the file we just landed
            await StoreTechnicalMetadata(task.CollectionId, finished.Placed[0].Destination);

            // 5. Update Status
            await _tasks.CompleteDownloadAsync(task.TaskId, task.CollectionId, finished.LocalPath);
            taskStopwatch.Stop();
            var totalMb = task.Files.Sum(f => f.Filesize) / 1_000_000.0;
            var totalSec = taskStopwatch.Elapsed.TotalSeconds;
            var totalMbps = totalSec > 0 ? totalMb / totalSec : 0;
            Log.Info($"[Downloader] Task {task.TaskId} done — {totalMb:F1} MB in {totalSec:F1}s ({totalMbps:F1} MB/s avg)");
            await _notifier.CompletedAsync(task, finished.Placed.Count);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            Log.Info($"[Downloader] Task {task.TaskId} cancelled; nothing was moved to the library.");
            await _notifier.CancelledAsync(task);
        }
        catch (Exception ex)
        {
            Log.Error($"[Downloader] Failed to process task {task.TaskId}", ex);
            await _tasks.UpdateDownloadAsync(task.TaskId, "failed", 0, ex.Message);
            await _notifier.FailedAsync(task, ex.Message);
        }
        finally
        {
            CleanUp(task, tempDir);
            running.Dispose();
        }
    }

    private void CleanUp(DownloadJob task, string tempDir)
    {
        _live.End(task.TaskId);
        // 6. Cleanup temp folder
        try
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
        catch (Exception ex)
        {
            Log.Error($"[Downloader] Failed to clean up temp folder: {tempDir}", ex);
        }
    }

    /// <summary>
    /// Fetches a message from the bot's own chat with the owner. Every file has an id in this
    /// numbering, so this is the way back to any of them when nothing faster is available.
    /// </summary>
    private async Task<TL.Document> ResolveThroughBotAsync(int messageId)
    {
        var messages = await _bot.GetMessagesById(_telegram.OwnerUserId, new[] { messageId });
        var msg = messages.FirstOrDefault();
        if (msg == null || (msg.Document == null && msg.Video == null))
            throw new Exception($"Message {messageId} not found or has no document/video.");

        var tlMessage = msg.TLMessage as TL.Message;
        if (tlMessage?.media == null)
            throw new Exception($"Message {messageId} has no media in TLMessage.");

        if (tlMessage.media is MessageMediaDocument mmd && mmd.document is TL.Document doc)
            return doc;

        throw new Exception($"Message {messageId} media document is null.");
    }

    private async Task StoreTechnicalMetadata(int collectionId, string filePath)
    {
        try
        {
            var metadata = await MediaProbe.ReadMetadataAsync(filePath);
            await _catalog.UpdateCollectionAsync(collectionId, new Catalog.CollectionChanges { TechnicalMetadata = metadata });
            Log.Info($"[Downloader] Stored technical metadata for collection {collectionId}.");
        }
        catch (Exception ex)
        {
            Log.Error($"[Downloader] Failed to store technical metadata for collection {collectionId}", ex);
        }
    }
}
