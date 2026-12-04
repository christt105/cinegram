using Cinegram.Jellyfin;

namespace Cinegram.Health;

/// <summary>
/// The counters the web's navigation shows, read in one request: watched files waiting to be
/// moved into the library, both transfer queues, collections matched to nothing, and Jellyfin.
/// </summary>
public sealed record StatusReport(
    int WatchedPending,
    QueueCounts Downloads,
    QueueCounts Uploads,
    int Orphans,
    JellyfinConnection Jellyfin);
