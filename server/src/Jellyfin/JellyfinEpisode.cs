namespace Cinegram.Jellyfin;

/// <summary>
/// The slice of a Jellyfin Episode item coverage needs: the series it belongs to, its season and
/// episode numbers (null when Jellyfin could not number it) and whether it is a metadata-only
/// placeholder with no video file (LocationType "Virtual").
/// </summary>
public record JellyfinEpisode(string SeriesId, int? SeasonNumber, int? EpisodeNumber, bool IsVirtual);
