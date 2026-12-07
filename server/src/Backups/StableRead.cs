using Microsoft.Win32.SafeHandles;

namespace Cinegram.Backups;

/// <summary>
/// Reads a file that another writer may rewrite at any moment, such as the account session, and
/// only returns bytes that two consecutive reads agree on, so a half-written file is never taken
/// for a good one.
/// </summary>
public static class StableRead
{
    private const int Attempts = 5;
    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(50);

    public static async Task<byte[]> ReadAsync(Func<byte[]> read, CancellationToken ct = default)
    {
        var previous = read();
        for (var attempt = 1; attempt < Attempts; attempt++)
        {
            await Task.Delay(Pause, ct);
            var current = read();
            if (current.AsSpan().SequenceEqual(previous)) return current;
            previous = current;
        }

        throw new IOException("The file kept changing while it was being read.");
    }

    public static byte[] ReadShared(string path)
    {
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var bytes = new byte[input.Length];
        input.ReadExactly(bytes);
        return bytes;
    }

    /// <summary>Reads the whole file behind an open handle with positional reads, which neither
    /// need the file to be shareable nor move the position of the stream that owns the handle.</summary>
    public static byte[] ReadHandle(SafeFileHandle handle)
    {
        var bytes = new byte[RandomAccess.GetLength(handle)];
        var done = 0;
        while (done < bytes.Length)
        {
            var read = RandomAccess.Read(handle, bytes.AsSpan(done), done);
            if (read == 0) break;
            done += read;
        }

        return done == bytes.Length ? bytes : bytes[..done];
    }
}
