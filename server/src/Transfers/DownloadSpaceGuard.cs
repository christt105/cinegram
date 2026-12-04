namespace Cinegram.Transfers;

/// <summary>
/// Decides whether the temp folder can take another download while an earlier one is still being
/// finished. A download needs its archive plus the extracted video, roughly twice its size, and the
/// task being finished may still write its extracted video, so its size counts too. The reserve is
/// kept free on top of that.
/// </summary>
public sealed class DownloadSpaceGuard(Func<string, long> freeBytes, long reserveBytes)
{
    public long ReserveBytes { get; } = reserveBytes;

    public long RequiredBytes(long nextBytes, long finishingBytes) => 2 * nextBytes + finishingBytes + ReserveBytes;

    public bool Fits(string directory, long nextBytes, long finishingBytes) =>
        freeBytes(directory) >= RequiredBytes(nextBytes, finishingBytes);

    /// <summary>Free space of the volume holding the directory, or the nearest existing parent.</summary>
    public static long FreeBytesOf(string directory)
    {
        var path = Path.GetFullPath(directory);
        while (!Directory.Exists(path) && Path.GetDirectoryName(path) is { } parent) path = parent;
        return new DriveInfo(path).AvailableFreeSpace;
    }
}
