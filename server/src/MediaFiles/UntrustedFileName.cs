namespace Cinegram.MediaFiles;

/// <summary>
/// File names that come from outside (a Telegram document, a database row written from one) and
/// end up combined with a local folder. Only the last path component is kept, so a name cannot
/// point at another folder.
/// </summary>
public static class UntrustedFileName
{
    /// <summary>
    /// The last component of <paramref name="name"/>, or null when nothing usable is left: empty,
    /// blank, ".", ".." or containing a NUL character.
    /// </summary>
    public static string? Clean(string? name)
    {
        if (string.IsNullOrEmpty(name) || name.Contains('\0')) return null;

        var last = Path.GetFileName(name.TrimEnd('/'));
        return string.IsNullOrWhiteSpace(last) || last is "." or ".." ? null : last;
    }
}
