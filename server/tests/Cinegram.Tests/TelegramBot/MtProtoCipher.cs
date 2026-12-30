using System.Security.Cryptography;

namespace Cinegram.Tests.TelegramBot;

/// <summary>MTProto 2.0 message encryption, from the server's side of the connection.</summary>
public sealed class MtProtoCipher(byte[] authKey)
{
    private const int FromClient = 0;
    private const int FromServer = 8;

    private readonly byte[] _authKeyId = SHA1.HashData(authKey)[12..20];

    public byte[] Decrypt(byte[] packet)
    {
        if (!packet.AsSpan(0, 8).SequenceEqual(_authKeyId))
            throw new CryptographicException("The client did not use the saved authorization key.");
        return Ige(packet[24..], packet[8..24], FromClient, encrypt: false);
    }

    public byte[] Encrypt(byte[] message)
    {
        var padded = new byte[(message.Length + 12 + 15) / 16 * 16];
        message.CopyTo(padded, 0);
        var messageKey = SHA256.HashData([.. authKey[(88 + FromServer)..(120 + FromServer)], .. padded])[8..24];
        return [.. _authKeyId, .. messageKey, .. Ige(padded, messageKey, FromServer, encrypt: true)];
    }

    private byte[] Ige(byte[] input, byte[] messageKey, int side, bool encrypt)
    {
        var a = SHA256.HashData([.. messageKey, .. authKey[side..(side + 36)]]);
        var b = SHA256.HashData([.. authKey[(40 + side)..(76 + side)], .. messageKey]);
        using var aes = Aes.Create();
        aes.Key = [.. a[..8], .. b[8..24], .. a[24..]];
        byte[] iv = [.. b[..8], .. a[8..24], .. b[24..]];
        var (before, after) = encrypt ? (iv[..16], iv[16..]) : (iv[16..], iv[..16]);

        var output = new byte[input.Length];
        for (var at = 0; at < input.Length; at += 16)
        {
            var source = input[at..(at + 16)];
            var mixed = Xor(source, before);
            var block = Xor(encrypt
                ? aes.EncryptEcb(mixed, PaddingMode.None)
                : aes.DecryptEcb(mixed, PaddingMode.None), after);
            block.CopyTo(output, at);
            (before, after) = (block, source);
        }

        return output;
    }

    private static byte[] Xor(byte[] left, byte[] right) => left.Zip(right, (l, r) => (byte)(l ^ r)).ToArray();
}
