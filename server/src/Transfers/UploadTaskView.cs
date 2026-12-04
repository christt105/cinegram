using System.Text.Json.Serialization;

namespace Cinegram.Transfers;

/// <summary>
/// An upload task as the web lists it, in the queue and in the history: the task row plus the size
/// of what it uploads, where it stands in the queue and the Jellyfin item its page shows.
/// </summary>
public class UploadTaskView
{
    [JsonPropertyName("id")] public int Id { get; set; }
    [JsonPropertyName("jellyfin_id")] public string JellyfinId { get; set; } = "";
    [JsonPropertyName("tmdb_id")] public int? TmdbId { get; set; }
    [JsonPropertyName("media_type")] public string MediaType { get; set; } = "";
    [JsonPropertyName("path")] public string Path { get; set; } = "";
    [JsonPropertyName("title")] public string Title { get; set; } = "";
    [JsonPropertyName("year")] public int? Year { get; set; }
    [JsonPropertyName("status")] public string Status { get; set; } = "";
    [JsonPropertyName("progress")] public int Progress { get; set; }
    [JsonPropertyName("error_message")] public string? ErrorMessage { get; set; }
    [JsonPropertyName("created_at")] public DateTime CreatedAt { get; set; }
    [JsonPropertyName("completed_at")] public DateTime? CompletedAt { get; set; }

    /// <summary>The bytes of the video files the uploader would send, null when the path is not readable here.</summary>
    [JsonPropertyName("size_bytes")] public long? SizeBytes { get; set; }

    /// <summary>1 for the next upload to run, counting only pending and uploading tasks by id.</summary>
    [JsonPropertyName("queue_position")] public int? QueuePosition { get; set; }

    /// <summary>
    /// The Jellyfin item whose page shows this upload: the series for a season or episode of a series
    /// Jellyfin lists with the same TMDB id, otherwise <see cref="JellyfinId"/> itself.
    /// </summary>
    [JsonPropertyName("jellyfin_link_id")] public string JellyfinLinkId { get; set; } = "";

    /// <summary>The Jellyfin name of the series behind <see cref="JellyfinLinkId"/>; null for a movie or an unresolved item.</summary>
    [JsonPropertyName("series_title")] public string? SeriesTitle { get; set; }
}
