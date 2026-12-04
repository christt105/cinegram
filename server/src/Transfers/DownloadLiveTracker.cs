using System.Collections.Concurrent;
using System.Diagnostics;

namespace Cinegram.Transfers;

/// <summary>
/// The transient, in-memory progress of the running downloads, by task id: the phase, the part
/// being fetched, bytes, current speed and the extraction percent. Nothing here is persisted; an
/// entry exists from <see cref="Begin"/> until <see cref="End"/>.
/// </summary>
public sealed class DownloadLiveTracker
{
    private readonly ConcurrentDictionary<int, Entry> _entries = new();
    private readonly Func<long> _clockMs;

    public DownloadLiveTracker() : this(() => Stopwatch.GetTimestamp() * 1_000 / Stopwatch.Frequency) { }

    public DownloadLiveTracker(Func<long> clockMs) => _clockMs = clockMs;

    public void Begin(int taskId, int partCount, long bytesTotal) =>
        _entries[taskId] = new Entry { PartCount = partCount, BytesTotal = bytesTotal };

    public void SetPart(int taskId, int part) => With(taskId, e => e.Part = part);

    /// <summary>Records the bytes done so far; a total below the last one is a late report and is ignored.</summary>
    public void ReportBytes(int taskId, long bytesDone) => With(taskId, e =>
    {
        if (bytesDone < e.BytesDone) return;
        e.BytesDone = bytesDone;
        e.Speed.Add(_clockMs(), bytesDone);
    });

    /// <summary>Sets the bytes done after a failed attempt gave some back, and forgets the speed measured before.</summary>
    public void ResetBytes(int taskId, long bytesDone) => With(taskId, e =>
    {
        e.BytesDone = bytesDone;
        e.Speed = new SpeedEstimator();
    });

    public void SetExtracting(int taskId) => With(taskId, e =>
    {
        e.Phase = DownloadPhase.Extracting;
        e.ExtractPercent = 0;
    });

    public void ReportExtraction(int taskId, int percent) => With(taskId, e => e.ExtractPercent = Math.Clamp(percent, 0, 100));

    public void SetMoving(int taskId) => With(taskId, e => e.Phase = DownloadPhase.Moving);

    public void End(int taskId) => _entries.TryRemove(taskId, out _);

    /// <summary>The state of a running download, or null when the task is not running.</summary>
    public DownloadLiveState? Get(int taskId)
    {
        if (!_entries.TryGetValue(taskId, out var e)) return null;
        lock (e)
        {
            var downloading = e.Phase == DownloadPhase.Downloading;
            var speed = downloading ? e.Speed.BytesPerSecond() : 0;
            return new DownloadLiveState(
                e.Phase, e.Part, e.PartCount, e.BytesDone, e.BytesTotal, speed,
                downloading ? SpeedEstimator.EtaSeconds(e.BytesTotal - e.BytesDone, speed) : null,
                e.Phase == DownloadPhase.Extracting ? e.ExtractPercent : null);
        }
    }

    private void With(int taskId, Action<Entry> update)
    {
        if (!_entries.TryGetValue(taskId, out var e)) return;
        lock (e) update(e);
    }

    private sealed class Entry
    {
        public DownloadPhase Phase = DownloadPhase.Downloading;
        public int Part = 1;
        public int PartCount;
        public long BytesDone;
        public long BytesTotal;
        public int ExtractPercent;
        public SpeedEstimator Speed = new();
    }
}
