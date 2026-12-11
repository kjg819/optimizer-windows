using Optimizer.Core.Diagnostics;

namespace Optimizer.Core.Tests;

public sealed class GatewaySelectionTests
{
    private static readonly GatewayCandidate[] Candidates =
    {
        new(12, "192.168.0.1"),
        new(27, "10.0.0.1")
    };

    [Fact]
    public void UsesGatewayOfDefaultRouteAdapter()
    {
        Assert.Equal("10.0.0.1", NetworkDropFinder.SelectGateway(Candidates, 27));
    }

    [Fact]
    public void UsesFirstCandidateWhenDefaultRouteUnknown()
    {
        Assert.Equal("192.168.0.1", NetworkDropFinder.SelectGateway(Candidates, 0));
    }

    [Fact]
    public void SkipsRouterWhenDefaultRouteHasNoGateway()
    {
        Assert.Equal(string.Empty, NetworkDropFinder.SelectGateway(Candidates, 99));
    }

    [Fact]
    public void ReturnsEmptyWhenNoCandidates()
    {
        Assert.Equal(string.Empty, NetworkDropFinder.SelectGateway(Array.Empty<GatewayCandidate>(), 5));
    }
}
