namespace Cinegram.Versions;

/// <summary>The versions of one season in default order, next to the season's episode numbers in
/// the catalogue.</summary>
public sealed record SeasonVersions(int Season, IReadOnlyList<int> Episodes, IReadOnlyList<SeriesVersion> Versions);
