namespace Cinegram.Transfers;

/// <summary>
/// Where one downloaded video goes in the library. <see cref="EpisodeNumber"/> is null for a movie.
/// </summary>
public sealed record VideoPlacement(string Source, string Destination, int? SeasonNumber, int? EpisodeNumber);
