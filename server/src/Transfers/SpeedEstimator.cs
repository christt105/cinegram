namespace Cinegram.Transfers;

/// <summary>
/// Smooths a transfer's speed over a short sliding window, so it follows what the link does now
/// instead of the average since the transfer began.
/// </summary>
public sealed class SpeedEstimator(long windowMs = 8_000, long minSampleGapMs = 500)
{
    private readonly Queue<(long Ms, long Bytes)> _samples = new();

    /// <summary>Records the total transferred so far at the given time; a total that went down starts the window over.</summary>
    public void Add(long nowMs, long totalBytes)
    {
        if (_samples.Count > 0)
        {
            var last = _samples.Last();
            if (totalBytes < last.Bytes) _samples.Clear();
            else if (nowMs - last.Ms < minSampleGapMs) return;
        }

        _samples.Enqueue((nowMs, totalBytes));
        while (_samples.Count > 2 && nowMs - _samples.Peek().Ms > windowMs) _samples.Dequeue();
    }

    /// <summary>Bytes per second over the window; 0 until two samples at least a second apart exist.</summary>
    public long BytesPerSecond()
    {
        if (_samples.Count < 2) return 0;
        var first = _samples.Peek();
        var last = _samples.Last();
        var span = last.Ms - first.Ms;
        return span < 1_000 ? 0 : (last.Bytes - first.Bytes) * 1_000 / span;
    }

    /// <summary>Seconds left at the current speed; null while the speed is unknown or nothing remains.</summary>
    public static int? EtaSeconds(long remainingBytes, long bytesPerSecond) =>
        remainingBytes <= 0 || bytesPerSecond <= 0 ? null : (int)Math.Min(int.MaxValue, remainingBytes / bytesPerSecond);
}
