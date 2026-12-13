using System.Net;

namespace Cinegram.Infrastructure;

/// <summary>
/// Keeps other web pages from using the API through a browser on the LAN, without a login. A
/// request whose Host is not an IP address, <c>localhost</c> or a name in
/// <see cref="WebAccessOptions"/> gets 400. A request that changes something (anything but GET,
/// HEAD and OPTIONS) gets 403 when the browser says it comes from another site: by
/// <c>Sec-Fetch-Site</c> when the browser sends it, otherwise by an <c>Origin</c> that does not
/// match the Host. Clients that send neither header, such as curl or scripts, are let through.
/// </summary>
public sealed class LanRequestGuard(RequestDelegate next, WebAccessOptions options)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var request = context.Request;

        if (!IsAllowedHost(request.Host.Host, options))
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            await context.Response.WriteAsync("Unknown host name. Add it to ALLOWED_HOSTS to use it.");
            return;
        }

        if (IsCrossSiteChange(request.Method, request.Headers["Sec-Fetch-Site"], request.Headers.Origin, request.Host.Value))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.Response.WriteAsync("Requests from other sites cannot change anything.");
            return;
        }

        await next(context);
    }

    public static bool IsAllowedHost(string? host, WebAccessOptions options)
    {
        if (string.IsNullOrEmpty(host) || options.AnyHost) return true;

        var name = host.Trim('[', ']').TrimEnd('.').ToLowerInvariant();
        if (name == "localhost" || IPAddress.TryParse(name, out _)) return true;

        return options.AllowedHosts.Any(allowed => allowed.StartsWith("*.", StringComparison.Ordinal)
            ? name == allowed[2..] || name.EndsWith(allowed[1..], StringComparison.Ordinal)
            : name == allowed);
    }

    public static bool IsCrossSiteChange(string method, string? secFetchSite, string? origin, string? host)
    {
        if (HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method)) return false;

        if (!string.IsNullOrEmpty(secFetchSite))
            return secFetchSite is not ("same-origin" or "none");

        if (string.IsNullOrEmpty(origin)) return false;

        return !Uri.TryCreate(origin, UriKind.Absolute, out var originUri)
               || !string.Equals(originUri.Authority, host, StringComparison.OrdinalIgnoreCase);
    }
}
