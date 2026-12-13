using Cinegram.Infrastructure;
using Cinegram.Library;
using Cinegram.MediaFiles;

namespace Cinegram.Transfers;

/// <summary>
/// Turns the files of a download sitting in its temp folder into library files: extracts an
/// archive, plans every destination with <see cref="DownloadPlacementPlanner"/> and only then moves
/// the videos. A move that fails puts back the ones already moved, so a failed task leaves nothing
/// half placed in the library.
/// </summary>
public sealed class DownloadFinisher(LibraryPaths library, DownloadLiveTracker? live = null)
{
    public async Task<FinishedDownload> FinishAsync(DownloadJob task, string tempDir, string? ownedPath, CancellationToken ct)
    {
        var allFiles = Directory.GetFiles(tempDir, "*.*");
        var archivePath = ArchiveDetector.FindEntry(allFiles);

        if (archivePath != null)
        {
            Log.Info($"[Downloader] Archive found: {archivePath}. Extracting...");
            var extractDir = Path.Combine(tempDir, "extracted");
            Directory.CreateDirectory(extractDir);
            live?.SetExtracting(task.TaskId);
            await SevenZip.ExtractAsync(archivePath, extractDir, ct, percent => live?.ReportExtraction(task.TaskId, percent));
            Log.Info("[Downloader] Extraction complete.");
        }

        var videoFiles = Directory.GetFiles(tempDir, "*.*", SearchOption.AllDirectories)
            .Where(MediaLibrary.IsVideo)
            .ToList();

        if (videoFiles.Count == 0)
            throw new Exception(archivePath != null
                ? $"{Path.GetFileName(archivePath)} extracted without any video file inside."
                : $"No video file in {DescribeFiles(allFiles.Select(Path.GetFileName)!)}.");

        var placements = DownloadPlacementPlanner.Plan(task, videoFiles, library, ownedPath);

        ct.ThrowIfCancellationRequested();
        live?.SetMoving(task.TaskId);
        MoveAll(placements);

        foreach (var placement in placements)
        {
            SetPermissions(placement.Destination);
            if (task.MediaType == "tv" && task.LocalMetadata)
                WriteNfos(task, placement);
        }

        return new FinishedDownload(placements, placements.Count == 1 ? placements[0].Destination : null);
    }

    private static void MoveAll(IReadOnlyList<VideoPlacement> placements)
    {
        var moved = new List<VideoPlacement>();
        try
        {
            foreach (var placement in placements)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(placement.Destination)!);
                Log.Info($"[Downloader] Moving video to final path: {placement.Destination}");
                File.Move(placement.Source, placement.Destination, overwrite: true);
                moved.Add(placement);
            }
        }
        catch
        {
            foreach (var placement in moved)
            {
                try
                {
                    File.Move(placement.Destination, placement.Source);
                }
                catch (Exception ex)
                {
                    Log.Error($"[Downloader] Could not take {placement.Destination} back out of the library", ex);
                }
            }
            throw;
        }
    }

    private const UnixFileMode SharedDirectory =
        UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute |
        UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute |
        UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute;

    private const UnixFileMode SharedFile =
        UnixFileMode.UserRead | UnixFileMode.UserWrite |
        UnixFileMode.GroupRead | UnixFileMode.GroupWrite |
        UnixFileMode.OtherRead | UnixFileMode.OtherWrite;

    private void SetPermissions(string path)
    {
        if (OperatingSystem.IsWindows()) return;

        try
        {
            var finalDir = Path.GetDirectoryName(path)!;
            File.SetUnixFileMode(finalDir, SharedDirectory);
            File.SetUnixFileMode(path, SharedFile);

            var parentDir = Path.GetDirectoryName(finalDir);
            if (parentDir != null && parentDir != library.ShowsDir && parentDir != library.MoviesDir)
                File.SetUnixFileMode(parentDir, SharedDirectory);
        }
        catch (Exception ex)
        {
            Log.Error($"[Downloader] Failed to set permissions for {path}", ex);
        }
    }

    private static void WriteNfos(DownloadJob task, VideoPlacement placement)
    {
        var seasonDir = Path.GetDirectoryName(placement.Destination)!;
        var seasonNumber = placement.SeasonNumber ?? 1;
        NfoWriter.WriteTvShowNfo(Path.GetDirectoryName(seasonDir)!, task.Title, task.Overview);
        NfoWriter.WriteSeasonNfo(seasonDir, seasonNumber);
        var episodeTitle = task.EpisodeNumber == placement.EpisodeNumber ? task.EpisodeTitle : null;
        NfoWriter.WriteEpisodeNfo(placement.Destination, seasonNumber, placement.EpisodeNumber!.Value, episodeTitle);
    }

    /// <summary>
    /// Names a handful of files for an error message the owner reads in Telegram, so a
    /// rejected download says which files it choked on without pasting a whole season.
    /// </summary>
    public static string DescribeFiles(IEnumerable<string> filenames, int listed = 3)
    {
        var names = filenames.ToList();
        if (names.Count == 0) return "an empty download";

        var shown = string.Join(", ", names.Take(listed));
        return names.Count > listed ? $"{shown} (+{names.Count - listed} more)" : shown;
    }
}
