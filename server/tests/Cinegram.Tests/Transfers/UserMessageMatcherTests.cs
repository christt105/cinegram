using Xunit;
using Cinegram.Transfers;

namespace Cinegram.Tests.Transfers;

public class UserMessageMatcherTests
{
    [Fact]
    public void Match_PairsRowsByDocumentId()
    {
        var updates = UserMessageMatcher.Match(
            [new ChatDocument(10, 100), new ChatDocument(11, 200)],
            [new MissingUserMessage(1, 200), new MissingUserMessage(2, 100)]);

        Assert.Equal([new UserMessageUpdate(1, 11), new UserMessageUpdate(2, 10)], updates);
    }

    [Fact]
    public void Match_PrefersTheNewestMessageForADocumentHeldTwice()
    {
        var updates = UserMessageMatcher.Match(
            [new ChatDocument(30, 100), new ChatDocument(50, 100), new ChatDocument(40, 100)],
            [new MissingUserMessage(1, 100)]);

        Assert.Equal([new UserMessageUpdate(1, 50)], updates);
    }

    [Fact]
    public void Match_SkipsRowsWhoseDocumentWasNotScanned()
    {
        var updates = UserMessageMatcher.Match([new ChatDocument(10, 100)], [new MissingUserMessage(1, 999)]);

        Assert.Empty(updates);
    }

    [Fact]
    public void Match_GivesEveryRowSharingADocumentTheSameMessage()
    {
        var updates = UserMessageMatcher.Match(
            [new ChatDocument(10, 100)],
            [new MissingUserMessage(1, 100), new MissingUserMessage(2, 100)]);

        Assert.Equal(2, updates.Count);
        Assert.All(updates, u => Assert.Equal(10, u.UserMessageId));
    }
}
