using Telegram.Bot.Types.Enums;

namespace Cinegram.TelegramBot;

/// <summary>
/// The bot only works in private chats with an authorized user. In a group even an authorized
/// user's command would answer with library details that every member of the group can read.
/// </summary>
public static class BotChatFilter
{
    /// <summary>Whether a message or button press in a chat of <paramref name="chatType"/> is handled.
    /// A button press with no message to tell its chat by is refused.</summary>
    public static bool Accepts(ChatType? chatType) => chatType == ChatType.Private;
}
