namespace Cinegram.Transfers;

/// <summary>
/// What one backfill pass did. <see cref="StillMissing"/> counts the bot-stored rows that have a
/// document id but no account message id after the pass.
/// </summary>
public sealed record BackfillResult(
    BackfillOutcome Outcome, bool Full, int Scanned, int Matched, int Updated, int StillMissing)
{
    public static BackfillResult NoAccount { get; } = new(BackfillOutcome.NoAccount, false, 0, 0, 0, 0);

    public static BackfillResult AlreadyRunning { get; } = new(BackfillOutcome.AlreadyRunning, false, 0, 0, 0, 0);
}
