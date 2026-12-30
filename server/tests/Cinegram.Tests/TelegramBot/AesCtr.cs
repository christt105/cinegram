using System.Security.Cryptography;

namespace Cinegram.Tests.TelegramBot;

/// <summary>AES in counter mode, which .NET lacks and MTProto's obfuscated transport uses.</summary>
public sealed class AesCtr : IDisposable
{
    private readonly Aes _aes = Aes.Create();
    private readonly byte[] _counter;
    private readonly byte[] _block = new byte[16];
    private int _used = 16;

    public AesCtr(byte[] key, byte[] counter)
    {
        _aes.Key = key;
        _counter = (byte[])counter.Clone();
    }

    public void Apply(Span<byte> data)
    {
        for (var i = 0; i < data.Length; i++)
        {
            if (_used == 16)
                NextBlock();
            data[i] ^= _block[_used++];
        }
    }

    public void Dispose() => _aes.Dispose();

    private void NextBlock()
    {
        _aes.EncryptEcb(_counter, _block, PaddingMode.None);
        _used = 0;
        for (var i = 15; i >= 0 && ++_counter[i] == 0; i--)
        {
        }
    }
}
