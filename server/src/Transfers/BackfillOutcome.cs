namespace Cinegram.Transfers;

public enum BackfillOutcome
{
    Completed,
    /// <summary>No account session, so there is nothing to read.</summary>
    NoAccount,
    AlreadyRunning,
}
