using Telegram.Bot.Polling;
using Telegram.Bot.Types.Enums;
using Message = WTelegram.Types.Message;
using Update = WTelegram.Types.Update;
using Cinegram.Infrastructure;
using Cinegram.TelegramBot.Handlers;
using Cinegram.Transfers;

namespace Cinegram.TelegramBot;

/// <summary>
/// Takes the bot's updates and hands each one to the handler for its kind: commands, callback
/// buttons, files, a reply to a pending action or plain text. Only the authorized users get through.
/// </summary>
public class BotDispatcher
{
    private readonly BotConnection _connection;
    private readonly CallbackQueryHandler _callbackQueryHandler;
    private readonly CommandHandler _commandHandler;

    private readonly FileHandler _fileHandler;
    private readonly MessageHandler _messageHandler;
    private readonly PendingActionHandler _pendingActionHandler;
    private readonly UploadEchoRegistry _uploadEchoes;
    private readonly TelegramOptions _telegram;
    private int _handlersConnected;

    public BotDispatcher(BotConnection connection, CommandHandler commandHandler, CallbackQueryHandler callbackQueryHandler,
        FileHandler fileHandler, MessageHandler messageHandler, PendingActionHandler pendingActionHandler,
        UploadEchoRegistry uploadEchoes, TelegramOptions telegram)
    {
        _telegram = telegram;
        _connection = connection;
        _commandHandler = commandHandler;
        _callbackQueryHandler = callbackQueryHandler;
        _fileHandler = fileHandler;
        _messageHandler = messageHandler;
        _pendingActionHandler = pendingActionHandler;
        _uploadEchoes = uploadEchoes;
    }

    private WTelegram.Bot Bot => _connection.Bot;

    /// <summary>
    /// Logs the bot in, drops what piled up while it was down, registers the "/" menu and connects
    /// the update handlers, once however many times a failed startup calls this again.
    /// </summary>
    /// <returns>The bot's username.</returns>
    public async Task<string> ConnectAsync()
    {
        await _connection.LogInAsync();
        var me = await Bot.GetMe();
        Log.Info($"Bot connected as @{me.Username}");

        await Bot.DropPendingUpdates();

        // Register the command list so it shows up in Telegram's "/" autocomplete menu.
        await Bot.SetMyCommands(_commandHandler.GetMenuCommands());

        if (Interlocked.Exchange(ref _handlersConnected, 1) == 0)
        {
            Bot.OnMessage += HandleMessage;
            Bot.OnUpdate += HandleUpdate;
            Bot.OnError += HandleError;
        }

        Log.Info("Bot initialized. Waiting for updates...");
        return me.Username!;
    }

    public async Task GreetOwnerAsync(CancellationToken ct) =>
        await Bot.SendMessage(_telegram.OwnerUserId, "Bot started").WaitAsync(ct);

    public async Task HandleMessage(Message msg, UpdateType type)
    {
        if (msg.From == null || !_telegram.IsAllowed(msg.From.Id))
        {
            Log.Info($"User {msg.From?.Username} with ID({msg.From?.Id}) is not allowed.");
            return;
        }

        if (!BotChatFilter.Accepts(msg.Chat.Type))
        {
            Log.Info($"Ignoring message {msg.MessageId} from a {msg.Chat.Type} chat; the bot only works in private chats.");
            return;
        }

        if (msg.Document != null || msg.Video != null)
        {
            // A file the account uploaded arrives here as an ordinary incoming document. The
            // uploader is waiting for it to learn the bot's own id for the file, and registers
            // it itself with both ids; handling it again would enqueue a second identification.
            var incomingName = msg.Document?.FileName ?? msg.Video?.FileName;
            var incomingSize = msg.Document?.FileSize ?? msg.Video?.FileSize ?? 0;

            if (_uploadEchoes.TryClaim(incomingName, incomingSize, msg.MessageId))
                Log.Info($"Message {msg.MessageId} is the bot's copy of {incomingName}, uploaded by the account.");
            else
                await _fileHandler.Handle(msg, type);
        }

        if (!string.IsNullOrEmpty(msg.Text))
        {
            if (msg.Text.StartsWith('/'))
                await _commandHandler.Handle(msg, type);
            else
                if (_pendingActionHandler.HasPendingAction())
                    await _pendingActionHandler.Handle(msg, type);
                else
                    await _messageHandler.Handle(msg, type);
        }
    }

    /// <summary>
    /// Stops the button's loading indicator. Telegram only accepts the answer for a short while after
    /// the press, so a slow callback may come back too late; that is logged, not thrown.
    /// </summary>
    private async Task AnswerCallbackQuery(string callbackQueryId, string? notice)
    {
        try
        {
            await Bot.AnswerCallbackQuery(callbackQueryId, notice);
        }
        catch (Exception ex)
        {
            Log.Info($"Could not answer callback query {callbackQueryId}: {ex.Message}");
        }
    }

    private async Task HandleUpdate(Update update)
    {
        switch (update.Type)
        {
            case UpdateType.CallbackQuery:
                if (update.CallbackQuery == null)
                {
                    Log.Error("Update type is CallbackQuery but no callback query was provided.");
                    return;
                }

                var callback = update.CallbackQuery;

                if (callback.From == null || !_telegram.IsAllowed(callback.From.Id))
                {
                    Log.Info($"User {callback.From?.Username} with ID({callback.From?.Id}) is not allowed.");
                    return;
                }

                if (!BotChatFilter.Accepts(callback.Message?.Chat.Type))
                {
                    Log.Info($"Ignoring callback query {callback.Id} outside a private chat.");
                    return;
                }

                var notice = await _callbackQueryHandler.HandleCallbackQueryAsync(callback);
                await AnswerCallbackQuery(callback.Id, notice);
                break;
            case UpdateType.Unknown:
                Console.WriteLine("Unknown update type: {0}", update.TLUpdate?.GetType().Name);
                break;
            default:
                Console.WriteLine($"No case to {update.Type}. {update.TLUpdate?.GetType().Name}");
                break;
        }
    }

    private Task HandleError(Exception e, HandleErrorSource src)
    {
        Log.Error($"Error ({src}) at {e.Source}", e);
        return Task.CompletedTask;
    }
}