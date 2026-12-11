using System.IO;
using Optimizer.Core.Journal;
using Optimizer.ViewModels;

namespace Optimizer.App.Tests;

public sealed class DashboardViewModelTests
{
    [Fact]
    public void AppliedCount_CountsDistinctNonCheckTweaks()
    {
        StaRunner.Run(() =>
        {
            var directory = Path.Combine(
                Path.GetTempPath(), "optimizer-dashboard-" + Guid.NewGuid().ToString("N"));

            try
            {
                var journal = new JournalStore(directory);
                journal.Record(new JournalEntry
                {
                    TweakId = "reg.same",
                    Adapter = "registry",
                    Target = @"HKCU\Test\A",
                    OriginalValue = "1",
                    AppliedAt = DateTimeOffset.Now.AddMinutes(-10)
                });
                journal.Record(new JournalEntry
                {
                    TweakId = "reg.same",
                    Adapter = "registry",
                    Target = @"HKCU\Test\B",
                    OriginalValue = "1"
                });
                journal.Record(new JournalEntry
                {
                    TweakId = "check.one",
                    Adapter = "check",
                    Target = "check:one",
                    OriginalValue = "1"
                });

                using var viewModel = new DashboardViewModel(journal, initialize: false);

                Assert.Equal(1, viewModel.AppliedCount);
                Assert.True(viewModel.OptimizationPercent > 0);
                Assert.NotEqual("아직 없음", viewModel.LastOptimizedText);
            }
            finally
            {
                try
                {
                    Directory.Delete(directory, recursive: true);
                }
                catch
                {
                    // 무시
                }
            }
        });
    }
}
