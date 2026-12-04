namespace Cinegram.Jellyfin;

/// <summary>
/// Whether Jellyfin answered an authenticated request with the server's token.
/// </summary>
/// <param name="Configured">Whether JELLYFIN_URL and JELLYFIN_TOKEN are both set.</param>
/// <param name="Reachable">Whether Jellyfin answered at all.</param>
/// <param name="Authenticated">Whether it accepted the token.</param>
/// <param name="Error">A short reason when it is not both reachable and authenticated.</param>
public sealed record JellyfinConnection(bool Configured, bool Reachable, bool Authenticated, string? Error)
{
    public static readonly JellyfinConnection NotConfigured =
        new(false, false, false, "JELLYFIN_URL or JELLYFIN_TOKEN is not set");
}
