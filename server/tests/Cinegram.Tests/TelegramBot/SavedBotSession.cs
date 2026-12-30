using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using TL;

namespace Cinegram.Tests.TelegramBot;

/// <summary>Writes the session a bot saved on an earlier run, as WTelegramBot stores it.</summary>
public static class SavedBotSession
{
    /// <param name="userId">The logged-in bot, or 0 for a connection that never logged in.</param>
    public static void Write(string databasePath, int apiId, string apiHash, byte[] authKey, DcOption dataCentre, long userId)
    {
        var option = new { dataCentre.id, dataCentre.ip_address, dataCentre.port };
        var session = new
        {
            ApiId = apiId,
            UserId = userId,
            MainDC = dataCentre.id,
            DCSessions = new Dictionary<string, object>
            {
                [dataCentre.id.ToString()] = new { AuthKey = authKey, UserId = userId, Salt = 1L, DataCenter = option, Layer = Layer.Version },
            },
            DcOptions = new[] { option },
        };
        var json = JsonSerializer.SerializeToUtf8Bytes(session);

        using var aes = Aes.Create();
        aes.Key = Convert.FromHexString(apiHash);
        byte[] signed = [.. SHA256.HashData(json), .. json];
        byte[] data = [.. aes.IV, .. aes.EncryptCbc(signed, aes.IV)];

        using var connection = new SqliteConnection($"Data Source={databasePath}");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE WTB_Session (Name VARCHAR(32) NOT NULL PRIMARY KEY, Data BLOB NOT NULL, LastUpdateId INT NOT NULL, AllowedUpdates INT NOT NULL);
            INSERT INTO WTB_Session VALUES ('WTelegramBot', $data, 0, -1);
            """;
        command.Parameters.AddWithValue("$data", data);
        command.ExecuteNonQuery();
    }
}
