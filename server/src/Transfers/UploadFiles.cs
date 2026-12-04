namespace Cinegram.Transfers;

/// <summary>Which files an upload sends: the video files at its path, or under it for a folder.</summary>
public static class UploadFiles
{
    public static readonly string[] VideoExtensions = [".mp4", ".mkv", ".avi", ".mov", ".wmv", ".flv", ".webm"];

    public static bool IsVideo(string path) => VideoExtensions.Contains(Path.GetExtension(path).ToLowerInvariant());

    /// <summary>The total size of the video files an upload of <paramref name="localPath"/> sends; null when it cannot be read.</summary>
    public static long? MeasureBytes(string localPath)
    {
        try
        {
            if (File.Exists(localPath))
                return IsVideo(localPath) ? new FileInfo(localPath).Length : 0;
            if (!Directory.Exists(localPath)) return null;

            return new DirectoryInfo(localPath)
                .EnumerateFiles("*", SearchOption.AllDirectories)
                .Where(f => IsVideo(f.Name))
                .Sum(f => f.Length);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
