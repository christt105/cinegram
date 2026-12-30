namespace Cinegram.Infrastructure;

/// <summary>
/// Which host names the web and the API answer to. An IP address and <c>localhost</c> always work;
/// <c>ALLOWED_HOSTS</c> adds names (comma separated, <c>*.example.com</c> for a domain and its
/// subdomains), or turns the check off with <c>*</c>. Refusing unknown names keeps a page on
/// another site from reaching the API by pointing its own domain at this server.
/// </summary>
public sealed record WebAccessOptions(IReadOnlyList<string> AllowedHosts)
{
    public static WebAccessOptions Read(Func<string, string?> read) => new(
        (Settings.Text(read, "ALLOWED_HOSTS") ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(host => host.ToLowerInvariant())
            .ToList());

    public bool AnyHost => AllowedHosts.Contains("*");

    public string Describe() => AnyHost
        ? "any host name"
        : AllowedHosts.Count == 0
            ? "IP addresses and localhost"
            : $"IP addresses, localhost and {string.Join(", ", AllowedHosts)}";
}
