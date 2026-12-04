using Cinegram.Infrastructure;
using Cinegram.MediaFiles;
namespace Cinegram.Jellyfin;

public readonly record struct PathMapping(string Prefix, string Target);

/// <summary>
/// Rewrites a path as reported by Jellyfin into the equivalent path inside this container.
/// Jellyfin reports paths as its own process sees them, which only match the host paths under
/// MEDIA_ROOT when it runs outside Docker or shares the same mount points; JELLYFIN_PATH_MAP
/// covers every other deployment and is consulted first. A mapping matches whole folders only,
/// and the longest matching prefix wins.
/// </summary>
public static class PathTranslator
{
    public static string Translate(string reportedPath, IEnumerable<PathMapping> mappings)
    {
        TryTranslate(reportedPath, mappings, out var localPath);
        return localPath;
    }

    /// <summary>
    /// Translates a reported path and tells the caller whether a mapping actually matched it.
    /// <paramref name="localPath"/> is the reported path unchanged when none did, so an unmapped
    /// path that happens to exist inside this container still resolves.
    /// </summary>
    public static bool TryTranslate(string reportedPath, IEnumerable<PathMapping> mappings, out string localPath)
    {
        var best = default(PathMapping);
        var found = false;

        foreach (var mapping in mappings)
        {
            if (!Matches(reportedPath, mapping.Prefix) || (found && mapping.Prefix.Length <= best.Prefix.Length))
                continue;

            best = mapping;
            found = true;
        }

        if (found)
        {
            var relative = reportedPath[best.Prefix.Length..].TrimStart('/');
            localPath = relative.Length == 0 ? best.Target : $"{best.Target}/{relative}";
            return true;
        }

        localPath = reportedPath;
        return false;
    }

    private static bool Matches(string reportedPath, string prefix) =>
        reportedPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
        && (reportedPath.Length == prefix.Length || reportedPath[prefix.Length] == '/');

    /// <summary>
    /// Parses the "jellyfin_path:container_path,..." form of JELLYFIN_PATH_MAP.
    /// Malformed entries are reported and skipped rather than failing the whole mapping.
    /// </summary>
    public static IEnumerable<PathMapping> ParseMap(string? map)
    {
        if (string.IsNullOrWhiteSpace(map))
            yield break;

        foreach (var entry in map.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = entry.Split(':', 2);

            if (parts.Length != 2 || parts.Any(string.IsNullOrWhiteSpace))
            {
                Log.Warning($"[PathTranslator] Ignoring malformed JELLYFIN_PATH_MAP entry: {entry}");
                continue;
            }

            yield return new PathMapping(parts[0].TrimEnd('/'), parts[1].TrimEnd('/'));
        }
    }

    /// <summary>
    /// The mappings in effect for this deployment: JELLYFIN_PATH_MAP first, then the implicit
    /// mapping from the host library paths under MEDIA_ROOT onto the mounted library directories.
    /// </summary>
    public static IEnumerable<PathMapping> ConfiguredMappings(
        string? map, string? mediaRoot, string? moviesSubdir, string? showsSubdir, LibraryPaths library)
    {
        foreach (var mapping in ParseMap(map))
            yield return mapping;

        if (string.IsNullOrWhiteSpace(mediaRoot)) yield break;

        mediaRoot = mediaRoot.TrimEnd('/');

        yield return new PathMapping($"{mediaRoot}/{moviesSubdir ?? "movies"}", library.MoviesDir);
        yield return new PathMapping($"{mediaRoot}/{showsSubdir ?? "shows"}", library.ShowsDir);
    }
}
