namespace Cinegram.Health;

/// <summary>Tasks of one queue by state: transferring now, waiting their turn, and failed.</summary>
public sealed record QueueCounts(int Running, int Queued, int Failed);
