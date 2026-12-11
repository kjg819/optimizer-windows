namespace Optimizer.Infrastructure;

/// <summary>외부 링크를 열기 전에 신뢰할 수 있는 주소인지 확인한다.</summary>
public static class UrlGuard
{
    /// <summary>업데이트 릴리스 링크는 GitHub HTTPS 주소만 허용한다.</summary>
    public static bool IsTrustedReleaseUrl(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
        uri.Scheme == Uri.UriSchemeHttps &&
        (uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase) ||
         uri.Host.Equals("www.github.com", StringComparison.OrdinalIgnoreCase));
}
