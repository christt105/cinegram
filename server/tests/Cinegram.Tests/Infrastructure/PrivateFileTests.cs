using System.Runtime.Versioning;
using Xunit;
using Cinegram.Infrastructure;

namespace Cinegram.Tests.Infrastructure;

[UnsupportedOSPlatform("windows")]
public class PrivateFileTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("cinegram-private-file-test-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void A_session_readable_by_everyone_becomes_owner_only()
    {
        var session = Path.Combine(_dir, "user_client.session");
        File.WriteAllBytes(session, [1, 2, 3]);
        File.SetUnixFileMode(session, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);

        Assert.True(PrivateFile.Restrict(session));

        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(session));
        Assert.False(PrivateFile.Restrict(session));
        Assert.Equal([1, 2, 3], File.ReadAllBytes(session));
    }

    [Fact]
    public void A_missing_session_is_left_alone()
    {
        Assert.False(PrivateFile.Restrict(Path.Combine(_dir, "missing.session")));
    }
}
