namespace Cinegram.Backups;

/// <summary>The outcome of the latest periodic database backup since the process started.</summary>
/// <param name="LastSet">The directory of the latest set written successfully.</param>
/// <param name="Problem">Why the latest attempt failed; null when it succeeded.</param>
public sealed record DatabaseBackupState(
    DateTimeOffset? LastAttempt,
    DateTimeOffset? LastSuccess,
    string? LastSet,
    string? Problem);
