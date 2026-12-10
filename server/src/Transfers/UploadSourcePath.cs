using Cinegram.Jellyfin;
using Cinegram.MediaFiles;

namespace Cinegram.Transfers;

/// <summary>
/// The file or folder an upload reads from, as Jellyfin reported it. The path arrives in a web
/// request, so it is only accepted when it translates to somewhere below a configured mapping
/// target or a library root; anything else would let a request upload any file in the container.
/// </summary>
public static class UploadSourcePath
{
    /// <summary>
    /// Translates <paramref name="reportedPath"/> with <paramref name="mappings"/> and returns
    /// whether the result lies below a mapping target or a library root.
    /// </summary>
    public static bool TryResolve(
        string reportedPath, IEnumerable<PathMapping> mappings, LibraryPaths library, out string localPath)
    {
        localPath = "";
        if (string.IsNullOrWhiteSpace(reportedPath) || reportedPath.Contains('\0') || !reportedPath.StartsWith('/'))
            return false;

        var mappingList = mappings.ToList();
        PathTranslator.TryTranslate(reportedPath, mappingList, out var translated);
        var fullPath = Path.GetFullPath(translated);

        var roots = mappingList.Select(m => m.Target).Concat(library.Roots()).Where(root => root.Length > 0);
        if (!roots.Any(root => LibraryPaths.IsInside(fullPath, root)))
            return false;

        localPath = fullPath;
        return true;
    }
}
