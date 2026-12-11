using Optimizer.Core.Maintenance;

namespace Optimizer.Core.Tests;

public sealed class SystemFileRepairTests
{
    [Fact]
    public void ParseDism_Success_ReportsRestored()
    {
        var (success, summary) = SystemFileRepair.ParseDism(0,
            "배포 이미지 서비스 및 관리 도구\n복원 작업을 완료했습니다.\n작업을 완료했습니다.");

        Assert.True(success);
        Assert.Contains("구성 요소 저장소", summary);
    }

    [Fact]
    public void ParseDism_RebootRequired_IsSuccess()
    {
        var (success, summary) = SystemFileRepair.ParseDism(3010, string.Empty);

        Assert.True(success);
        Assert.Contains("재시작", summary);
    }

    [Fact]
    public void ParseDism_Error_IncludesErrorLine()
    {
        var (success, summary) = SystemFileRepair.ParseDism(1,
            "오류: 0x800f081f\n원본 파일을 찾을 수 없습니다.");

        Assert.False(success);
        Assert.Contains("0x800f081f", summary);
    }

    [Fact]
    public void ParseSfc_Clean_ReportsNoViolation()
    {
        var (success, summary) = SystemFileRepair.ParseSfc(0,
            "Windows 리소스 보호에서 무결성 위반을 찾지 못했습니다.");

        Assert.True(success);
        Assert.Contains("찾지 못했습니다", summary);
    }

    [Fact]
    public void ParseSfc_Clean_AlternateWording()
    {
        // Windows 11 26H2 실제 출력
        var (success, summary) = SystemFileRepair.ParseSfc(0,
            "Windows 리소스 보호에서 무결성 위반을 발견하지 못했습니다.");

        Assert.True(success);
        Assert.Contains("찾지 못했습니다", summary);
    }

    [Fact]
    public void ParseSfc_Repaired_ReportsRepair()
    {
        var (success, summary) = SystemFileRepair.ParseSfc(0,
            "Windows 리소스 보호에서 손상된 파일을 발견하고 복구했습니다.");

        Assert.True(success);
        Assert.Contains("복구했습니다", summary);
    }

    [Fact]
    public void ParseSfc_UnableToFix_IsFailure()
    {
        var (success, summary) = SystemFileRepair.ParseSfc(0,
            "Windows 리소스 보호에서 일부 손상된 파일을 복구하지 못했습니다.");

        Assert.False(success);
        Assert.Contains("복구하지 못했습니다", summary);
    }

    [Fact]
    public async Task RunSfc_WithoutAdmin_ReturnsFriendlyMessage()
    {
        if (Optimizer.Core.Infrastructure.AdminGuard.IsElevated)
        {
            return; // 관리자 환경에서는 건너뛴다.
        }

        var result = await SystemFileRepair.RunSfcAsync();

        Assert.False(result.Success);
        Assert.Contains("관리자 권한", result.Summary);
    }
}
