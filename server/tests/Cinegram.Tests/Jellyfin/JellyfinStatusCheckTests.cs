using System.Net;
using System.Net.Http;
using Xunit;
using Cinegram.Jellyfin;

namespace Cinegram.Tests.Jellyfin;

public class JellyfinStatusCheckTests
{
    private sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(answer(request));
        }
    }

    private static readonly JellyfinSettings Configured = new("http://jellyfin:8096/", "secret", []);

    private DateTimeOffset _now = new(2026, 12, 4, 10, 0, 0, TimeSpan.Zero);

    private JellyfinStatusCheck Check(FakeHandler handler, JellyfinSettings? settings = null) =>
        new(settings ?? Configured, () => _now, handler);

    [Fact]
    public async Task GetAsync_WhenJellyfinAcceptsTheToken_IsReachableAndAuthenticated()
    {
        var handler = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK));
        using var check = Check(handler);

        var connection = await check.GetAsync();

        Assert.Equal(new JellyfinConnection(true, true, true, null), connection);
        var request = Assert.Single(handler.Requests);
        Assert.Equal("http://jellyfin:8096/System/Info", request.RequestUri!.ToString());
        Assert.Equal(JellyfinAuthorization.Scheme, request.Headers.Authorization!.Scheme);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task GetAsync_WhenJellyfinRejectsTheToken_IsReachableButNotAuthenticated(HttpStatusCode code)
    {
        using var check = Check(new FakeHandler(_ => new HttpResponseMessage(code)));

        var connection = await check.GetAsync();

        Assert.True(connection.Reachable);
        Assert.False(connection.Authenticated);
        Assert.Equal($"Jellyfin rejected the token ({(int)code})", connection.Error);
    }

    [Fact]
    public async Task GetAsync_WhenJellyfinFails_ReportsItsStatusCode()
    {
        using var check = Check(new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.BadGateway)));

        var connection = await check.GetAsync();

        Assert.Equal(new JellyfinConnection(true, true, false, "Jellyfin answered 502"), connection);
    }

    [Fact]
    public async Task GetAsync_WhenJellyfinCannotBeReached_IsNotReachable()
    {
        using var check = Check(new FakeHandler(_ => throw new HttpRequestException("Connection refused")));

        var connection = await check.GetAsync();

        Assert.False(connection.Reachable);
        Assert.False(connection.Authenticated);
        Assert.Equal("Jellyfin unreachable: Connection refused", connection.Error);
    }

    [Fact]
    public async Task GetAsync_WhenJellyfinTimesOut_IsNotReachable()
    {
        using var check = Check(new FakeHandler(_ => throw new TaskCanceledException("timeout")));

        var connection = await check.GetAsync();

        Assert.Equal(new JellyfinConnection(true, false, false, "Jellyfin did not answer in time"), connection);
    }

    [Fact]
    public async Task GetAsync_WithoutUrlOrToken_DoesNotCallAnything()
    {
        var handler = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK));
        using var check = Check(handler, new JellyfinSettings("http://jellyfin:8096", null, []));

        var connection = await check.GetAsync();

        Assert.Same(JellyfinConnection.NotConfigured, connection);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task GetAsync_KeepsTheResultForThirtySeconds()
    {
        var code = HttpStatusCode.OK;
        var handler = new FakeHandler(_ => new HttpResponseMessage(code));
        using var check = Check(handler);

        Assert.True((await check.GetAsync()).Authenticated);
        code = HttpStatusCode.Unauthorized;
        _now += JellyfinStatusCheck.CacheFor - TimeSpan.FromSeconds(1);

        Assert.True((await check.GetAsync()).Authenticated);
        Assert.Single(handler.Requests);

        _now += TimeSpan.FromSeconds(1);

        Assert.False((await check.GetAsync()).Authenticated);
        Assert.Equal(2, handler.Requests.Count);
    }

    [Fact]
    public async Task GetAsync_ConcurrentReaders_ShareOneRequest()
    {
        var release = new TaskCompletionSource();
        var handler = new FakeHandler(_ =>
        {
            release.Task.Wait();
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        using var check = Check(handler);

        var readers = Enumerable.Range(0, 5).Select(_ => Task.Run(() => check.GetAsync())).ToList();
        await Task.Delay(100);
        release.SetResult();
        await Task.WhenAll(readers);

        Assert.Single(handler.Requests);
    }
}
