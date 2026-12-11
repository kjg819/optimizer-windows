using Optimizer.Core.Checks;
using Optimizer.Core.Journal;

namespace Optimizer.Core.Tests;

public sealed class CheckFixTests
{
    [Fact]
    public void Trim_ParsesNtfsLine_IgnoringReFs()
    {
        const string output = "NTFS DisableDeleteNotify = 0   (TRIM works)\r\nReFS DisableDeleteNotify = 1";

        Assert.True(CheckSignals.TrimEnabled(output));
    }

    [Fact]
    public void Trim_DetectsDisabled()
    {
        const string output = "NTFS DisableDeleteNotify = 1   (TRIM disabled)\r\nReFS DisableDeleteNotify = 1";

        Assert.False(CheckSignals.TrimEnabled(output));
    }

    [Fact]
    public void Trim_ReturnsNull_WhenOutputIsUnknown()
    {
        Assert.Null(CheckSignals.TrimEnabled(string.Empty));
        Assert.Null(CheckSignals.TrimEnabled("fsutil: 액세스가 거부되었습니다."));
    }

    [Theory]
    [InlineData(26, false)]  // FKF_AVAILABLE | FKF_CONFIRMHOTKEY | FKF_HOTKEYSOUND
    [InlineData(27, true)]   // + FKF_FILTERKEYSON
    [InlineData(59, true)]   // + FKF_INDICATOR
    [InlineData(0, false)]
    public void FilterKeys_UsesFilterKeysOnBit(int flags, bool expected)
    {
        Assert.Equal(expected, CheckSignals.FilterKeysEnabled(flags));
    }

    [Fact]
    public void MemoryChannel_SingleModuleIsSingleChannel()
    {
        Assert.True(CheckSignals.IsSingleChannel(1));
        Assert.False(CheckSignals.IsSingleChannel(2));
        Assert.False(CheckSignals.IsSingleChannel(4));
    }

    [Fact]
    public void MemoryChannel_Summary_IncludesSlots()
    {
        Assert.Equal("2개 장착 / 4슬롯", CheckSignals.MemoryChannelSummary(2, 4));
        Assert.Equal("2개 장착", CheckSignals.MemoryChannelSummary(2, 0));
    }

    [Fact]
    public void Catalog_FixesHaveLabelAndDescription()
    {
        var withFix = SystemCheckCatalog.CreateAll().Where(c => c.HasFix).ToList();

        Assert.NotEmpty(withFix);
        Assert.All(withFix, check =>
        {
            Assert.False(string.IsNullOrWhiteSpace(check.Fix!.Label));
            Assert.False(string.IsNullOrWhiteSpace(check.Fix.Description));
            Assert.True(check.Fix.Reversible, $"{check.Id}: 되돌리기를 지원해야 합니다.");
        });
    }

    [Fact]
    public void Catalog_TrimAndMaintenance_AreReversibleFixChecks()
    {
        var checks = SystemCheckCatalog.CreateAll().ToDictionary(c => c.Id);

        Assert.True(checks["storage.trim"].HasFix);
        Assert.True(checks["storage.trim"].Fix!.RequiresAdmin);
        Assert.True(checks["os.maintenance"].HasFix);
        Assert.False(checks["perf.filterkeys"].Fix!.RequiresAdmin);
    }

    [Fact]
    public void Prompt_IncludesFixDetailsAndCurrentState()
    {
        var check = SystemCheckCatalog.CreateAll().First(c => c.Id == "storage.trim");
        var prompt = CheckFixPrompt.For(check, "권장", "TRIM 꺼짐", "TRIM을 켜세요.");

        Assert.Contains(check.Fix!.Label, prompt.Detail);
        Assert.Contains("TRIM 꺼짐", prompt.Detail);
        Assert.Contains("TRIM을 켜세요.", prompt.Detail);
        Assert.Contains("되돌리기", prompt.Detail);
        Assert.False(prompt.Danger);
        Assert.Equal("고치기", prompt.YesText);
        Assert.Equal("취소", prompt.NoText);
    }

    [Fact]
    public void Prompt_IsDangerous_WhenFixCannotBeReverted()
    {
        var check = new SystemCheck(
            "test.irreversible",
            "테스트",
            CheckCategory.Os,
            "설명",
            _ => Task.FromResult(CheckResult.Pass("ok")),
            new CheckFix("실행", "되돌릴 수 없는 동작", (_, _) => Task.FromResult(CheckFixResult.Ok("ok"))));

        var prompt = CheckFixPrompt.For(check, "문제", null, null);

        Assert.True(prompt.Danger);
        Assert.Contains("되돌릴 수 없습니다", prompt.Detail);
        Assert.DoesNotContain("현재 상태", prompt.Detail);
    }

    [Fact]
    public void Context_RecordsFirstValueOnly_AndForgets()
    {
        var directory = Path.Combine(Path.GetTempPath(), "optimizer-checkfix-" + Guid.NewGuid().ToString("N"));
        var journal = new JournalStore(directory);

        try
        {
            var context = new CheckFixContext("storage.trim", journal);

            context.Record("fsutil:DisableDeleteNotify", "1", "0");
            context.Record("fsutil:DisableDeleteNotify", "1", "0");

            var entry = context.Find("fsutil:DisableDeleteNotify");

            Assert.NotNull(entry);
            Assert.Equal("1", entry!.OriginalValue);
            Assert.Equal("0", entry.AppliedValue);
            Assert.Equal("check", entry.Adapter);
            Assert.Single(context.FindAll());

            context.Forget("fsutil:DisableDeleteNotify");

            Assert.Null(context.Find("fsutil:DisableDeleteNotify"));
            Assert.Empty(context.FindAll());
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Fact]
    public void Context_WithoutJournal_DoesNotThrow()
    {
        var context = new CheckFixContext("os.maintenance", null);

        context.Record("any", "1", "0");
        context.Forget("any");

        Assert.Null(context.Find("any"));
        Assert.Empty(context.FindAll());
        Assert.False(context.HasJournal);
    }

    [Fact]
    public async Task Fix_RunWithoutRevert_ReportsNotReversible()
    {
        var fix = new CheckFix("테스트", "설명", (_, _) => Task.FromResult(CheckFixResult.Ok("ok")));
        var context = new CheckFixContext("test", null);

        var apply = await fix.ApplyAsync(context);
        var revert = await fix.RevertAsync(context);

        Assert.True(apply.Success);
        Assert.False(fix.Reversible);
        Assert.False(revert.Success);
    }
}
