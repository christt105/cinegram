using TL;

namespace Cinegram.TelegramBot;

/// <summary>
/// Sorts what Telegram answered with into errors that a retry can get past and errors that only a
/// change of settings or a new login fixes.
/// </summary>
public static class TelegramErrors
{
    /// <summary>
    /// The bot token or the api id is wrong, revoked or banned: asking again gives the same answer.
    /// Telegram names these errors after the credential (<c>ACCESS_TOKEN_INVALID</c>,
    /// <c>API_ID_INVALID</c>, <c>USER_DEACTIVATED</c>) and answers them with 400 or 401.
    /// </summary>
    public static bool IsInvalidCredential(Exception error) =>
        Find(error) is { Code: 400 or 401 } rpc
        && (rpc.Message.Contains("TOKEN", StringComparison.Ordinal)
            || rpc.Message.StartsWith("API_ID", StringComparison.Ordinal)
            || rpc.Message.StartsWith("USER_DEACTIVATED", StringComparison.Ordinal));

    /// <summary>
    /// Telegram refused the connection's authorization, such as <c>AUTH_KEY_UNREGISTERED</c> from a
    /// client that ended up on a data centre where the session is not logged in.
    /// </summary>
    public static bool IsUnauthorized(Exception error) => Find(error) is { Code: 401 };

    private static RpcException? Find(Exception? error)
    {
        for (; error != null; error = error.InnerException)
        {
            if (error is RpcException rpc)
                return rpc;
            if (error is AggregateException { InnerExceptions.Count: 1 } aggregate)
                return Find(aggregate.InnerExceptions[0]);
        }

        return null;
    }
}
