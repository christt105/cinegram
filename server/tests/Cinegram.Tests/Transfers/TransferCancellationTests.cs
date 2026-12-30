using Xunit;
using Cinegram.Transfers;

namespace Cinegram.Tests.Transfers;

public class TransferCancellationTests
{
    [Fact]
    public void Cancelling_a_running_transfer_cancels_only_its_token()
    {
        var cancellation = new TransferCancellation();
        using var download = cancellation.Start(TransferKind.Download, 7);
        using var upload = cancellation.Start(TransferKind.Upload, 7);

        Assert.True(cancellation.Cancel(TransferKind.Download, 7));

        Assert.True(download.Token.IsCancellationRequested);
        Assert.False(upload.Token.IsCancellationRequested);
    }

    [Fact]
    public void A_finished_transfer_can_no_longer_be_cancelled()
    {
        var cancellation = new TransferCancellation();
        var running = cancellation.Start(TransferKind.Upload, 3);
        Assert.True(cancellation.IsRunning(TransferKind.Upload, 3));

        running.Dispose();

        Assert.False(cancellation.IsRunning(TransferKind.Upload, 3));
        Assert.False(cancellation.Cancel(TransferKind.Upload, 3));
        Assert.False(cancellation.Cancel(TransferKind.Download, 99));
    }
}
