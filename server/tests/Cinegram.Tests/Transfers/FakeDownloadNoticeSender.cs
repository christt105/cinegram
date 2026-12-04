using Cinegram.Transfers;

namespace Cinegram.Tests.Transfers;

internal sealed class FakeDownloadNoticeSender : IDownloadNoticeSender
{
    private int _nextId = 100;

    public List<string> Log { get; } = [];
    public bool FailEdits { get; set; }
    public bool FailAll { get; set; }

    public Task<int> SendAsync(string html)
    {
        if (FailAll) throw new InvalidOperationException("telegram down");
        var id = _nextId++;
        Log.Add($"send {id}: {html}");
        return Task.FromResult(id);
    }

    public Task EditAsync(int messageId, string html)
    {
        if (FailAll || FailEdits) throw new InvalidOperationException("message gone");
        Log.Add($"edit {messageId}: {html}");
        return Task.CompletedTask;
    }

    public Task DeleteAsync(int messageId)
    {
        if (FailAll) throw new InvalidOperationException("telegram down");
        Log.Add($"delete {messageId}");
        return Task.CompletedTask;
    }
}
