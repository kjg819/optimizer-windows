using System.Diagnostics;
using Optimizer.Core.Infrastructure;

namespace Optimizer.Core.Tests;

public sealed class ProcessRunnerTests
{
    [Fact]
    public void RunPowerShell_DecodesKoreanOutput()
    {
        var result = ProcessRunner.RunPowerShell("Write-Output '한글 테스트 ABC'", 20_000);

        Assert.True(result.IsSuccess, result.Output);
        Assert.Contains("한글 테스트 ABC", result.Output);
    }

    [Fact]
    public void Run_EnforcesTimeout_InsteadOfWaitingForChild()
    {
        var stopwatch = Stopwatch.StartNew();
        var result = ProcessRunner.RunPowerShell("Start-Sleep -Seconds 8", 800);
        stopwatch.Stop();

        Assert.True(result.TimedOut, "자식 프로세스가 오래 걸리면 TimedOut으로 반환해야 한다.");
        Assert.False(result.IsSuccess);
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(5),
            $"timeout 800ms인데 {stopwatch.Elapsed.TotalSeconds:0.0}초 걸렸다.");
    }

    [Fact]
    public void Run_CapturesStandardError_AndExitCode()
    {
        var result = ProcessRunner.RunPowerShell(
            "Write-Error 'boom'; exit 3",
            20_000);

        Assert.Equal(3, result.ExitCode);
        Assert.False(result.IsSuccess);
        Assert.Contains("boom", result.Output);
    }
}
