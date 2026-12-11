using System.IO;
using Optimizer.Core.Cleanup;

namespace Optimizer.Infrastructure;

/// <summary>파일 정리 대상에 표시할 앱/폴더 아이콘 경로를 찾는다.</summary>
public static class CleanupIcons
{
    public static string? Resolve(CleanupTarget target)
    {
        var specific = target.Id switch
        {
            "chrome.cache" => First(
                ProgramFiles(@"Google\Chrome\Application\chrome.exe"),
                ProgramFilesX86(@"Google\Chrome\Application\chrome.exe")),
            "edge.cache" => First(
                ProgramFilesX86(@"Microsoft\Edge\Application\msedge.exe"),
                ProgramFiles(@"Microsoft\Edge\Application\msedge.exe")),
            "firefox.cache" => First(
                ProgramFiles(@"Mozilla Firefox\firefox.exe"),
                ProgramFilesX86(@"Mozilla Firefox\firefox.exe")),
            "discord.cache" => First(DiscordExe(), LocalAppData(@"Discord\Update.exe")),
            "steam.appcache" or "steam.shadercache" => First(SteamExe(), @"C:\Steam\steam.exe"),
            "browser.other" => First(WhaleExe(), BraveExe(), OperaExe(), VivaldiExe()),
            "chat.cache" => First(SlackExe(), TeamsExe()),
            "cache.nvidia" => First(NvidiaAppExe()),
            "cache.webview2" => First(WebView2RuntimeExe()),
            "cache.roblox" or "cache.roblox.assets" => First(RobloxPlayerExe()),
            _ => null
        };

        // 설치된 앱의 아이콘을 우선 쓰고, 없으면 화면이 첫 글자 아바타를 그린다.
        // 폴더 아이콘은 구분이 안 되므로 쓰지 않는다. (예전에는 favicon을 원격에서 받았다)
        return string.IsNullOrWhiteSpace(specific) ? SystemIconPath(target.Id) : specific;
    }

    private static string? SystemIconPath(string targetId)
    {
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var system32 = Environment.GetFolderPath(Environment.SpecialFolder.System);

        return targetId switch
        {
            "crash.dumps" or "wer.reports" or "minidump" =>
                Path.Combine(system32, "WerFault.exe"),
            "temp.windows" or "logs.cbs" or "wu.download" or "windows.old" or "upgrade.leftovers" or "dump.livekernel" =>
                windows,
            _ => null
        };
    }

    private static string ProgramFiles(string relative) =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), relative);

    private static string ProgramFilesX86(string relative) =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), relative);

    private static string LocalAppData(string relative) =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), relative);

    private static string? First(params string?[] candidates) =>
        candidates.FirstOrDefault(path =>
            !string.IsNullOrWhiteSpace(path) && (File.Exists(path) || Directory.Exists(path)));

    private static string? DiscordExe()
    {
        try
        {
            var root = LocalAppData("Discord");
            if (!Directory.Exists(root))
            {
                return null;
            }

            return Directory.GetDirectories(root, "app-*")
                .OrderByDescending(path => path, StringComparer.OrdinalIgnoreCase)
                .Select(path => Path.Combine(path, "Discord.exe"))
                .FirstOrDefault(File.Exists);
        }
        catch
        {
            return null;
        }
    }

    private static string? SteamExe() => First(
        ProgramFilesX86(@"Steam\steam.exe"),
        ProgramFiles(@"Steam\steam.exe"),
        @"C:\Steam\steam.exe",
        LocalAppData(@"Steam\steam.exe"));

    private static string? WhaleExe() => First(
        ProgramFiles(@"Naver\Naver Whale\Application\whale.exe"),
        LocalAppData(@"Naver\Naver Whale\Application\whale.exe"));

    private static string? BraveExe() => First(
        ProgramFiles(@"BraveSoftware\Brave-Browser\Application\brave.exe"),
        ProgramFilesX86(@"BraveSoftware\Brave-Browser\Application\brave.exe"));

    private static string? OperaExe() => First(
        LocalAppData(@"Programs\Opera\opera.exe"),
        LocalAppData(@"Programs\Opera GX\opera.exe"));

    private static string? VivaldiExe() => First(
        LocalAppData(@"Vivaldi\Application\vivaldi.exe"),
        ProgramFiles(@"Vivaldi\Application\vivaldi.exe"));

    private static string? SlackExe() => LocalAppData(@"slack\slack.exe");

    private static string? NvidiaAppExe() => First(
        ProgramFiles(@"NVIDIA Corporation\NVIDIA App\CEF\NVIDIA App.exe"),
        ProgramFiles(@"NVIDIA Corporation\NVIDIA App\NVIDIA App.exe"));

    /// <summary>설치된 WebView2 런타임 실행 파일 (가장 최신 버전).</summary>
    private static string? WebView2RuntimeExe()
    {
        var root = ProgramFilesX86(@"Microsoft\EdgeWebView\Application");

        try
        {
            if (!Directory.Exists(root))
            {
                return null;
            }

            return Directory.GetDirectories(root)
                .OrderByDescending(path => path, StringComparer.OrdinalIgnoreCase)
                .Select(path => Path.Combine(path, "msedgewebview2.exe"))
                .FirstOrDefault(File.Exists);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>설치된 Roblox 플레이어 실행 파일 (가장 최신 버전).</summary>
    private static string? RobloxPlayerExe()
    {
        var root = LocalAppData(@"Roblox\Versions");

        try
        {
            if (!Directory.Exists(root))
            {
                return null;
            }

            return Directory.GetDirectories(root)
                .OrderByDescending(path => path, StringComparer.OrdinalIgnoreCase)
                .Select(path => Path.Combine(path, "RobloxPlayerBeta.exe"))
                .FirstOrDefault(File.Exists);
        }
        catch
        {
            return null;
        }
    }

    private static string? TeamsExe() => First(        LocalAppData(@"Microsoft\Teams\current\Teams.exe"),
        LocalAppData(@"Microsoft\WindowsApps\ms-teams.exe"));
}
