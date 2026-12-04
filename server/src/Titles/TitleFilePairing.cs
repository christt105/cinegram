using System.Text;

namespace Cinegram.Titles;

/// <summary>
/// Pairs the Jellyfin files of a title with its catalogue collections, one rule at a time in
/// <see cref="TitleFileMatch"/> order over every file, so a more certain rule always wins. A
/// collection pairs with at most one file. A file of the same size elsewhere in the title is only
/// reported, never paired. Pure, so it is tested without a database.
/// </summary>
public static class TitleFilePairing
{
    public static IReadOnlyList<FilePairing> Pair(
        bool series, IReadOnlyList<JellyfinFileCheck> files, IReadOnlyList<TitleCollection> collections)
    {
        var result = new FilePairing?[files.Count];
        var claimed = new HashSet<int>();

        var byPath = collections
            .Where(c => NormalizePath(c.LocalPath) is not null)
            .GroupBy(c => NormalizePath(c.LocalPath)!, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.OrderBy(c => c.Id).ToList(), StringComparer.Ordinal);
        for (var i = 0; i < files.Count; i++)
        {
            if (NormalizePath(files[i].File.Path) is not { } path || !byPath.TryGetValue(path, out var candidates)) continue;
            if (Claim(candidates, claimed) is { } collection) result[i] = new FilePairing(collection.Id, TitleFileMatch.Path);
        }

        var byFilename = collections
            .SelectMany(c => c.Files.Select(f => (Collection: c, File: f)))
            .ToLookup(e => e.File.Filename, StringComparer.Ordinal);
        for (var i = 0; i < files.Count; i++)
        {
            if (result[i] is not null || !files[i].Uploaded) continue;
            var file = files[i];
            var firstVolume = System.IO.Path.GetFileNameWithoutExtension(file.Name) + ".zip.001";
            var candidates = byFilename[file.Name].Where(e => file.File.Size is null || e.File.Filesize == file.File.Size)
                .Concat(byFilename[firstVolume])
                .Select(e => e.Collection)
                .Distinct()
                .OrderByDescending(c => series && SameEpisode(c, file.File))
                .ThenBy(c => c.Id)
                .ToList();
            result[i] = new FilePairing(Claim(candidates, claimed)?.Id, TitleFileMatch.Name);
        }

        var bySize = collections.Where(c => c.Files.Count == 1).ToLookup(c => c.Files[0].Filesize);
        for (var i = 0; i < files.Count; i++)
        {
            if (result[i] is not null || files[i].File.Size is not { } size) continue;
            var file = files[i].File;
            var candidates = bySize[size]
                .Where(c => !series || SameEpisode(c, file))
                .OrderBy(c => c.Id)
                .ToList();
            if (Claim(candidates, claimed) is { } collection)
                result[i] = new FilePairing(collection.Id, TitleFileMatch.SizeEpisode);
        }

        for (var i = 0; i < files.Count; i++)
            result[i] ??= new FilePairing(null, files[i].SizeMatch ? TitleFileMatch.SizeTitle : null);

        return result!;
    }

    /// <summary>
    /// The form two paths are compared in: forward slashes, no repeated or trailing slash, Unicode
    /// NFC. Case is kept, as the library lives on a case-sensitive file system. Null when blank.
    /// </summary>
    public static string? NormalizePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        var builder = new StringBuilder(path.Length);
        foreach (var ch in path.Trim().Replace('\\', '/'))
        {
            if (ch == '/' && builder.Length > 0 && builder[^1] == '/') continue;
            builder.Append(ch);
        }
        if (builder.Length > 1 && builder[^1] == '/') builder.Length--;
        return builder.ToString().Normalize(NormalizationForm.FormC);
    }

    private static bool SameEpisode(TitleCollection collection, TitleFile file) =>
        file.Episode is not null && collection.Episode == file.Episode && collection.Season == file.Season;

    private static TitleCollection? Claim(IEnumerable<TitleCollection> candidates, HashSet<int> claimed)
    {
        foreach (var candidate in candidates)
            if (claimed.Add(candidate.Id))
                return candidate;
        return null;
    }
}
