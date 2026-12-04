using System.Text.Json.Serialization;

namespace Cinegram.Transfers;

/// <summary>A running download's <see cref="DownloadLiveState"/> as the queue API returns it.</summary>
public class DownloadLiveView
{
    /// <summary>"downloading", "extracting" or "moving".</summary>
    [JsonPropertyName("phase")] public string Phase { get; set; } = "downloading";
    [JsonPropertyName("part")] public int Part { get; set; }
    [JsonPropertyName("part_count")] public int PartCount { get; set; }
    [JsonPropertyName("bytes_done")] public long BytesDone { get; set; }
    [JsonPropertyName("bytes_total")] public long BytesTotal { get; set; }
    [JsonPropertyName("bytes_per_second")] public long BytesPerSecond { get; set; }
    [JsonPropertyName("eta_seconds")] public int? EtaSeconds { get; set; }
    [JsonPropertyName("extract_percent")] public int? ExtractPercent { get; set; }

    public static DownloadLiveView? From(DownloadLiveState? state) => state is null ? null : new DownloadLiveView
    {
        Phase = state.Phase.ToString().ToLowerInvariant(),
        Part = state.Part,
        PartCount = state.PartCount,
        BytesDone = state.BytesDone,
        BytesTotal = state.BytesTotal,
        BytesPerSecond = state.BytesPerSecond,
        EtaSeconds = state.EtaSeconds,
        ExtractPercent = state.ExtractPercent,
    };
}
