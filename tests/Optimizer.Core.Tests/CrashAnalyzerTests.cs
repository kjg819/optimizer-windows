using Optimizer.Core.Diagnostics;

namespace Optimizer.Core.Tests;

public sealed class CrashAnalyzerTests
{
    [Fact]
    public void Event41_WithBugcheck_ShowsCode()
    {
        var crash = CrashEventClassifier.Classify(41, "Microsoft-Windows-Kernel-Power", "message", new object?[] { 0x9Fu });

        Assert.NotNull(crash);
        Assert.Contains("0x0000009F", crash.Summary);
    }

    [Fact]
    public void Event41_WithoutBugcheck_ShowsUnexpectedShutdown()
    {
        var crash = CrashEventClassifier.Classify(41, "Microsoft-Windows-Kernel-Power", "message", new object?[] { 0 });

        Assert.NotNull(crash);
        Assert.Contains("예기치 않은 종료", crash.Summary);
    }

    [Fact]
    public void Event1001_ParsesBugcheckCodeFromMessage()
    {
        var crash = CrashEventClassifier.Classify(
            1001,
            "Microsoft-Windows-WER-SystemErrorReporting",
            "The computer has rebooted from a bugcheck.  The bugcheck was: 0x0000000a (0x...).");

        Assert.NotNull(crash);
        Assert.Contains("0x0000000a", crash.Summary);
    }

    [Fact]
    public void Whea_IsClassifiedAsHardwareError()
    {
        var crash = CrashEventClassifier.Classify(18, "Microsoft-Windows-WHEA-Logger", "A fatal hardware error has occurred.");

        Assert.NotNull(crash);
        Assert.Contains("하드웨어", crash.Summary);
    }

    [Fact]
    public void ApplicationError_IsClassifiedAsAppCrash()
    {
        var crash = CrashEventClassifier.Classify(1000, "Application Error", "Faulting application name: game.exe");

        Assert.NotNull(crash);
        Assert.Equal("앱 크래시", crash.Summary);
    }

    [Fact]
    public void NetRuntime_IsClassifiedAsDotNetException()
    {
        var crash = CrashEventClassifier.Classify(1026, ".NET Runtime", "Unhandled exception");

        Assert.NotNull(crash);
        Assert.Equal(".NET 예외", crash.Summary);
    }

    [Fact]
    public void UnknownEvent_IsIgnored()
    {
        var crash = CrashEventClassifier.Classify(9999, "Some Provider", "message");

        Assert.Null(crash);
    }

    [Fact]
    public async Task Analyze_DoesNotThrow()
    {
        var report = await new CrashAnalyzer().AnalyzeAsync(TimeSpan.FromDays(1), 5);

        Assert.NotNull(report);
        Assert.NotNull(report.Headline);
        Assert.NotNull(report.Detail);
    }
}
