using Optimizer.Core.Diagnostics;

namespace Optimizer.Core.Tests;

public sealed class NetworkDropAnalyzerTests
{
    private static DropRound Round(bool router, bool korea, bool cloudflare) =>
        new(DateTimeOffset.Parse("2026-12-11T21:14:07+09:00"), router, korea, cloudflare);

    [Fact]
    public void AllOk_ReportsNoDrop()
    {
        var verdict = NetworkDropAnalyzer.Analyze(new[] { Round(true, true, true) }, true);

        Assert.StartsWith("끊김 없음", verdict.Title);
    }

    [Fact]
    public void EverythingDown_BlamesLocalSegment()
    {
        var at = DateTimeOffset.Parse("2026-12-11T21:14:07+09:00");
        var verdict = NetworkDropAnalyzer.Analyze(
            new[] { Round(true, true, true), new DropRound(at, false, false, false) }, true);

        Assert.Contains("PC·공유기", verdict.Title);
        Assert.Contains(at.LocalDateTime.ToString("HH:mm:ss"), verdict.Detail);
    }

    [Fact]
    public void RouterUp_ExternalBothDown_BlamesProvider()
    {
        var verdict = NetworkDropAnalyzer.Analyze(
            new[] { Round(true, true, true), Round(true, false, false) }, true);

        Assert.Contains("통신사", verdict.Title);
    }

    [Fact]
    public void RouterOnlyDown_ExplainsIcmpBlock()
    {
        var verdict = NetworkDropAnalyzer.Analyze(
            new[] { Round(false, true, true) }, true);

        Assert.Contains("공유기 응답 없음", verdict.Title);
    }

    [Fact]
    public void KoreaOnlyDown_BlamesTarget()
    {
        var verdict = NetworkDropAnalyzer.Analyze(
            new[] { Round(true, false, true) }, true);

        Assert.Contains("특정 서버", verdict.Title);
        Assert.Contains("국내", verdict.Detail);
    }

    [Fact]
    public void CloudflareOnlyDown_BlamesTarget()
    {
        var verdict = NetworkDropAnalyzer.Analyze(
            new[] { Round(true, true, false) }, true);

        Assert.Contains("특정 서버", verdict.Title);
        Assert.Contains("Cloudflare", verdict.Detail);
    }

    [Fact]
    public void WithoutRouter_BothExternalDown_DoesNotClaimRouter()
    {
        var verdict = NetworkDropAnalyzer.Analyze(
            new[] { Round(true, false, false) }, hasRouter: false);

        Assert.DoesNotContain("공유기와", verdict.Detail);
        Assert.Contains("통신사", verdict.Title);
    }

    [Fact]
    public void Empty_ReportsNoData()
    {
        var verdict = NetworkDropAnalyzer.Analyze(Array.Empty<DropRound>(), true);

        Assert.Contains("측정값 없음", verdict.Title);
    }
}
