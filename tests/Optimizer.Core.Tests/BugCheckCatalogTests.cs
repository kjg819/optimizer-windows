using Optimizer.Core.Diagnostics;

namespace Optimizer.Core.Tests;

public sealed class BugCheckCatalogTests
{
    [Theory]
    [InlineData("블루스크린 0x0000009F", "DRIVER_POWER_STATE_FAILURE")]
    [InlineData("블루스크린 0x00000116", "VIDEO_TDR_FAILURE")]
    [InlineData("The bugcheck was: 0x0000001e (0xffffffff, 0x0, 0x0, 0x0)", "KMODE_EXCEPTION_NOT_HANDLED")]
    [InlineData("0xC000021A", "STATUS_SYSTEM_PROCESS_TERMINATED")]
    public void DescribeFromText_ReturnsKnownCode(string text, string expectedName)
    {
        var description = BugCheckCatalog.DescribeFromText(text);

        Assert.NotNull(description);
        Assert.Contains(expectedName, description);
    }

    [Fact]
    public void DescribeFromText_UnknownCode_SaysUnknown()
    {
        var description = BugCheckCatalog.DescribeFromText("0xDEADBEEF");

        Assert.NotNull(description);
        Assert.Contains("알려진 코드", description);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("이벤트 로그에 코드가 없습니다")]
    public void DescribeFromText_NoCode_ReturnsNull(string? text)
    {
        Assert.Null(BugCheckCatalog.DescribeFromText(text));
    }

    [Fact]
    public void CrashEvent_ExposesExplanation()
    {
        var crash = new CrashEvent(DateTimeOffset.Now, "WER", "블루스크린 0x000000EF",
            "detail", 1001);

        Assert.True(crash.HasExplanation);
        Assert.Contains("CRITICAL_PROCESS_DIED", crash.Explanation);
    }

    [Fact]
    public void CrashEvent_WithoutCode_HasNoExplanation()
    {
        var crash = new CrashEvent(DateTimeOffset.Now, "Kernel-Power",
            "예기치 않은 종료 (전원 끊김/강제 종료)", "detail", 41);

        Assert.False(crash.HasExplanation);
        Assert.Null(crash.Explanation);
    }
}
