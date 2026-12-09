namespace Optimizer.Core.Tweaks;

/// <summary>적용/복원 결과.</summary>
public sealed record TweakResult(string TweakId, TweakOutcome Outcome, string Message)
{
    public bool IsSuccess => Outcome is TweakOutcome.Success or TweakOutcome.RebootRequired;

    public static TweakResult Success(string id, string message, bool rebootRequired = false) =>
        new(id, rebootRequired ? TweakOutcome.RebootRequired : TweakOutcome.Success, message);

    public static TweakResult Failed(string id, string message) => new(id, TweakOutcome.Failed, message);

    public static TweakResult Skipped(string id, string message) => new(id, TweakOutcome.Skipped, message);
}

/// <summary>적용 전 미리보기 한 줄.</summary>
public sealed record TweakChange(string Target, string CurrentText, string NewText);
