namespace Optimizer.ViewModels;

/// <summary>사이드바 항목. 화면은 최초 선택 시 생성해 캐시한다.</summary>
public sealed record NavItem(string Key, string Title, Func<object> ViewFactory);
