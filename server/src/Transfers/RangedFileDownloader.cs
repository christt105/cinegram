using System.Runtime.ExceptionServices;
using Cinegram.Infrastructure;

namespace Cinegram.Transfers;

/// <summary>Reads one part of a remote file. One instance per connection.</summary>
public interface IFilePartReader
{
    /// <summary>
    /// Returns at most <paramref name="limit"/> bytes starting at <paramref name="offset"/>,
    /// or fewer at the end of the file.
    /// </summary>
    Task<byte[]> ReadPartAsync(long offset, int limit, CancellationToken cancellationToken);
}

/// <summary>
/// Downloads one file through several readers at once, each taking a different byte range.
/// </summary>
/// <remarks>
/// The parts land straight in their final position in the destination file through positional
/// writes, so there is no reassembly pass and no second copy of the file on disk: a 4 GB download
/// costs 4 GB of temp space, not 8. Positional writes are the only reason readers can share one
/// file handle safely, since they never touch the handle's own cursor.
///
/// A reader that fails is dropped and the others finish its range from the parts it had not
/// written yet, so one connection going down mid-file slows the download instead of restarting it.
/// The download only fails when every reader has been dropped or the destination cannot be written,
/// and then the destination file is removed, so a partial download is never left behind for the
/// caller to mistake for a finished one.
/// </remarks>
public sealed class RangedFileDownloader
{
    private readonly int _partSize;
    private readonly int _partsInFlightPerReader;

    public RangedFileDownloader(int partSize, int partsInFlightPerReader)
    {
        if (partSize <= 0)
            throw new ArgumentOutOfRangeException(nameof(partSize), "Part size must be positive.");
        if (partsInFlightPerReader <= 0)
            throw new ArgumentOutOfRangeException(nameof(partsInFlightPerReader), "Parts in flight must be positive.");

        _partSize = partSize;
        _partsInFlightPerReader = partsInFlightPerReader;
    }

    /// <param name="onReaderDropped">
    /// Called once for each reader that failed and was dropped, with its index in
    /// <paramref name="readers"/> and the error, while the others carry on.
    /// </param>
    public async Task DownloadAsync(
        IReadOnlyList<IFilePartReader> readers,
        long fileSize,
        string destinationPath,
        Action<long, long>? onProgress = null,
        Action<int, Exception>? onReaderDropped = null,
        CancellationToken cancellationToken = default)
    {
        if (readers.Count == 0)
            throw new ArgumentException("At least one reader is required.", nameof(readers));

        var ranges = ByteRangePlanner.Split(fileSize, readers.Count, _partSize);
        onProgress?.Invoke(0, fileSize);

        if (ranges.Count == 0)
        {
            await File.WriteAllBytesAsync(destinationPath, Array.Empty<byte>(), cancellationToken);
            return;
        }

        long written = 0;
        Exception? firstReaderError = null;
        Exception? fatal = null;
        var work = new RangedDownloadWork(ranges, readers.Count, _partSize);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        void Fail(Exception error)
        {
            Interlocked.CompareExchange(ref fatal, error, null);
            cts.Cancel();
        }

        async Task ReadPartsAsync(int index, Microsoft.Win32.SafeHandles.SafeFileHandle handle)
        {
            var reader = readers[index];
            while (await work.TakeAsync(index, cts.Token) is { } offset)
            {
                byte[] part;
                try
                {
                    part = await reader.ReadPartAsync(offset, _partSize, cts.Token);
                    if (part.Length == 0)
                        throw new InvalidOperationException($"No data returned at offset {offset} of {fileSize}.");
                }
                catch (Exception ex) when (!cts.IsCancellationRequested)
                {
                    Interlocked.CompareExchange(ref firstReaderError, ex, null);
                    if (work.Abandon(index, offset))
                        onReaderDropped?.Invoke(index, ex);
                    if (work.NoReadersLeft)
                        Fail(firstReaderError!);
                    return;
                }

                try
                {
                    var usable = (int)Math.Min(Math.Min(part.Length, _partSize), fileSize - offset);
                    await RandomAccess.WriteAsync(handle, part.AsMemory(0, usable), offset, cts.Token);

                    var total = Interlocked.Add(ref written, usable);
                    onProgress?.Invoke(total, fileSize);
                    work.Complete();
                }
                catch (Exception ex) when (!cts.IsCancellationRequested)
                {
                    Fail(ex);
                    return;
                }
            }
        }

        ExceptionDispatchInfo? failure = null;
        var handle = File.OpenHandle(
            destinationPath, FileMode.Create, FileAccess.Write, FileShare.None,
            FileOptions.Asynchronous, preallocationSize: fileSize);
        try
        {
            var workers = Enumerable.Range(0, readers.Count)
                .SelectMany(index => Enumerable.Range(0, _partsInFlightPerReader).Select(_ => ReadPartsAsync(index, handle)))
                .ToArray();
            var all = Task.WhenAll(workers);
            try
            {
                await all;
            }
            catch (Exception ex)
            {
                var errors = all.Exception?.InnerExceptions;
                failure = ExceptionDispatchInfo.Capture(
                    errors?.FirstOrDefault(e => e is not OperationCanceledException) ?? errors?.FirstOrDefault() ?? ex);
            }
        }
        finally
        {
            handle.Dispose();
        }

        if (Volatile.Read(ref fatal) is { } fatalError)
            failure = ExceptionDispatchInfo.Capture(fatalError);

        if (failure == null && Interlocked.Read(ref written) != fileSize)
            failure = ExceptionDispatchInfo.Capture(new InvalidOperationException(
                $"Downloaded {Interlocked.Read(ref written)} bytes out of {fileSize}."));

        if (failure != null)
        {
            TryDelete(destinationPath);
            failure.Throw();
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception ex)
        {
            Log.Error($"[Downloader] Failed to remove the partial file {path}", ex);
        }
    }
}
