namespace Optimizer.Core.Checks;

public enum CheckStatus
{
    /// <summary>정상.</summary>
    Pass,

    /// <summary>개선 권장.</summary>
    Warn,

    /// <summary>문제 있음.</summary>
    Fail,

    /// <summary>참고 정보.</summary>
    Info,

    /// <summary>이 PC에서 확인할 수 없음.</summary>
    Unavailable
}

public enum CheckCategory
{
    Os,
    Security,
    Storage,
    Performance,
    Graphics,
    Network
}

/// <summary>검사 결과 한 건.</summary>
public sealed record CheckResult(CheckStatus Status, string Evidence, string? Advice = null)
{
    public static CheckResult Pass(string evidence) => new(CheckStatus.Pass, evidence);

    public static CheckResult Warn(string evidence, string advice) => new(CheckStatus.Warn, evidence, advice);

    public static CheckResult Fail(string evidence, string advice) => new(CheckStatus.Fail, evidence, advice);

    public static CheckResult Info(string evidence) => new(CheckStatus.Info, evidence);

    public static CheckResult Unavailable(string evidence) => new(CheckStatus.Unavailable, evidence);
}

public sealed class SystemCheck
{
    private readonly Func<CancellationToken, Task<CheckResult>> _run;

    public SystemCheck(
        string id,
        string title,
        CheckCategory category,
        string description,
        Func<CancellationToken, Task<CheckResult>> run,
        CheckFix? fix = null)
    {
        Id = id;
        Title = title;
        Category = category;
        Description = description;
        _run = run;
        Fix = fix;
    }

    public string Id { get; }
    public string Title { get; }
    public CheckCategory Category { get; }
    public string Description { get; }

    /// <summary>검사 결과에서 바로 실행할 수 있는 수정 동작. 없으면 null.</summary>
    public CheckFix? Fix { get; }

    public bool HasFix => Fix is not null;

    public string CategoryLabel => CheckLabels.Category(Category);

    public Task<CheckResult> RunAsync(CancellationToken ct = default) => _run(ct);
}

public static class CheckLabels
{
    public static string Category(CheckCategory category) => category switch
    {
        CheckCategory.Os => "Windows · 업데이트",
        CheckCategory.Security => "보안",
        CheckCategory.Storage => "저장장치",
        CheckCategory.Performance => "성능",
        CheckCategory.Graphics => "그래픽",
        CheckCategory.Network => "네트워크",
        _ => category.ToString()
    };

    public static string Status(CheckStatus status) => status switch
    {
        CheckStatus.Pass => "정상",
        CheckStatus.Warn => "권장",
        CheckStatus.Fail => "문제",
        CheckStatus.Info => "참고",
        CheckStatus.Unavailable => "확인 불가",
        _ => status.ToString()
    };

    public static string StatusKey(CheckStatus status) => status switch
    {
        CheckStatus.Pass => "Pass",
        CheckStatus.Warn => "Warn",
        CheckStatus.Fail => "Fail",
        CheckStatus.Info => "Info",
        _ => "Unavailable"
    };
}
