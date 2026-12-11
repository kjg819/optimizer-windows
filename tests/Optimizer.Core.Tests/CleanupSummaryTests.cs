using Optimizer.Core.Cleanup;

namespace Optimizer.Core.Tests;

public sealed class CleanupSummaryTests
{
    [Fact]
    public void BuildSkipExplanation_NoSkips_ReturnsEmpty()
    {
        var text = CleanupSummary.BuildSkipExplanation(0, 0, 0, 0, 0);

        Assert.Equal(string.Empty, text);
    }

    [Fact]
    public void BuildSkipExplanation_GroupsReasonsAndActions()
    {
        var text = CleanupSummary.BuildSkipExplanation(
            skippedFiles: 55,
            skippedBytes: 58L * 1024 * 1024,
            inUseFiles: 33,
            deniedFiles: 22,
            errorCount: 2);

        Assert.Contains("파일 55개(약 58 MB)를 정리하지 못했습니다.", text);
        Assert.Contains("다른 프로그램이 사용 중 · 33개", text);
        Assert.Contains("권한이 없어 건너뜀 · 22개", text);
        Assert.Contains("해당 프로그램을 닫은 뒤", text);
        Assert.Contains("관리자 권한으로 다시 실행", text);
        Assert.DoesNotContain("Access to the path", text);
        Assert.DoesNotContain("C:\\", text);
    }

    [Fact]
    public void BuildSkipExplanation_ProtectedFiles_ExplainsTheyAreSafe()
    {
        var text = CleanupSummary.BuildSkipExplanation(3, 0, 0, 0, 0);

        Assert.Contains("Windows가 보호하는 파일 등 · 3개", text);
        Assert.Contains("그대로 두어도 PC 사용에 문제가 없습니다.", text);
    }

    [Fact]
    public void BuildSkipExplanation_ErrorWithoutSkips_ShowsGenericAdvice()
    {
        var text = CleanupSummary.BuildSkipExplanation(0, 0, 0, 0, 1);

        Assert.Contains("일부 항목을 정리하지 못했습니다.", text);
        Assert.Contains("다시 시작한 뒤 시도해 보세요.", text);
    }

    [Fact]
    public void BuildRecycleBinWarning_NotSelected_ReturnsEmpty()
    {
        var text = CleanupSummary.BuildRecycleBinWarning(false, 1024, 3);

        Assert.Equal(string.Empty, text);
    }

    [Fact]
    public void BuildRecycleBinWarning_IncludesSizeAndIrreversibleNote()
    {
        var text = CleanupSummary.BuildRecycleBinWarning(true, 1536L * 1024 * 1024, 1234);

        Assert.Contains("휴지통 비우기", text);
        Assert.Contains("1.5 GB", text);
        Assert.Contains("파일 1,234개", text);
        Assert.Contains("되돌릴 수 없습니다", text);
    }

    [Fact]
    public void BuildRecycleBinWarning_WithoutScanData_StillWarns()
    {
        var text = CleanupSummary.BuildRecycleBinWarning(true, 0, 0);

        Assert.Contains("휴지통 비우기", text);
        Assert.Contains("되돌릴 수 없습니다", text);
        Assert.DoesNotContain("(", text);
    }
}
