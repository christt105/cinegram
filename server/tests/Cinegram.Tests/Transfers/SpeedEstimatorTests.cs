using Xunit;
using Cinegram.Transfers;

namespace Cinegram.Tests.Transfers;

public class SpeedEstimatorTests
{
    [Fact]
    public void BytesPerSecond_IsZeroUntilTwoSamplesAreASecondApart()
    {
        var speed = new SpeedEstimator();

        Assert.Equal(0, speed.BytesPerSecond());
        speed.Add(0, 0);
        speed.Add(600, 6_000);
        Assert.Equal(0, speed.BytesPerSecond());
    }

    [Fact]
    public void BytesPerSecond_FollowsTheRecentWindowNotTheAverageSinceStart()
    {
        var speed = new SpeedEstimator(windowMs: 5_000);
        for (var s = 0; s <= 10; s++) speed.Add(s * 1_000, s * 1_000L);
        for (var s = 11; s <= 20; s++) speed.Add(s * 1_000, 10_000 + (s - 10) * 10_000L);

        Assert.Equal(10_000, speed.BytesPerSecond());
    }

    [Fact]
    public void Add_StartsOverWhenTheTotalGoesDown()
    {
        var speed = new SpeedEstimator();
        speed.Add(0, 0);
        speed.Add(2_000, 20_000);
        speed.Add(3_000, 5_000);

        Assert.Equal(0, speed.BytesPerSecond());
        speed.Add(4_000, 15_000);
        Assert.Equal(10_000, speed.BytesPerSecond());
    }

    [Theory]
    [InlineData(1_000L, 100L, 10)]
    [InlineData(0L, 100L, null)]
    [InlineData(1_000L, 0L, null)]
    public void EtaSeconds_DividesWhatIsLeftBySpeed(long remaining, long speed, int? expected) =>
        Assert.Equal(expected, SpeedEstimator.EtaSeconds(remaining, speed));
}
