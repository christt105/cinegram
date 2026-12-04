using System.Net;
using System.Globalization;

namespace Cinegram.Transfers;

/// <summary>Builds the HTML texts of the download notices.</summary>
public static class DownloadNoticeText
{
    private const int MaxErrorLength = 300;

    public static string FormatSize(long bytes) => bytes switch
    {
        >= 1024L * 1024 * 1024 => string.Create(CultureInfo.InvariantCulture, $"{bytes / 1024d / 1024d / 1024d:0.0} GB"),
        >= 1024L * 1024 => string.Create(CultureInfo.InvariantCulture, $"{bytes / 1024d / 1024d:0.0} MB"),
        _ => string.Create(CultureInfo.InvariantCulture, $"{Math.Max(bytes, 0) / 1024d:0.0} KB"),
    };

    public static string MovieName(DownloadJob job)
    {
        var year = job.Year is { } y ? $" ({y})" : "";
        return $"{Escape(job.Title)}{year} {Escape(job.Quality)}";
    }

    public static string SeasonName(DownloadJob job) => $"{Escape(job.Title)} S{job.SeasonNumber ?? 0:00}";

    public static string EpisodeName(DownloadJob job) =>
        job.EpisodeNumber is { } e ? $"{SeasonName(job)}E{e:00}" : SeasonName(job);

    public static string DescribeJob(DownloadJob job) =>
        job.MediaType == "tv" ? EpisodeName(job) : MovieName(job);

    public static string Failure(DownloadJob job, string error)
    {
        var shown = error.Length > MaxErrorLength ? error[..MaxErrorLength] + "..." : error;
        return $"❌ Failed to download {DescribeJob(job)}: {Escape(shown)}";
    }

    public static string MovieReady(DownloadJob job, long bytes) =>
        $"✅ {MovieName(job)} is ready ({FormatSize(bytes)})";

    public static string EpisodeReady(DownloadJob job, int episodes, long bytes) =>
        job.EpisodeNumber is not null && episodes <= 1
            ? $"✅ {EpisodeName(job)} is ready ({FormatSize(bytes)})"
            : $"✅ {SeasonName(job)} is ready ({Episodes(episodes)}, {FormatSize(bytes)})";

    public static string Progress(DownloadJob job, int completed, int total) =>
        $"📺 {SeasonName(job)}: {completed}/{total} ready";

    public static string SeasonComplete(DownloadJob job, int episodes, long bytes) =>
        $"✅ {SeasonName(job)} is complete ({Episodes(episodes)}, {FormatSize(bytes)})";

    public static string SeasonPartial(DownloadJob job, int completed, int total, int failed) =>
        $"⚠️ {SeasonName(job)}: {completed}/{total} ready, {failed} failed";

    private static string Episodes(int count) => count == 1 ? "1 episode" : $"{count} episodes";

    private static string Escape(string? text) => WebUtility.HtmlEncode(text ?? "");
}
