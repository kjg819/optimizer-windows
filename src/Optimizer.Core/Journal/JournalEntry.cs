namespace Optimizer.Core.Journal;

/// <summary>적용 전 원래 값을 기록하는 저널 항목.</summary>
public sealed class JournalEntry
{
    public string TweakId { get; set; } = string.Empty;

    /// <summary>registry | service | power</summary>
    public string Adapter { get; set; } = string.Empty;

    /// <summary>복원 대상 식별자 (레지스트리 전체 경로, 서비스 이름, GUID 등).</summary>
    public string Target { get; set; } = string.Empty;

    /// <summary>적용 전에 값이 존재했는지. false면 복원 시 값을 삭제한다.</summary>
    public bool ExistedBefore { get; set; }

    /// <summary>적용 전에 상위 키가 존재했는지. null이면 예전 기록이라 판단하지 않는다.</summary>
    public bool? KeyExistedBefore { get; set; }

    /// <summary>REG_DWORD | REG_SZ | INT | GUID 등.</summary>
    public string? ValueType { get; set; }

    public string? OriginalValue { get; set; }

    public string? AppliedValue { get; set; }

    public bool RebootRequired { get; set; }

    public DateTimeOffset AppliedAt { get; set; } = DateTimeOffset.Now;

    public string Result { get; set; } = "Success";

    public string Key => $"{TweakId}|{Target}";
}
