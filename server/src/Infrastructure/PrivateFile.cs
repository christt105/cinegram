namespace Cinegram.Infrastructure;

/// <summary>Files only the service's own user may read, such as the account session.</summary>
public static class PrivateFile
{
    public const UnixFileMode Mode = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    /// <summary>
    /// Makes an existing file readable and writable by its owner only (0600). Returns whether the
    /// mode had to change; a missing file, or Windows, is left alone.
    /// </summary>
    public static bool Restrict(string path)
    {
        if (OperatingSystem.IsWindows() || !File.Exists(path)) return false;
        if (File.GetUnixFileMode(path) == Mode) return false;

        File.SetUnixFileMode(path, Mode);
        return true;
    }
}
