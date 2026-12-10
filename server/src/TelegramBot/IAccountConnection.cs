namespace Cinegram.TelegramBot;

/// <summary>The account's session as <see cref="AccountHeartbeat"/> watches it.</summary>
public interface IAccountConnection
{
    AccountSession Session { get; }

    /// <summary>Whether the session is restored and transfers may go through the account.</summary>
    bool IsAuthenticated { get; }

    /// <summary>Makes a request that needs the session to be authorized; throws when it gets no answer.</summary>
    Task ProbeAsync(TimeSpan timeout, CancellationToken ct);

    /// <summary>Drops the client and resumes the saved session from scratch, like a restart would.</summary>
    /// <returns>Whether the session came back.</returns>
    Task<bool> ReconnectAsync(CancellationToken ct);
}
