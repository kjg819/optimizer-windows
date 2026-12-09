namespace Optimizer.Core.Tweaks;

/// <summary>항목의 현재 상태.</summary>
public enum TweakState
{
    /// <summary>적용값과 현재 값이 일치.</summary>
    Applied,

    /// <summary>Windows 기본값 상태.</summary>
    NotApplied,

    /// <summary>읽기 실패 (권한/키 없음).</summary>
    Unknown,

    /// <summary>이 PC에 해당 기능이 없음.</summary>
    Unavailable
}

public enum RiskLevel
{
    Low,
    Medium,
    High
}

public enum TweakCategory
{
    Service,
    Registry,
    Privacy,
    Power,
    Network,
    Tasks
}

/// <summary>설정이 실제 동작에 반영되는 시점.</summary>
public enum TweakRestart
{
    None,
    Explorer,
    Logoff,
    Shutdown,
    Boot
}

public enum TweakOutcome
{
    Success,
    Failed,
    Skipped,
    RebootRequired
}

public static class TweakLabels
{
    public static string Category(TweakCategory category) => category switch
    {
        TweakCategory.Service => "서비스",
        TweakCategory.Registry => "레지스트리",
        TweakCategory.Privacy => "개인정보 · 편의",
        TweakCategory.Power => "전원 & CPU",
        TweakCategory.Network => "네트워크",
        TweakCategory.Tasks => "예약 작업",
        _ => category.ToString()
    };

    public static string Risk(RiskLevel risk) => risk switch
    {
        RiskLevel.Low => "낮음",
        RiskLevel.Medium => "보통",
        RiskLevel.High => "높음",
        _ => risk.ToString()
    };

    /// <summary>성능 최적화 화면에서 쓰는 안전 등급 이름.</summary>
    public static string Safety(RiskLevel risk) => risk switch
    {
        RiskLevel.Low => "권장",
        RiskLevel.Medium => "주의",
        RiskLevel.High => "위험",
        _ => risk.ToString()
    };

    /// <summary>안전 등급 설명 (칩 툴팁/범례).</summary>
    public static string SafetyHint(RiskLevel risk) => risk switch
    {
        RiskLevel.Low => "권장: 부작용이 거의 없는 성능 설정입니다. 안심하고 적용할 수 있습니다.",
        RiskLevel.Medium => "주의: 검색·인쇄·원격 데스크톱 등 일부 기능에 영향이 있을 수 있습니다.",
        RiskLevel.High => "위험: 시스템 동작에 크게 영향을 줍니다. 필요할 때만 적용하고, 문제가 생기면 복원하세요.",
        _ => string.Empty
    };

    public static string State(TweakState state) => state switch
    {
        TweakState.Applied => "적용됨",
        TweakState.NotApplied => "미적용",
        TweakState.Unknown => "확인 불가",
        TweakState.Unavailable => "지원 안 함",
        _ => state.ToString()
    };

    public static string Restart(TweakRestart restart) => restart switch
    {
        TweakRestart.Explorer => "탐색기 재시작 후 적용",
        TweakRestart.Logoff => "로그오프 후 적용",
        TweakRestart.Shutdown => "다음 종료 후 적용",
        TweakRestart.Boot => "재부팅 후 적용",
        _ => string.Empty
    };
}
