namespace Cinegram.TelegramBot;

/// <summary>
/// The work <see cref="TelegramStartup"/> does to bring the bot up, apart from the retries around it.
/// </summary>
public interface ITelegramStartupSteps
{
    /// <summary>Logs the bot in, registers its commands and connects the update handlers.</summary>
    /// <returns>The bot's username.</returns>
    Task<string> ConnectBotAsync(CancellationToken ct);

    /// <summary>Resumes the account's saved session. Never fatal: without it transfers go through the bot.</summary>
    Task ResumeAccountAsync(string botUsername, CancellationToken ct);

    /// <summary>Puts back the transfers a restart cut off.</summary>
    Task RecoverInterruptedTransfersAsync(CancellationToken ct);

    /// <summary>Tells the owner the bot is up.</summary>
    Task GreetOwnerAsync(CancellationToken ct);
}
