using System.Text.Json.Serialization;

namespace Cinegram.Transfers;

/// <summary>
/// A download task as the web lists it, in the queue and in the history: the task row plus what it
/// downloads, how big it is, where it stands in the queue and which catalogue page it belongs to.
/// </summary>
public class DownloadTaskView
{
    [JsonPropertyName("id")] public int Id { get; set; }
    [JsonPropertyName("collection_id")] public int CollectionId { get; set; }
    [JsonPropertyName("name_suffix")] public string? NameSuffix { get; set; }
    [JsonPropertyName("title")] public string Title { get; set; } = "Unknown";
    [JsonPropertyName("version")] public string? Version { get; set; }
    [JsonPropertyName("status")] public string Status { get; set; } = "";
    [JsonPropertyName("progress")] public int Progress { get; set; }
    [JsonPropertyName("error_message")] public string? ErrorMessage { get; set; }
    [JsonPropertyName("created_at")] public DateTime CreatedAt { get; set; }
    [JsonPropertyName("completed_at")] public DateTime? CompletedAt { get; set; }

    /// <summary>What a running download is doing right now; null when it is not running.</summary>
    [JsonPropertyName("live")] public DownloadLiveView? Live { get; set; }

    /// <summary>The sum of the collection's file sizes; null once the collection is gone.</summary>
    [JsonPropertyName("size_bytes")] public long? SizeBytes { get; set; }

    /// <summary>1 for the next download to run, counting only pending and downloading tasks by id.</summary>
    [JsonPropertyName("queue_position")] public int? QueuePosition { get; set; }

    /// <summary>"movie", "episode" or "season"; null once the collection is gone.</summary>
    [JsonPropertyName("media_type")] public string? MediaType { get; set; }

    [JsonPropertyName("movie_id")] public int? MovieId { get; set; }
    [JsonPropertyName("series_id")] public int? SeriesId { get; set; }
    [JsonPropertyName("season_number")] public int? SeasonNumber { get; set; }
    [JsonPropertyName("episode_number")] public int? EpisodeNumber { get; set; }

    /// <summary>The TMDB id of the movie or series, which opens its title page; null when unknown.</summary>
    [JsonPropertyName("tmdb_id")] public int? TmdbId { get; set; }

    /// <summary>"movie" or "tv", the title page's media type; null once the collection is gone.</summary>
    [JsonPropertyName("title_media_type")] public string? TitleMediaType { get; set; }
}
