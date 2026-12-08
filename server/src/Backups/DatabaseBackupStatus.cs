namespace Cinegram.Backups;

/// <summary>Holds the <see cref="DatabaseBackupState"/> the health report shows.</summary>
public sealed class DatabaseBackupStatus
{
    private volatile DatabaseBackupState _current = new(null, null, null, null);

    public DatabaseBackupState Current => _current;

    public void Succeeded(DateTimeOffset at, string set) =>
        _current = new DatabaseBackupState(at, at, set, null);

    public void Partial(DateTimeOffset at, string set, string problem) =>
        _current = new DatabaseBackupState(at, at, set, problem);

    public void Failed(DateTimeOffset at, string problem) =>
        _current = _current with { LastAttempt = at, Problem = problem };
}
