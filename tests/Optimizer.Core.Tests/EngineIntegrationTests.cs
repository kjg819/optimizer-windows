using Optimizer.Core.Diagnostics;
using Optimizer.Core.Journal;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Tests;

/// <summary>
/// 실제 사용자 설정을 잠시 바꿨다가 되돌리는 왕복 테스트.
/// 기본적으로는 건너뛰며, OPTIMIZER_INTEGRATION=1 일 때만 실행한다.
/// </summary>
public sealed class EngineIntegrationTests
{
    private static readonly string[] AdminFreeIds =
    {
        "reg.vfx",
        "reg.menu.showdelay",
        "reg.taskbar.anim",
        "reg.transparency",
        "reg.startup.delay",
        "reg.gamedvr",
        "reg.keyboard.delay",
        "reg.preinstalled.apps"
    };

    [Fact]
    public async Task ApplyThenRestore_UserScopeTweaks_RestoresOriginalSettings()
    {
        if (Environment.GetEnvironmentVariable("OPTIMIZER_INTEGRATION") != "1")
        {
            return;
        }

        var journalDir = Path.Combine(Path.GetTempPath(), "optimizer-tests", Guid.NewGuid().ToString("N"));
        var journal = new JournalStore(journalDir);
        var context = new TweakContext(journal);

        var tweaks = TweakCatalog.CreateAll()
            .Where(t => AdminFreeIds.Contains(t.Id))
            .ToList();

        var before = new Dictionary<string, string>();
        foreach (var tweak in tweaks)
        {
            var preview = await tweak.PreviewAsync();
            before[tweak.Id] = string.Join(" | ", preview.Select(c => $"{c.Target}={c.CurrentText}"));
        }

        var applied = new List<ITweak>();

        try
        {
            foreach (var tweak in tweaks)
            {
                var result = await tweak.ApplyAsync(context);
                Assert.True(result.IsSuccess, $"{tweak.Id}: {result.Message}");
                applied.Add(tweak);
            }

            foreach (var tweak in tweaks)
            {
                Assert.Equal(TweakState.Applied, await tweak.CheckAsync());
            }

            Assert.True(journal.Count > 0, "저널에 원래 값이 기록되어야 한다.");
        }
        finally
        {
            foreach (var tweak in applied)
            {
                await tweak.RevertAsync(context);
            }
        }

        foreach (var tweak in tweaks)
        {
            var preview = await tweak.PreviewAsync();
            var after = string.Join(" | ", preview.Select(c => $"{c.Target}={c.CurrentText}"));
            Assert.Equal(before[tweak.Id], after);
        }

        Assert.Empty(new JournalStore(journalDir).Entries);

        try
        {
            Directory.Delete(journalDir, recursive: true);
        }
        catch
        {
            // 무시
        }
    }

    [Fact]
    public async Task SelfTest_SafeUserScopeTweaks_PassAndLeaveJournalUnchanged()
    {
        if (Environment.GetEnvironmentVariable("OPTIMIZER_INTEGRATION") != "1")
        {
            return;
        }

        var report = await SelfTestRunner.RunAsync();

        Assert.True(report.Success, report.ToText());
        Assert.Equal(report.Steps.Count, report.PassedCount);
        Assert.True(report.JournalClean, "자가 점검 후 저널이 변하면 안 된다.");
    }
}
