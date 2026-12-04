namespace Cinegram.Transfers;

/// <summary>A snapshot of what a running download is doing right now. It lives in memory only.</summary>
public sealed record DownloadLiveState(
    DownloadPhase Phase,
    int Part,
    int PartCount,
    long BytesDone,
    long BytesTotal,
    long BytesPerSecond,
    int? EtaSeconds,
    int? ExtractPercent);
