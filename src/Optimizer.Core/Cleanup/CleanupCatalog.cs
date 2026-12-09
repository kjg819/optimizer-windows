using Microsoft.Win32;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Cleanup;

/// <summary>v1 정리 대상 카탈로그 (32개).</summary>
public static class CleanupCatalog
{
    private static string LocalAppData => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    private static string RoamingAppData => Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
    private static string WindowsDir => Environment.GetFolderPath(Environment.SpecialFolder.Windows);

    public static IReadOnlyList<CleanupTarget> CreateAll() => new[]
    {
        new CleanupTarget("temp.user", "사용자 임시 파일",
            "%TEMP% 폴더의 임시 파일을 삭제합니다. 사용 중인 파일은 건너뜁니다.",
            CleanupKind.DirectoryFiles, RiskLevel.Low, requiresAdmin: false, defaultEnabled: true,
            () => Paths(Path.GetTempPath())),

        new CleanupTarget("temp.windows", "Windows 임시 파일",
            "C:\\Windows\\Temp 의 임시 파일을 삭제합니다.",
            CleanupKind.DirectoryFiles, RiskLevel.Low, requiresAdmin: true, defaultEnabled: true,
            () => Paths(Path.Combine(WindowsDir, "Temp"))),

        new CleanupTarget("crash.dumps", "크래시 덤프",
            "프로그램 오류로 남은 덤프 파일을 삭제합니다.",
            CleanupKind.DirectoryFiles, RiskLevel.Low, requiresAdmin: false, defaultEnabled: true,
            () => Paths(Path.Combine(LocalAppData, "CrashDumps"))),

        new CleanupTarget("wer.reports", "오류 보고서",
            "Windows 오류 보고서 보관함을 정리합니다.",
            CleanupKind.DirectoryFiles, RiskLevel.Low, requiresAdmin: false, defaultEnabled: true,
            () => Paths(
                Path.Combine(LocalAppData, @"Microsoft\Windows\WER\ReportArchive"),
                Path.Combine(LocalAppData, @"Microsoft\Windows\WER\ReportQueue"))),

        new CleanupTarget("logs.cbs", "Windows 구성 요소 로그",
            "CBS 로그를 삭제합니다. 문제 진단 기록이 사라집니다.",
            CleanupKind.DirectoryFiles, RiskLevel.Low, requiresAdmin: true, defaultEnabled: false,
            () => Paths(Path.Combine(WindowsDir, @"Logs\CBS"))),

        new CleanupTarget("minidump", "미니 덤프",
            "블루스크린 미니 덤프를 삭제합니다. 크래시 원인 분석이 불가능해집니다.",
            CleanupKind.DirectoryFiles, RiskLevel.Low, requiresAdmin: true, defaultEnabled: false,
            () => Paths(Path.Combine(WindowsDir, "Minidump"))),

        new CleanupTarget("dump.livekernel", "커널 라이브 덤프",
            "드라이버·하드웨어 오류 시 Windows가 남긴 라이브 커널 보고서를 삭제합니다.",
            CleanupKind.DirectoryFiles, RiskLevel.Low, requiresAdmin: true, defaultEnabled: true,
            () => Paths(Path.Combine(WindowsDir, "LiveKernelReports")),
            effectNote: "오류 원인 분석 자료가 사라짐"),

        new CleanupTarget("wu.download", "Windows 업데이트 캐시",
            "이미 설치된 업데이트의 다운로드 잔여물을 삭제합니다.",
            CleanupKind.DirectoryFiles, RiskLevel.Medium, requiresAdmin: true, defaultEnabled: true,
            () => Paths(Path.Combine(WindowsDir, @"SoftwareDistribution\Download")),
            effectNote: "업데이트 이력 표시가 느려질 수 있음"),

        new CleanupTarget("prefetch", "프리패치",
            "부팅·프로그램 실행 가속용 프리패치 파일을 삭제합니다.",
            CleanupKind.DirectoryFiles, RiskLevel.Medium, requiresAdmin: true, defaultEnabled: false,
            () => Paths(Path.Combine(WindowsDir, "Prefetch")),
            effectNote: "첫 실행이 일시적으로 느려짐"),

        new CleanupTarget("thumbcache", "썸네일 캐시",
            "탐색기 썸네일 DB를 삭제합니다. 썸네일이 다시 생성됩니다.",
            CleanupKind.DirectoryFiles, RiskLevel.Medium, requiresAdmin: false, defaultEnabled: false,
            () => Paths(Path.Combine(LocalAppData, @"Microsoft\Windows\Explorer")),
            pattern: "thumbcache_*.db", recursive: false,
            effectNote: "탐색기 재시작 필요"),

        new CleanupTarget("inetcache", "인터넷 임시 파일",
            "Windows/Edge 레거시 인터넷 캐시를 정리합니다.",
            CleanupKind.DirectoryFiles, RiskLevel.Low, requiresAdmin: false, defaultEnabled: true,
            () => Paths(Path.Combine(LocalAppData, @"Microsoft\Windows\INetCache"))),

        new CleanupTarget("chrome.cache", "Chrome 캐시",
            "Chrome 프로필의 캐시·코드 캐시·GPU 캐시를 삭제합니다.",
            CleanupKind.DirectoryFiles, RiskLevel.Low, requiresAdmin: false, defaultEnabled: true,
            () => ProfileCaches(Path.Combine(LocalAppData, @"Google\Chrome\User Data"),
                "Cache", "Code Cache", "GPUCache", "Service Worker\\CacheStorage")),

        new CleanupTarget("edge.cache", "Edge 캐시",
            "Edge 프로필의 캐시·코드 캐시·GPU 캐시를 삭제합니다.",
            CleanupKind.DirectoryFiles, RiskLevel.Low, requiresAdmin: false, defaultEnabled: true,
            () => ProfileCaches(Path.Combine(LocalAppData, @"Microsoft\Edge\User Data"),
                "Cache", "Code Cache", "GPUCache")),

        new CleanupTarget("firefox.cache", "Firefox 캐시",
            "Firefox 프로필의 cache2 폴더를 삭제합니다.",
            CleanupKind.DirectoryFiles, RiskLevel.Low, requiresAdmin: false, defaultEnabled: true,
            () => ProfileCaches(Path.Combine(LocalAppData, @"Mozilla\Firefox\Profiles"), "cache2")),

        new CleanupTarget("shader.d3d", "DirectX 셰이더 캐시",
            "DirectX 셰이더 캐시를 삭제합니다. 게임 첫 실행 시 재컴파일됩니다.",
            CleanupKind.DirectoryFiles, RiskLevel.Low, requiresAdmin: false, defaultEnabled: true,
            () => Paths(Path.Combine(LocalAppData, "D3DSCache"))),

        new CleanupTarget("shader.nvidia", "NVIDIA 셰이더 캐시",
            "NVIDIA DX/GLCache 를 삭제합니다.",
            CleanupKind.DirectoryFiles, RiskLevel.Low, requiresAdmin: false, defaultEnabled: true,
            () => Paths(
                Path.Combine(LocalAppData, @"NVIDIA\DXCache"),
                Path.Combine(LocalAppData, @"NVIDIA\GLCache"))),

        new CleanupTarget("shader.amd", "AMD 셰이더 캐시",
            "AMD DxCache 를 삭제합니다.",
            CleanupKind.DirectoryFiles, RiskLevel.Low, requiresAdmin: false, defaultEnabled: true,
            () => Paths(
                Path.Combine(LocalAppData, @"AMD\DxCache"),
                Path.Combine(LocalAppData, @"AMD\DxcCache"))),

        new CleanupTarget("discord.cache", "Discord 캐시",
            "Discord 캐시·코드 캐시를 삭제합니다.",
            CleanupKind.DirectoryFiles, RiskLevel.Low, requiresAdmin: false, defaultEnabled: true,
            () => Paths(
                Path.Combine(RoamingAppData, @"discord\Cache"),
                Path.Combine(RoamingAppData, @"discord\Code Cache"),
                Path.Combine(RoamingAppData, @"discord\GPUCache"))),

        new CleanupTarget("steam.appcache", "Steam 캐시",
            "Steam 앱 캐시·HTML 캐시를 삭제합니다. 로그인 정보는 유지됩니다.",
            CleanupKind.DirectoryFiles, RiskLevel.Low, requiresAdmin: false, defaultEnabled: true,
            SteamCachePaths),

        new CleanupTarget("browser.other", "기타 브라우저 캐시",
            "Whale·Brave·Opera·Vivaldi 캐시를 삭제합니다.",
            CleanupKind.DirectoryFiles, RiskLevel.Low, requiresAdmin: false, defaultEnabled: true,
            BrowserCaches),

        new CleanupTarget("chat.cache", "메신저 캐시",
            "Teams·Slack·Zoom 캐시를 삭제합니다. 앱을 종료한 뒤 실행하는 것이 좋습니다.",
            CleanupKind.DirectoryFiles, RiskLevel.Low, requiresAdmin: false, defaultEnabled: true,
            ChatCaches, effectNote: "앱 종료 권장"),

        new CleanupTarget("cache.webview2", "WebView2 앱 캐시",
            "앱 안의 웹 화면(WebView2) 캐시를 삭제합니다. 실행 중인 앱의 캐시는 건너뜁니다.",
            CleanupKind.DirectoryFiles, RiskLevel.Low, requiresAdmin: false, defaultEnabled: true,
            WebView2Caches, effectNote: "앱을 닫으면 더 정리됨"),

        new CleanupTarget("cache.npm", "npm 캐시",
            "Node.js 패키지 관리자(npm)가 내려받아 둔 캐시를 삭제합니다. 다음 설치 때 다시 받습니다.",
            CleanupKind.DirectoryFiles, RiskLevel.Low, requiresAdmin: false, defaultEnabled: false,
            () => Paths(Path.Combine(LocalAppData, "npm-cache"))),

        new CleanupTarget("cache.pip", "pip 캐시",
            "Python 패키지 관리자(pip)의 휠 캐시를 삭제합니다. 다음 설치 때 다시 받습니다.",
            CleanupKind.DirectoryFiles, RiskLevel.Low, requiresAdmin: false, defaultEnabled: false,
            () => Paths(Path.Combine(LocalAppData, @"pip\Cache"))),

        new CleanupTarget("cache.nvidia", "NVIDIA 설치 캐시",
            "NVIDIA가 내려받아 둔 드라이버 설치 파일을 삭제합니다. 다음 업데이트 때 다시 받습니다.",
            CleanupKind.DirectoryFiles, RiskLevel.Low, requiresAdmin: true, defaultEnabled: false,
            NvidiaDownloaderCaches, effectNote: "다음 업데이트 때 재다운로드"),

        new CleanupTarget("cache.roblox", "Roblox 설치·로그 캐시",
            "Roblox가 내려받은 설치 파일과 로그, 이전 버전 패치 백업을 삭제합니다. 다음 실행 때 필요한 파일만 다시 받습니다.",
            CleanupKind.DirectoryFiles, RiskLevel.Low, requiresAdmin: false, defaultEnabled: true,
            RobloxCaches, effectNote: "다음 실행 때 다시 받음"),

        new CleanupTarget("cache.roblox.assets", "Roblox 에셋 캐시",
            "Roblox가 게임 에셋을 미리 받아 둔 저장소(rbx-storage)를 비웁니다. 실행 중이면 잠긴 파일은 건너뜁니다.",
            CleanupKind.DirectoryFiles, RiskLevel.Medium, requiresAdmin: false, defaultEnabled: false,
            RobloxAssetCaches, effectNote: "다음 접속 때 에셋 재다운로드"),

        new CleanupTarget("steam.shadercache", "Steam 셰이더 캐시",
            "Steam 라이브러리의 shadercache를 삭제합니다. 게임 첫 실행 시 다시 컴파일됩니다.",
            CleanupKind.DirectoryFiles, RiskLevel.Low, requiresAdmin: false, defaultEnabled: true,
            SteamShaderCaches, effectNote: "첫 실행 느려짐"),

        new CleanupTarget("deliveryopt.cache", "배달 최적화 캐시",
            "Windows 업데이트 배포 캐시를 삭제합니다. 진행 중인 다운로드가 중단될 수 있습니다.",
            CleanupKind.DirectoryFiles, RiskLevel.Medium, requiresAdmin: true, defaultEnabled: false,
            DeliveryOptimizationCache, effectNote: "업데이트 다운로드 중단 가능"),

        new CleanupTarget("recycle.bin", "휴지통 비우기",
            "모든 드라이브의 휴지통을 비웁니다. 삭제한 파일은 복구할 수 없습니다.",
            CleanupKind.RecycleBin, RiskLevel.Low, requiresAdmin: false, defaultEnabled: true,
            () => Array.Empty<string>()),

        new CleanupTarget("windows.old", "이전 Windows 설치",
            "C:\\Windows.old 를 삭제합니다. 이전 버전으로 되돌릴 수 없게 됩니다.",
            CleanupKind.DirectoryFiles, RiskLevel.High, requiresAdmin: true, defaultEnabled: false,
            () => Paths(Path.Combine(Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\", "Windows.old")),
            effectNote: "복구 불가 · High 위험"),

        new CleanupTarget("upgrade.leftovers", "Windows 업그레이드 잔여물",
            "$WINDOWS.~BT, $WINDOWS.~WS 폴더를 삭제합니다. 이전 버전으로 되돌릴 수 없습니다.",
            CleanupKind.DirectoryFiles, RiskLevel.High, requiresAdmin: true, defaultEnabled: false,
            UpgradeLeftovers, effectNote: "롤백 불가 · High 위험")
    };

    private static IReadOnlyList<string> Paths(params string[] candidates) =>
        candidates.Where(p => !string.IsNullOrWhiteSpace(p) && Directory.Exists(p)).ToArray();

    private static IReadOnlyList<string> ProfileCaches(string profilesRoot, params string[] cacheNames)
    {
        var result = new List<string>();

        try
        {
            if (!Directory.Exists(profilesRoot))
            {
                return result;
            }

            foreach (var profile in Directory.GetDirectories(profilesRoot))
            {
                foreach (var cacheName in cacheNames)
                {
                    var path = Path.Combine(profile, cacheName);
                    if (Directory.Exists(path))
                    {
                        result.Add(path);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Infrastructure.Log.Warn($"캐시 경로 조회 실패({profilesRoot}): {ex.Message}");
        }

        return result;
    }

    private static IReadOnlyList<string> SteamCachePaths() =>
        Paths(SteamRoots()
            .SelectMany(root => new[]
            {
                Path.Combine(root, "appcache"),
                Path.Combine(root, "htmlcache")
            })
            .ToArray());

    /// <summary>Steam 설치 경로 (Program Files, C:\Steam, 레지스트리).</summary>
    private static IReadOnlyList<string> SteamRoots()
    {
        var roots = new List<string>();

        foreach (var variable in new[] { "ProgramFiles(x86)", "ProgramFiles" })
        {
            var root = Environment.GetEnvironmentVariable(variable);
            if (!string.IsNullOrWhiteSpace(root))
            {
                roots.Add(Path.Combine(root, @"Steam"));
            }
        }

        roots.Add(@"C:\Steam");
        roots.AddRange(SteamInstallRoots());

        return roots.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static IReadOnlyList<string> BrowserCaches()
    {
        var paths = new List<string>();

        paths.AddRange(ProfileCaches(
            Path.Combine(LocalAppData, @"Naver\Naver Whale\User Data"),
            "Cache", "Code Cache", "GPUCache"));

        paths.AddRange(ProfileCaches(
            Path.Combine(LocalAppData, @"BraveSoftware\Brave-Browser\User Data"),
            "Cache", "Code Cache", "GPUCache"));

        paths.AddRange(ProfileCaches(
            Path.Combine(LocalAppData, @"Vivaldi\User Data"),
            "Cache", "Code Cache", "GPUCache"));

        foreach (var opera in new[] { "Opera Stable", "Opera GX Stable" })
        {
            var root = Path.Combine(LocalAppData, "Opera Software", opera);
            paths.AddRange(Paths(
                Path.Combine(root, "Cache"),
                Path.Combine(root, "Code Cache"),
                Path.Combine(root, "GPUCache")));
        }

        return paths;
    }

    private static IReadOnlyList<string> ChatCaches()
    {
        var paths = new List<string>();

        paths.AddRange(Paths(
            Path.Combine(RoamingAppData, @"Microsoft\Teams\Cache"),
            Path.Combine(RoamingAppData, @"Microsoft\Teams\Code Cache"),
            Path.Combine(RoamingAppData, @"Microsoft\Teams\GPUCache"),
            Path.Combine(RoamingAppData, @"Slack\Cache"),
            Path.Combine(RoamingAppData, @"Slack\Code Cache"),
            Path.Combine(RoamingAppData, @"Slack\GPUCache"),
            Path.Combine(LocalAppData, @"Zoom\data\Cache")));

        paths.AddRange(ProfileCaches(
            Path.Combine(LocalAppData, @"Packages\MSTeams_8wekyb3d8bbwe\LocalCache\Microsoft\MSTeams\EBWebView"),
            "Cache", "Code Cache", "GPUCache"));

        return paths;
    }

    private static IReadOnlyList<string> SteamShaderCaches()
    {
        var candidates = new List<string>(
            SteamRoots().Select(root => Path.Combine(root, "steamapps", "shadercache")));

        foreach (var drive in DriveInfo.GetDrives())
        {
            if (!drive.IsReady || drive.DriveType != DriveType.Fixed)
            {
                continue;
            }

            var root = drive.RootDirectory.FullName;
            candidates.Add(Path.Combine(root, @"SteamLibrary\steamapps\shadercache"));
            candidates.Add(Path.Combine(root, @"Steam\steamapps\shadercache"));
            candidates.Add(Path.Combine(root, @"Games\SteamLibrary\steamapps\shadercache"));
        }

        return Paths(candidates.Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
    }

    private static IReadOnlyList<string> DeliveryOptimizationCache() =>
        Paths(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            @"Microsoft\Network\Downloader"));

    /// <summary>
    /// `앱\EBWebView\프로필\Cache` 형태로 흩어져 있는 WebView2 캐시만 모은다.
    /// 쿠키·로그인 정보가 있는 프로필 루트는 건드리지 않는다.
    /// </summary>
    private static IReadOnlyList<string> WebView2Caches()
    {
        var result = new List<string>();

        string[] apps;
        try
        {
            apps = Directory.GetDirectories(LocalAppData);
        }
        catch (Exception ex)
        {
            Infrastructure.Log.Warn($"WebView2 앱 폴더 조회 실패: {ex.Message}");
            return result;
        }

        foreach (var appDirectory in apps)
        {
            var webViewRoot = Path.Combine(appDirectory, "EBWebView");
            if (!Directory.Exists(webViewRoot))
            {
                continue;
            }

            try
            {
                foreach (var profile in Directory.GetDirectories(webViewRoot))
                {
                    foreach (var cacheName in new[] { "Cache", "Code Cache", "GPUCache" })
                    {
                        var path = Path.Combine(profile, cacheName);
                        if (Directory.Exists(path))
                        {
                            result.Add(path);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                // 한 앱 폴더가 잠겨 있어도 나머지 앱 캐시는 계속 찾는다.
                Infrastructure.Log.Warn($"WebView2 캐시 조회 실패({appDirectory}): {ex.Message}");
            }
        }

        return result;
    }

    /// <summary>Roblox 설치 파일·로그·패치 백업. 게임 설치본(Versions)은 건드리지 않는다.</summary>
    private static IReadOnlyList<string> RobloxCaches()
    {
        var root = Path.Combine(LocalAppData, "Roblox");

        // %TEMP%\Roblox는 '사용자 임시 파일' 대상과 겹치므로 여기서는 다루지 않는다.
        return Paths(
            Path.Combine(root, "Downloads"),
            Path.Combine(root, "logs"),
            Path.Combine(root, "OTAPatchBackups"));
    }

    /// <summary>Roblox 에셋 캐시(rbx-storage). 실행 중이면 잠긴 파일은 엔진이 건너뛴다.</summary>
    private static IReadOnlyList<string> RobloxAssetCaches() =>
        Paths(Path.Combine(LocalAppData, @"Roblox\rbx-storage"));

    /// <summary>NVIDIA가 드라이버 설치 파일을 받아 두는 폴더. 설정이 든 config 폴더는 남긴다.</summary>
    private static IReadOnlyList<string> NvidiaDownloaderCaches()
    {
        var root = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            @"NVIDIA Corporation\Downloader");

        var result = new List<string>();

        try
        {
            if (!Directory.Exists(root))
            {
                return result;
            }

            foreach (var directory in Directory.GetDirectories(root))
            {
                if (string.Equals(Path.GetFileName(directory), "config", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                result.Add(directory);
            }
        }
        catch (Exception ex)
        {
            Infrastructure.Log.Warn($"NVIDIA 설치 캐시 경로 조회 실패: {ex.Message}");
        }

        return result;
    }

    private static IReadOnlyList<string> UpgradeLeftovers()
    {
        var root = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";

        return Paths(
            Path.Combine(root, "$WINDOWS.~BT"),
            Path.Combine(root, "$WINDOWS.~WS"));
    }

    /// <summary>레지스트리에 등록된 Steam 설치 경로 (다른 드라이브에 설치한 경우 포함).</summary>
    private static IReadOnlyList<string> SteamInstallRoots()
    {
        var result = new List<string>();

        var keys = new (RegistryKey Hive, string Path)[]
        {
            (Registry.CurrentUser, @"Software\Valve\Steam"),
            (Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Valve\Steam"),
            (Registry.LocalMachine, @"SOFTWARE\Valve\Steam")
        };

        foreach (var (hive, keyPath) in keys)
        {
            try
            {
                using var key = hive.OpenSubKey(keyPath);
                if (key?.GetValue("SteamPath") is string steamPath && !string.IsNullOrWhiteSpace(steamPath))
                {
                    result.Add(steamPath.Replace('/', '\\'));
                }
            }
            catch
            {
                // 레지스트리 접근 실패는 무시한다.
            }
        }

        return result;
    }
}
