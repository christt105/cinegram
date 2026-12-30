using System.Text.RegularExpressions;
using Cinegram.MediaFiles;
using Cinegram.Tmdb;

namespace Cinegram.Transfers;

/// <summary>
/// Decides where the videos of a finished download go, before anything is moved. A movie or an
/// episode keeps its largest video. A season pack (a series collection with no episode) places
/// every video as the episode its filename names, and is refused as a whole when any video has no
/// episode number, names another season or repeats an episode, so a restore never lands as E00.
/// </summary>
public static partial class DownloadPlacementPlanner
{
    private const int ListedNames = 10;

    [GeneratedRegex(@"^(\d{1,3})(?=[\s._\-)\]]|$)")]
    private static partial Regex LeadingNumber();

    public static IReadOnlyList<VideoPlacement> Plan(
        DownloadJob task, IReadOnlyList<string> videos, LibraryPaths library, string? ownedPath,
        Func<string, bool>? exists = null)
    {
        if (videos.Count == 0) throw new ArgumentException("No videos to place.", nameof(videos));

        var versionTag = MediaNaming.BuildVersionTag(task.Quality, task.NameSuffix);

        if (task.MediaType == "movie")
        {
            var video = Largest(videos);
            var dirName = MnamerNaming.MovieDirectory(task.Title, task.Year, task.TmdbId);
            var fileName = MnamerNaming.MovieFile(task.Title, task.Year, versionTag, Path.GetExtension(video));
            var path = MediaNaming.ResolveFreePath(InsideLibrary(library.MoviesDir, dirName, fileName), ownedPath, exists);
            return [new VideoPlacement(video, path, null, null)];
        }

        var seasonNumber = task.SeasonNumber ?? 1;
        if (task.EpisodeNumber is { } episodeNumber)
        {
            var video = Largest(videos);
            return [Episode(task, library, video, seasonNumber, episodeNumber, versionTag, ownedPath, exists)];
        }

        var numbered = Number(videos, seasonNumber);
        return numbered
            .OrderBy(n => n.Episode)
            .Select(n => Episode(task, library, n.Video, seasonNumber, n.Episode, versionTag, ownedPath, exists))
            .ToList();
    }

    /// <summary>
    /// The episode a video filename names within <paramref name="seasonNumber"/>, read with the
    /// same parser that identifies uploads ("S02E05", "2x05"). When no video carries such a marker,
    /// a plain leading number ("01 - Title.avi") is used instead, but only if every video has one
    /// and together they run exactly from 1 to the number of videos. Throws with every problem found.
    /// </summary>
    private static List<(string Video, int Episode)> Number(IReadOnlyList<string> videos, int seasonNumber)
    {
        if (NumberByLeadingNumbers(videos) is { } leading) return leading;

        var unnumbered = new List<string>();
        var otherSeason = new List<string>();
        var numbered = new List<(string Video, int Episode)>();

        foreach (var video in videos.OrderBy(v => Path.GetFileName(v), StringComparer.Ordinal))
        {
            var name = Path.GetFileName(video);
            var parsed = ReleaseNameParser.Parse(name);
            if (parsed.Episode is not > 0)
                unnumbered.Add(name);
            else if (parsed.Season is { } season && season != seasonNumber)
                otherSeason.Add($"{name} (season {season})");
            else
                numbered.Add((video, parsed.Episode.Value));
        }

        var repeated = numbered.GroupBy(n => n.Episode).Where(g => g.Count() > 1)
            .Select(g => $"episode {g.Key} ({DownloadFinisher.DescribeFiles(g.Select(n => Path.GetFileName(n.Video)))})")
            .ToList();

        var problems = new List<string>();
        if (unnumbered.Count > 0)
            problems.Add($"no episode number in {DownloadFinisher.DescribeFiles(unnumbered, ListedNames)}");
        if (otherSeason.Count > 0)
            problems.Add($"another season in {DownloadFinisher.DescribeFiles(otherSeason, ListedNames)}");
        if (repeated.Count > 0)
            problems.Add($"more than one video for {string.Join("; ", repeated)}");

        if (problems.Count > 0)
            throw new Exception(
                $"Could not restore the season {seasonNumber} pack: {string.Join("; ", problems)}. " +
                "Nothing was moved to the library. Every video needs its episode in its name (S01E05, 1x05) or, " +
                "when none has one, a leading number with the videos numbered 1 to N.");

        return numbered;
    }

    /// <summary>Null unless no video has a season or episode marker and the leading numbers of all
    /// of them are exactly 1..N.</summary>
    private static List<(string Video, int Episode)>? NumberByLeadingNumbers(IReadOnlyList<string> videos)
    {
        var numbered = new List<(string Video, int Episode)>();
        foreach (var video in videos)
        {
            var name = Path.GetFileName(video);
            var parsed = ReleaseNameParser.Parse(name);
            if (parsed.Season is not null || parsed.Episode is not null) return null;

            var match = LeadingNumber().Match(name);
            if (!match.Success) return null;
            numbered.Add((video, int.Parse(match.Groups[1].Value)));
        }

        var numbers = numbered.Select(n => n.Episode).Order().ToList();
        return numbers.SequenceEqual(Enumerable.Range(1, videos.Count)) ? numbered : null;
    }

    private static VideoPlacement Episode(
        DownloadJob task, LibraryPaths library, string video, int seasonNumber, int episodeNumber, string versionTag,
        string? ownedPath, Func<string, bool>? exists)
    {
        var dirName = MnamerNaming.ShowDirectory(task.Title, task.TvdbId, task.TmdbId);
        var seasonDir = MnamerNaming.SeasonDirectory(seasonNumber);
        var fileName = MnamerNaming.EpisodeFile(task.Title, seasonNumber, episodeNumber, versionTag, Path.GetExtension(video));
        var path = MediaNaming.ResolveFreePath(InsideLibrary(library.ShowsDir, dirName, seasonDir, fileName), ownedPath, exists);
        return new VideoPlacement(video, path, seasonNumber, episodeNumber);
    }

    /// <summary>Joins names built from titles and tags under a library root, refusing any name
    /// that would add a folder or step out of one.</summary>
    private static string InsideLibrary(string root, params string[] names)
    {
        if (names.FirstOrDefault(n => n.IndexOfAny(['/', '\\', '\0']) >= 0 || n is "." or "..") is { } bad)
            throw new Exception($"Refusing to place a video under \"{bad}\": the name would leave its library folder.");
        return Path.Combine([root, .. names]);
    }

    private static string Largest(IEnumerable<string> videos) =>
        videos.OrderByDescending(v => new FileInfo(v).Length).First();
}
