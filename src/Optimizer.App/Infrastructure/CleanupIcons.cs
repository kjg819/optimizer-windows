using System.IO;
using Microsoft.Win32;
using Optimizer.Core.Cleanup;
using Optimizer.Core.Infrastructure;
using Optimizer.Core.Tweaks;

namespace Optimizer.Infrastructure;

/// <summary>파일 정리 대상에 표시할 앱/폴더 아이콘 경로를 찾는다.</summary>
public static class CleanupIcons
{
    public static string? Resolve(CleanupTarget target)
    {
        var specific = target.Id switch
        {
            "chrome.cache" => First(
                AppPath("chrome.exe"),
                ProgramFiles(@"Google\Chrome\Application\chrome.exe"),
                ProgramFilesX86(@"Google\Chrome\Application\chrome.exe")),
            "edge.cache" or "inetcache" => First(
                AppPath("msedge.exe"),
                ProgramFilesX86(@"Microsoft\Edge\Application\msedge.exe"),
                ProgramFiles(@"Microsoft\Edge\Application\msedge.exe")),
            "firefox.cache" => First(
                AppPath("firefox.exe"),
                ProgramFiles(@"Mozilla Firefox\firefox.exe"),
                ProgramFilesX86(@"Mozilla Firefox\firefox.exe")),
            "discord.cache" => First(AppPath("Discord.exe"), DiscordExe(), LocalAppData(@"Discord\Update.exe")),
            "steam.appcache" or "steam.shadercache" => First(AppPath("steam.exe"), SteamExe(), @"C:\Steam\steam.exe"),
            "browser.other" => First(
                AppPath("whale.exe"), AppPath("brave.exe"), AppPath("opera.exe"), AppPath("vivaldi.exe"),
                WhaleExe(), BraveExe(), OperaExe(), VivaldiExe()),
            "chat.cache" => First(AppPath("slack.exe"), AppPath("ms-teams.exe"), SlackExe(), TeamsExe()),
            "cache.nvidia" => First(AppPath("NVIDIA App.exe"), NvidiaAppExe()),
            "cache.webview2" => First(WebView2RuntimeExe()),
            "cache.roblox" or "cache.roblox.assets" => First(AppPath("RobloxPlayerBeta.exe"), RobloxPlayerExe()),
            "cache.vscode" => First(AppPath("Code.exe"), LocalAppData(@"Programs\Microsoft VS Code\Code.exe")),
            "cache.vlc" => First(AppPath("vlc.exe"), ProgramFiles(@"VideoLAN\VLC\vlc.exe"),
                ProgramFilesX86(@"VideoLAN\VLC\vlc.exe")),
            "cache.teamviewer.logs" => First(AppPath("TeamViewer.exe"),
                ProgramFiles(@"TeamViewer\TeamViewer.exe"),
                ProgramFilesX86(@"TeamViewer\TeamViewer.exe")),
            // 사용자 임시 파일은 폴더 아이콘이 가장 익숙하다.
            "temp.user" => First(Path.GetTempPath()),
            _ => null
        };

        // 설치된 앱의 아이콘만 여기서 돌려준다. 없으면 글리프/글자 아바타가 이어진다.
        return string.IsNullOrWhiteSpace(specific) ? null : specific;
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

    /// <summary>
    /// Windows 'App Paths'에 등록된 실행 파일 경로. 설치 위치가 달라도 잡힌다.
    /// (HKLM → HKCU 순서. 없으면 null)
    /// </summary>
    private static string? AppPath(string exeName)
    {
        foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
        {
            try
            {
                using var baseKey = RegistryValueCodec.OpenBase(hive);
                using var key = baseKey.OpenSubKey(
                    $@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\{exeName}", writable: false);

                var path = (key?.GetValue(null) as string)?.Trim().Trim('"');
                if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
                {
                    return path;
                }
            }
            catch (Exception ex)
            {
                Log.Warn($"App Paths 조회 실패({exeName}): {ex.Message}");
            }
        }

        return null;
    }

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
