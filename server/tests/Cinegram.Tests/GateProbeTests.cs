using Xunit;

namespace Cinegram.Tests;

public class GateProbeTests
{
    [Fact]
    public void Probe_fails() => Assert.Fail("deliberate failure");
}
