namespace Optimizer.Infrastructure;

/// <summary>
/// 브랜드 로고나 실행 파일 아이콘이 없는 정리 항목에 쓸 글리프.
/// Segoe MDL2 Assets 글꼴의 문자를 그대로 쓰므로 이미지 파일이 필요 없다.
/// </summary>
public static class CleanupGlyphs
{
    /// <summary>항목 ID에 맞는 글리프 문자. 매핑이 없으면 null(첫 글자 아바타).</summary>
    public static string? For(string targetId) => targetId switch
    {
        // 덤프·보고서
        "crash.dumps" => "\uEBE8",        // 벌레(크래시)
        "wer.reports" => "\uE8A5",        // 문서
        "minidump" or "dump.livekernel" => "\uE950", // 칩(메모리)

        // 성능·캐시
        "prefetch" => "\uEC4A",           // 속도계
        "thumbcache" => "\uE91B",         // 이미지
        "shader.d3d" => "\uE7F4",         // 모니터
        "inetcache" => "\uE774",          // 지구본
        "browser.other" => "\uE774",
        "cache.webview2" => "\uE774",
        "chat.cache" => "\uE8BD",         // 대화

        // 프로그램 캐시
        "cache.office.diag" => "\uE8A5",
        "cache.java" => "\uE943",         // 코드
        "cache.vscode" => "\uE943",
        "cache.vlc" => "\uE8D6",          // 미디어

        _ => null
    };
}
