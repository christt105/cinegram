namespace Cinegram.Versions;

/// <summary>A value, or why there is none. <see cref="Season"/> names the season an error is about.</summary>
public sealed record VersionResult<T>(T? Value, VersionError Error = VersionError.None, int? Season = null) where T : class
{
    public static VersionResult<T> Fail(VersionError error, int? season = null) => new(null, error, season);
}
