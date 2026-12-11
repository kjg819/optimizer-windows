using Optimizer.Core.Cleanup;
using Optimizer.Core.Tweaks;
using Optimizer.ViewModels;

namespace Optimizer.App.Tests;

public sealed class CleanupItemViewModelTests
{
    [Fact]
    public void SetCleanupResult_ReducesRemainingSize()
    {
        StaRunner.Run(() =>
        {
            var target = new CleanupTarget(
                "test.target",
                "테스트",
                "테스트",
                CleanupKind.DirectoryFiles,
                RiskLevel.Low,
                requiresAdmin: false,
                defaultEnabled: true,
                resolvePaths: () => Array.Empty<string>());

            var item = new CleanupItemViewModel(target);
            item.SetScanResult(bytes: 1000, files: 10);
            item.SetCleanupResult(new CleanupExecuteResult(
                target.Id,
                FreedBytes: 400,
                DeletedFiles: 4,
                SkippedFiles: 0,
                Errors: Array.Empty<string>()));

            Assert.Equal(600, item.Bytes);
            Assert.Equal(6, item.FileCount);
            Assert.Contains("600", item.SizeText);
        });
    }
}
