using Optimizer.Core.Cleanup;
using Xunit.Abstractions;

namespace Optimizer.Core.Tests;

/// <summary>
/// 실제 PC의 정리 대상 경로를 스캔만 한다(삭제 없음).
/// 기본적으로는 건너뛰며, OPTIMIZER_INTEGRATION=1 일 때만 실행한다.
/// </summary>
public sealed class CleanupScanIntegrationTests
{
    private readonly ITestOutputHelper _output;

    public CleanupScanIntegrationTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public async Task Scan_RealTargets_CompletesWithoutThrowing()
    {
        if (Environment.GetEnvironmentVariable("OPTIMIZER_INTEGRATION") != "1")
        {
            return;
        }

        var engine = new CleanupEngine();
        long total = 0;

        foreach (var target in CleanupCatalog.CreateAll())
        {
            var result = await engine.ScanAsync(target);
            total += result.TotalBytes;

            _output.WriteLine($"{target.Id,-18} {Bytes(result.TotalBytes),10} {result.FileCount,8:N0} files  errors={result.ErrorCount}");

            Assert.True(result.TotalBytes >= 0);
            Assert.True(result.FileCount >= 0);
            Assert.Equal(target.Id, result.TargetId);
        }

        _output.WriteLine($"TOTAL {Bytes(total)}");
    }

    private static string Bytes(long value)
    {
        double bytes = value;
        string[] units = { "B", "KB", "MB", "GB", "TB" };
        var unit = 0;

        while (bytes >= 1024 && unit < units.Length - 1)
        {
            bytes /= 1024;
            unit++;
        }

        return $"{bytes:0.0} {units[unit]}";
    }
}
