namespace Cinegram.Titles;

/// <summary>
/// Finds the file on disk of each collection of a title whose local path is missing on disk: a
/// Jellyfin file of the same title (the same season and episode for a series) that exists, has
/// exactly the size of the collection's only file and no other collection links to. A collection
/// with several files is skipped, and so is a collection with several candidates or a candidate
/// another collection also wants. A collection that never had a local path is never linked, as its
/// file of the same size may be the library original it was uploaded from rather than a download;
/// it is only reported when a free file of its size exists. Pure, so it is tested without a disk.
/// </summary>
public static class TitleRelink
{
    public const string MultipleFiles = "multiple_files";
    public const string Ambiguous = "ambiguous";
    public const string AlreadyLinked = "already_linked";
    public const string NoMatch = "no_match";
    public const string NeverLinked = "never_linked";

    public static RelinkPlan Plan(
        bool series, IReadOnlyList<TitleCollection> collections, IReadOnlyList<TitleFile> files, Func<string, bool> exists)
    {
        var linked = collections
            .Select(c => TitleFilePairing.NormalizePath(c.LocalPath))
            .OfType<string>()
            .ToHashSet(StringComparer.Ordinal);
        var jellyfin = files
            .Where(f => f.Size is not null && TitleFilePairing.NormalizePath(f.Path) is not null)
            .GroupBy(f => TitleFilePairing.NormalizePath(f.Path)!, StringComparer.Ordinal)
            .Select(g => (Path: g.Key, File: g.First()))
            .ToList();

        var unresolved = new List<RelinkUnresolved>();
        var wanted = new List<(TitleCollection Collection, string Key, string Path)>();
        foreach (var collection in collections.OrderBy(c => c.Season).ThenBy(c => c.Episode).ThenBy(c => c.Id))
        {
            var current = TitleFilePairing.NormalizePath(collection.LocalPath);
            var missing = current is not null && !exists(collection.LocalPath!);
            if (current is not null && !missing) continue;

            if (collection.Files.Count != 1)
            {
                if (missing) unresolved.Add(Unresolved(collection, MultipleFiles));
                continue;
            }

            var size = collection.Files[0].Filesize;
            var sameSize = jellyfin
                .Where(j => j.File.Size == size && (!series || SameEpisode(collection, j.File)) && exists(j.File.Path!))
                .ToList();
            var free = sameSize.Where(j => !linked.Contains(j.Path)).ToList();
            if (current is null)
            {
                if (free.Count > 0) unresolved.Add(Unresolved(collection, NeverLinked));
                continue;
            }

            switch (free.Count)
            {
                case 1:
                    wanted.Add((collection, free[0].Path, free[0].File.Path!));
                    break;
                case > 1:
                    unresolved.Add(Unresolved(collection, Ambiguous));
                    break;
                default:
                    unresolved.Add(Unresolved(collection, sameSize.Count > 0 ? AlreadyLinked : NoMatch));
                    break;
            }
        }

        var contested = wanted.GroupBy(w => w.Key, StringComparer.Ordinal).Where(g => g.Count() > 1)
            .Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
        var changed = new List<RelinkChange>();
        foreach (var (collection, key, path) in wanted)
        {
            if (contested.Contains(key))
                unresolved.Add(Unresolved(collection, Ambiguous));
            else
                changed.Add(new RelinkChange(collection.Id, collection.Name, collection.Season, collection.Episode,
                    collection.LocalPath, path));
        }

        return new RelinkPlan(changed, unresolved
            .OrderBy(u => u.Season).ThenBy(u => u.Episode).ThenBy(u => u.CollectionId)
            .ToList());
    }

    private static bool SameEpisode(TitleCollection collection, TitleFile file) =>
        collection.Episode is not null && collection.Episode == file.Episode && collection.Season == file.Season;

    private static RelinkUnresolved Unresolved(TitleCollection collection, string reason) =>
        new(collection.Id, collection.Name, collection.Season, collection.Episode, collection.LocalPath, reason);
}
