using Optimizer.Core.Diagnostics;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Tests;

public sealed class SelfTestTests
{
    [Fact]
    public async Task Run_WithEmptySelection_ReportsFailureWithoutTouchingSystem()
    {
        var report = await SelfTestRunner.RunAsync(Array.Empty<string>());

        Assert.Empty(report.Steps);
        Assert.False(report.Success, "대상이 없으면 성공으로 보지 않는다.");
        Assert.True(report.JournalClean);
        Assert.Contains("판정: FAIL", report.ToText());
    }

    [Fact]
    public void ToText_PassingStep_PrintsPassAndSummary()
    {
        var report = new SelfTestReport
        {
            StartedAt = new DateTime(2026, 12, 9, 22, 0, 0),
            Duration = TimeSpan.FromSeconds(1.2),
            IsElevated = false,
            JournalCountBefore = 0,
            JournalCountAfter = 0,
            Steps = new[]
            {
                new SelfTestStep
                {
                    Id = "reg.test",
                    Title = "테스트 항목",
                    Applied = true,
                    VerifyApplied = true,
                    Restored = true,
                    VerifyRestored = true
                }
            }
        };

        var text = report.ToText();

        Assert.True(report.Success);
        Assert.Contains("PASS", text);
        Assert.Contains("1 통과 / 0 실패", text);
        Assert.Contains("판정: PASS", text);
        Assert.Contains("저널 변화 없음", text);
    }

    [Fact]
    public void ToText_FailedRestore_ExplainsReason()
    {
        var report = new SelfTestReport
        {
            StartedAt = DateTime.Now,
            Duration = TimeSpan.FromSeconds(0.5),
            JournalCountBefore = 1,
            JournalCountAfter = 2,
            Steps = new[]
            {
                new SelfTestStep
                {
                    Id = "reg.test",
                    Title = "테스트 항목",
                    Applied = true,
                    VerifyApplied = true,
                    Restored = true,
                    VerifyRestored = false
                }
            }
        };

        var text = report.ToText();

        Assert.False(report.Success);
        Assert.Contains("FAIL", text);
        Assert.Contains("복원 후 원래 값과 다름", text);
        Assert.Contains("저널 불일치", text);
        Assert.Contains("판정: FAIL", text);
    }

    [Fact]
    public void ToText_AlreadyApplied_IsSkippedAndPasses()
    {
        var report = new SelfTestReport
        {
            StartedAt = DateTime.Now,
            Duration = TimeSpan.FromMilliseconds(10),
            JournalCountBefore = 2,
            JournalCountAfter = 2,
            Steps = new[]
            {
                new SelfTestStep
                {
                    Id = "reg.test",
                    Title = "이미 적용한 항목",
                    AlreadyApplied = true
                }
            }
        };

        var text = report.ToText();

        Assert.True(report.Success);
        Assert.Contains("PASS", text);
        Assert.Contains("이미 적용됨 (건너뜀)", text);
        Assert.Contains("판정: PASS", text);
    }

    [Fact]
    public void DefaultIds_AreUserScopeAndRebootFree()
    {
        var byId = TweakCatalog.CreateAll().ToDictionary(t => t.Id);

        Assert.NotEmpty(SelfTestRunner.DefaultIds);
        Assert.Equal(SelfTestRunner.DefaultIds.Count, SelfTestRunner.DefaultIds.Distinct().Count());

        foreach (var id in SelfTestRunner.DefaultIds)
        {
            Assert.True(byId.TryGetValue(id, out var tweak), $"카탈로그에 없는 ID: {id}");
            Assert.False(tweak!.RequiresAdmin, $"{id}는 관리자 권한이 필요해 자가 점검 대상이 될 수 없다.");
            Assert.False(tweak.RequiresReboot, $"{id}는 재부팅이 필요해 자가 점검 대상이 될 수 없다.");
        }
    }
}
