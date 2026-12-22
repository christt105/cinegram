using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;
using Cinegram.Infrastructure;

namespace Cinegram.Tests.Infrastructure;

public class LanRequestGuardTests : IAsyncDisposable
{
    private WebApplication? _app;
    private int _enqueued;

    public async ValueTask DisposeAsync()
    {
        if (_app is not null)
            await _app.DisposeAsync();
    }

    private async Task<HttpClient> StartAsync(params string[] allowedHosts)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddSingleton(new WebAccessOptions(allowedHosts));
        _app = builder.Build();
        _app.UseMiddleware<LanRequestGuard>();
        _app.MapPost("/api/downloads/enqueue/collection/{id:int}", (int id) =>
        {
            _enqueued++;
            return Results.Ok(new { status = "ok" });
        });
        _app.MapGet("/api/version", () => Results.Ok(new { version = "dev" }));
        await _app.StartAsync();

        var address = _app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        return new HttpClient { BaseAddress = new Uri(address) };
    }

    private static HttpRequestMessage Enqueue(string? secFetchSite = null, string? origin = null, string? host = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/downloads/enqueue/collection/1");
        if (secFetchSite is not null) request.Headers.Add("Sec-Fetch-Site", secFetchSite);
        if (origin is not null) request.Headers.Add("Origin", origin);
        if (host is not null) request.Headers.Host = host;
        return request;
    }

    [Theory]
    [InlineData("cross-site")]
    [InlineData("same-site")]
    public async Task An_enqueue_another_site_sends_through_the_browser_is_refused(string secFetchSite)
    {
        using var http = await StartAsync();

        using var response = await http.SendAsync(Enqueue(secFetchSite, "http://evil.example"));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(0, _enqueued);
    }

    [Fact]
    public async Task An_enqueue_from_an_origin_that_is_not_this_host_is_refused_by_older_browsers_too()
    {
        using var http = await StartAsync();

        using var response = await http.SendAsync(Enqueue(origin: "http://evil.example"));
        using var nullOrigin = await http.SendAsync(Enqueue(origin: "null"));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, nullOrigin.StatusCode);
        Assert.Equal(0, _enqueued);
    }

    [Fact]
    public async Task The_web_itself_curl_and_scripts_can_enqueue()
    {
        using var http = await StartAsync();
        var self = http.BaseAddress!.GetLeftPart(UriPartial.Authority);

        using var sameOrigin = await http.SendAsync(Enqueue("same-origin", self));
        using var typedUrl = await http.SendAsync(Enqueue("none"));
        using var olderBrowser = await http.SendAsync(Enqueue(origin: self));
        using var curl = await http.SendAsync(Enqueue());

        Assert.All([sameOrigin, typedUrl, olderBrowser, curl], r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        Assert.Equal(4, _enqueued);
    }

    [Fact]
    public async Task Reads_from_another_site_are_not_blocked()
    {
        using var http = await StartAsync();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/version");
        request.Headers.Add("Sec-Fetch-Site", "cross-site");

        using var response = await http.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("evil.example")]
    [InlineData("cinegram.example.evil")]
    public async Task A_host_name_that_is_not_allowed_gets_nothing(string host)
    {
        using var http = await StartAsync("cinegram.example");
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/version");
        request.Headers.Host = host;

        using var response = await http.SendAsync(request);
        using var enqueue = await http.SendAsync(Enqueue(host: host));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, enqueue.StatusCode);
        Assert.Equal(0, _enqueued);
    }

    [Theory]
    [InlineData("192.168.1.15:5173", new string[0], true)]
    [InlineData("[::1]:5173", new string[0], true)]
    [InlineData("localhost:5173", new string[0], true)]
    [InlineData("LOCALHOST", new string[0], true)]
    [InlineData("", new string[0], true)]
    [InlineData("nas.lan:5173", new string[0], false)]
    [InlineData("nas.lan:5173", new[] { "nas.lan" }, true)]
    [InlineData("NAS.lan.", new[] { "nas.lan" }, true)]
    [InlineData("server.tail1234.ts.net", new[] { "*.ts.net" }, true)]
    [InlineData("ts.net", new[] { "*.ts.net" }, true)]
    [InlineData("evilts.net", new[] { "*.ts.net" }, false)]
    [InlineData("anything.example", new[] { "*" }, true)]
    public void Host_names(string hostHeader, string[] allowed, bool accepted)
    {
        var host = HostString.FromUriComponent(hostHeader).Host;

        Assert.Equal(accepted, LanRequestGuard.IsAllowedHost(host, new WebAccessOptions(allowed)));
    }

    [Fact]
    public void Allowed_hosts_come_from_a_comma_separated_list()
    {
        var options = WebAccessOptions.Read(name => name == "ALLOWED_HOSTS" ? " NAS.lan, *.ts.net ,," : null);

        Assert.Equal(["nas.lan", "*.ts.net"], options.AllowedHosts);
        Assert.False(options.AnyHost);
        Assert.Empty(WebAccessOptions.Read(_ => null).AllowedHosts);
        Assert.True(WebAccessOptions.Read(_ => "*").AnyHost);
    }
}
