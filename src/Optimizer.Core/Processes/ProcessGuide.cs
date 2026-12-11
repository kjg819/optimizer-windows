namespace Optimizer.Core.Processes;

public enum ProcessCategory
{
    Updater,
    Browser,
    GameLauncher,
    Messenger,
    SyncBackup,
    Security,
    Peripheral,
    Media,
    Development,
    Other
}

public enum KillAdvice
{
    Recommended,
    Caution,
    Avoid
}

public sealed record ProcessAdvice(ProcessCategory Category, KillAdvice Advice, string Reason)
{
    public string CategoryLabel => Category switch
    {
        ProcessCategory.Updater => "업데이터",
        ProcessCategory.Browser => "브라우저",
        ProcessCategory.GameLauncher => "게임 런처",
        ProcessCategory.Messenger => "메신저·음성",
        ProcessCategory.SyncBackup => "동기화·백업",
        ProcessCategory.Security => "보안·VPN",
        ProcessCategory.Peripheral => "주변기기 유틸",
        ProcessCategory.Media => "미디어",
        ProcessCategory.Development => "개발 도구",
        _ => "기타 앱"
    };

    public string AdviceLabel => Advice switch
    {
        KillAdvice.Recommended => "종료 권장",
        KillAdvice.Caution => "주의",
        _ => "비권장"
    };
}

/// <summary>
/// 이름·경로로 앱 종류와 참고 등급을 추정한다. 공식 안전 목록이 아니라 사용자가 판단할 수 있게 돕는 참고 정보다.
/// 시스템·서비스·보안·안티치트는 애초에 목록에 들어오지 않는다.
/// </summary>
public static class ProcessGuide
{
    private static readonly string[] Updater =
    {
        "update", "updater", "upgrade", "crashpad", "crashreport", "crashhandler",
        "reporter", "bugreport", "telemetry"
    };

    private static readonly string[] Browser =
    {
        "chrome", "msedge", "firefox", "whale", "brave", "opera", "vivaldi", "safari"
    };

    private static readonly string[] GameLauncher =
    {
        "steam", "epicgames", "epicwebhelper", "battle.net", "blizzard", "riotclient",
        "riotclientservices", "galaxyclient", "origin", "eaapp", "ubisoftconnect",
        "goggalaxy", "rockstar", "launcher"
    };

    private static readonly string[] Messenger =
    {
        "discord", "teams", "zoom", "slack", "kakao", "telegram", "line", "skype",
        "whatsapp", "signal", "wechat", "nhn"
    };

    private static readonly string[] SyncBackup =
    {
        "onedrive", "dropbox", "googledrive", "google drive", "icloud", "mega",
        "sugarsync", "backblaze", "pcloud", "sync"
    };

    private static readonly string[] Security =
    {
        "vpn", "nord", "expressvpn", "surfshark", "openvpn", "wireguard", "tailscale",
        "zerotier", "protonvpn", "avast", "avg", "norton", "bitdefender", "kaspersky",
        "malwarebytes", "eset", "nod32", "mcafee", "sophos", "crowdstrike",
        "sentinel", "carbonblack", "cylance", "trendmicro", "ahnlab", "v3"
    };

    private static readonly string[] Peripheral =
    {
        "razer", "synapse", "logitech", "ghub", "corsair", "icue", "nzxt", "cam",
        "armoury", "aura", "dragoncenter", "msicenter", "steelseries", "hyperx",
        "elgato", "wacom", "huion", "asus", "evga"
    };

    private static readonly string[] Media =
    {
        "spotify", "itunes", "vlc", "potplayer", "foobar", "obs", "audacity",
        "obs64", "obs32"
    };

    private static readonly string[] Development =
    {
        "devenv", "code", "rider", "idea", "pycharm", "webstorm", "docker",
        "node", "dotnet", "java", "git"
    };

    public static ProcessAdvice Classify(string? name, string? path = null)
    {
        var key = BackgroundProcessService.NormalizeName(name ?? string.Empty);

        if (Matches(key, Updater))
        {
            return new ProcessAdvice(ProcessCategory.Updater, KillAdvice.Recommended,
                "업데이트·오류 보고 도우미입니다. 게임 중에는 필요 없지만, 업데이트가 진행 중이면 끝난 뒤 종료하세요.");
        }

        if (Matches(key, SyncBackup))
        {
            return new ProcessAdvice(ProcessCategory.SyncBackup, KillAdvice.Avoid,
                "동기화·백업 중이면 파일이 중간에 멈추거나 충돌할 수 있습니다. 동기화가 끝난 뒤 종료하세요.");
        }

        if (Matches(key, Security))
        {
            return new ProcessAdvice(ProcessCategory.Security, KillAdvice.Avoid,
                "보안·VPN 프로그램입니다. 끄면 보호가 약해지거나 연결이 끊깁니다.");
        }

        if (Matches(key, Peripheral))
        {
            return new ProcessAdvice(ProcessCategory.Peripheral, KillAdvice.Avoid,
                "키보드·마우스·RGB·팬 설정을 관리합니다. 끄면 설정이 초기화되거나 장치가 멈출 수 있습니다.");
        }

        if (Matches(key, Messenger))
        {
            return new ProcessAdvice(ProcessCategory.Messenger, KillAdvice.Caution,
                "통화·음성 채팅 중이면 끊깁니다. 통화 중이 아닐 때만 일시중지하세요.");
        }

        if (Matches(key, GameLauncher))
        {
            return new ProcessAdvice(ProcessCategory.GameLauncher, KillAdvice.Caution,
                "게임 실행·업데이트·클라우드 저장에 쓰일 수 있습니다. 게임이 이미 실행 중이면 종료하지 마세요.");
        }

        if (Matches(key, Browser))
        {
            return new ProcessAdvice(ProcessCategory.Browser, KillAdvice.Caution,
                "탭과 로그인 세션이 끊깁니다. 탭은 복구되지만 작성 중인 내용은 저장하세요.");
        }

        if (Matches(key, Media))
        {
            return new ProcessAdvice(ProcessCategory.Media, KillAdvice.Caution,
                "재생·녹화 중이면 결과가 사라질 수 있습니다. 녹화 중이 아닐 때만 종료하세요.");
        }

        if (Matches(key, Development))
        {
            return new ProcessAdvice(ProcessCategory.Development, KillAdvice.Caution,
                "빌드·디버깅·컨테이너 작업이 중단될 수 있습니다. 작업이 끝난 뒤 종료하세요.");
        }

        return new ProcessAdvice(ProcessCategory.Other, KillAdvice.Caution,
            "게임과 무관한 사용자 앱입니다. 저장하지 않은 작업이 없는지 확인하세요.");
    }

    private static bool Matches(string name, IReadOnlyList<string> keywords) =>
        keywords.Any(keyword => name.Contains(keyword, StringComparison.OrdinalIgnoreCase));
}
