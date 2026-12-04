using System.Collections.Concurrent;
using System.Net;
using System.Text;

namespace Cinegram.Tests.Titles;

/// <summary>An HTTP handler that answers from a function and records every request URL.</summary>
public sealed class RecordingHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> answer) : HttpMessageHandler
{
    public ConcurrentQueue<string> Requests { get; } = new();

    public int Count(string fragment) => Requests.Count(r => r.Contains(fragment, StringComparison.Ordinal));

    public static HttpResponseMessage Json(string json) =>
        new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Enqueue(request.RequestUri!.PathAndQuery);
        return answer(request);
    }
}
