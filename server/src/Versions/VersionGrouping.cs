namespace Cinegram.Versions;

/// <summary>
/// Groups the collections of a season into versions. The automatic key is the normalized technical
/// tuple (quality, codec, audio and subtitle languages); a collection with <c>notes</c> is keyed by
/// them instead, and a season pack is a version of its own. Inside a version, collections of the
/// same episode with the same name are duplicates and only the most recent one is downloaded; with
/// different names they are parts and all of them are. Versions are ordered by episode count, then
/// resolution. Pure, so it is tested without a database.
/// </summary>
public static class VersionGrouping
{
    public const string UnknownQuality = "Unknown quality";

    private const string Separator = " · ";

    private static readonly (int Rank, string[] Tokens)[] Resolutions =
    [
        (2160, ["2160", "4k", "uhd"]),
        (1440, ["1440", "2k"]),
        (1080, ["1080"]),
        (720, ["720"]),
        (576, ["576"]),
        (480, ["480"]),
        (360, ["360"]),
        (240, ["240"]),
    ];

    public static SeasonVersions Group(int season, IEnumerable<int> catalogueEpisodes, IEnumerable<VersionCandidate> candidates)
    {
        var episodes = catalogueEpisodes.Distinct().Order().ToList();
        var drafts = candidates
            .GroupBy(Key)
            .Select(g => Build(g.Key, g.OrderBy(c => c.Id).ToList(), episodes))
            .ToList();

        var labelled = Disambiguate(drafts);
        var ordered = labelled
            .OrderByDescending(v => v.Episodes.Count)
            .ThenByDescending(v => ResolutionRank(v.Quality))
            .ThenBy(v => v.CollectionIds.Min())
            .ToList();
        return new SeasonVersions(season, episodes, ordered);
    }

    /// <summary>The version a collection belongs to.</summary>
    public static string Key(VersionCandidate candidate)
    {
        if (candidate.EpisodeNumber is null) return $"pack:{candidate.Id}";
        if (ManualName(candidate.Notes) is { } notes) return $"notes:{notes}";
        return string.Join('|', "auto", Normalize(candidate.Quality), Normalize(candidate.Codec),
            NormalizeLanguages(candidate.AudioLanguages), NormalizeLanguages(candidate.SubtitleLanguages));
    }

    /// <summary>Higher for a sharper picture, 0 when the quality names no known resolution.</summary>
    public static int ResolutionRank(string? quality)
    {
        var value = Normalize(quality);
        if (value.Length == 0) return 0;
        foreach (var (rank, tokens) in Resolutions)
            if (tokens.Any(t => value.Contains(t, StringComparison.Ordinal)))
                return rank;
        return 0;
    }

    public static string NormalizeLanguages(string? languages) =>
        string.Join(',', (languages ?? "")
            .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(l => l.ToLowerInvariant())
            .Distinct()
            .Order(StringComparer.Ordinal));

    private static string Normalize(string? value) => value?.Trim().ToLowerInvariant() ?? "";

    private static string? ManualName(string? notes) => string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();

    private static SeriesVersion Build(string key, List<VersionCandidate> members, List<int> catalogueEpisodes)
    {
        var duplicates = members
            .Where(c => c.EpisodeNumber is not null)
            .GroupBy(c => (c.EpisodeNumber, Name: Normalize(c.Name)))
            .SelectMany(g => g.OrderByDescending(c => c.Id).Skip(1))
            .Select(c => c.Id)
            .ToHashSet();

        var first = members[0];
        var isPack = first.EpisodeNumber is null;
        var manual = ManualName(first.Notes);
        var quality = MostCommon(members.Select(c => c.Quality));
        var codec = MostCommon(members.Select(c => c.Codec));
        var audio = MostCommon(members.Select(c => NullIfEmpty(NormalizeLanguages(c.AudioLanguages))));
        var subtitles = MostCommon(members.Select(c => NullIfEmpty(NormalizeLanguages(c.SubtitleLanguages))));
        var episodes = isPack
            ? catalogueEpisodes
            : members.Select(c => c.EpisodeNumber!.Value).Distinct().Order().ToList();
        var collections = members
            .Select(c => new VersionCollection(c.Id, c.EpisodeNumber, c.Name, c.SizeBytes, duplicates.Contains(c.Id),
                c.LocalExists, !string.IsNullOrEmpty(c.LocalPath) && !c.LocalExists))
            .OrderBy(c => c.EpisodeNumber)
            .ThenBy(c => c.Id)
            .ToList();

        var technical = TechnicalLabel(quality, codec);
        return new SeriesVersion(
            Key: key,
            Label: manual ?? (isPack ? $"Season pack{Separator}{technical}" : technical),
            Manual: manual is not null,
            Kind: isPack ? SeriesVersion.PackKind : SeriesVersion.EpisodesKind,
            Quality: quality,
            Codec: codec,
            AudioLanguages: audio,
            SubtitleLanguages: subtitles,
            Episodes: episodes,
            SizeBytes: collections.Where(c => !c.Duplicate).Sum(c => c.SizeBytes),
            CollectionIds: collections.Select(c => c.Id).ToList(),
            DuplicateIds: collections.Where(c => c.Duplicate).Select(c => c.Id).ToList(),
            DuplicateCount: duplicates.Count,
            Collections: collections);
    }

    /// <summary>Automatic versions whose labels clash get their audio languages, then their
    /// subtitle languages, appended.</summary>
    private static List<SeriesVersion> Disambiguate(List<SeriesVersion> versions)
    {
        var result = versions;
        foreach (var extra in (Func<SeriesVersion, string?>[])[v => v.AudioLanguages, v => v.SubtitleLanguages is null ? null : $"subs {v.SubtitleLanguages}"])
        {
            var clashing = result
                .Where(v => !v.Manual)
                .GroupBy(v => v.Label, StringComparer.OrdinalIgnoreCase)
                .Where(g => g.Count() > 1)
                .SelectMany(g => g)
                .Select(v => v.Key)
                .ToHashSet();
            if (clashing.Count == 0) break;
            result = result
                .Select(v => clashing.Contains(v.Key) && extra(v) is { } suffix
                    ? v with { Label = $"{v.Label}{Separator}{suffix}" }
                    : v)
                .ToList();
        }

        return result;
    }

    private static string TechnicalLabel(string? quality, string? codec)
    {
        var label = string.IsNullOrWhiteSpace(quality) ? UnknownQuality : quality.Trim();
        return string.IsNullOrWhiteSpace(codec) ? label : $"{label}{Separator}{codec.Trim()}";
    }

    private static string? MostCommon(IEnumerable<string?> values) =>
        values
            .Select(v => string.IsNullOrWhiteSpace(v) ? null : v.Trim())
            .Where(v => v is not null)
            .GroupBy(v => v!, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => g.Count())
            .Select(g => g.First())
            .FirstOrDefault();

    private static string? NullIfEmpty(string value) => value.Length == 0 ? null : value;
}
