using Microsoft.Win32;
using Optimizer.Core.Infrastructure;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Cleanup;

/// <summary>
/// 정리 대상 카탈로그. 메타데이터와 경로는 cleanup.json에서 읽고,
/// 프로필 스캔·Steam 경로 탐색 같은 동작만 코드로 처리한다.
/// </summary>
public static class CleanupCatalog
{
    public static IReadOnlyList<CleanupTarget> CreateAll() =>
        CreateAll(CleanupDefinitions.Current.Targets);

    /// <summary>지정한 정의 목록으로 카탈로그를 만든다. 테스트·정의 미리보기용.</summary>
    public static IReadOnlyList<CleanupTarget> CreateAll(IReadOnlyList<CleanupDefinition> definitions)
    {
        var result = new List<CleanupTarget>();

        foreach (var definition in definitions)
        {
            var target = Create(definition);
            if (target is not null)
            {
                result.Add(target);
            }
        }

        return result;
    }

    private static CleanupTarget? Create(CleanupDefinition definition)
    {
        var kind = definition.Kind == "recycle" ? CleanupKind.RecycleBin : CleanupKind.DirectoryFiles;
        var risk = definition.Risk switch
        {
            "high" => RiskLevel.High,
            "medium" => RiskLevel.Medium,
            _ => RiskLevel.Low
        };

        CleanupCategory? category = definition.Category switch
        {
            "temp" => CleanupCategory.Temp,
            "cache" => CleanupCategory.Cache,
            "recycle" => CleanupCategory.RecycleBin,
            _ => null
        };

        Func<IReadOnlyList<string>>? resolve = definition.Resolver switch
        {
            "paths" => () => ResolveMixed(definition),
            "webview2" => () => WebView2Caches(
                Expand(definition.Paths.FirstOrDefault() ?? "%LOCALAPPDATA%"),
                definition.Caches),
            "steam-appcache" => () => SteamSubPaths(definition.Paths),
            "steam-shadercache" => () => SteamShaderCaches(definition.Paths),
            "nvidia-downloader" => () => NvidiaDownloaderCaches(definition.Paths, definition.Exclude),
            "recycle" => () => Array.Empty<string>(),
            _ => null
        };

        if (resolve is null)
        {
            Log.Warn($"알 수 없는 정리 리졸버({definition.Id}): {definition.Resolver}");
            return null;
        }

        return new CleanupTarget(
            definition.Id,
            definition.Name,
            definition.Description,
            kind,
            risk,
            definition.RequiresAdmin,
            definition.DefaultEnabled,
            resolve,
            definition.Pattern,
            definition.Recursive,
            definition.EffectNote,
            category,
            definition.Id is "temp.user" or "temp.windows"
                ? TimeSpan.FromHours(24)
                : TimeSpan.Zero,
            definition.Id is "temp.user"
                ? TempExcludedDirectories
                : null);
    }

    /// <summary>앱이 풀어 둔 단일 파일 실행 폴더(.net)는 정리하지 않는다.</summary>
    private static readonly IReadOnlySet<string> TempExcludedDirectories =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".net" };

    /// <summary>고정 경로 + 프로필 스캔을 함께 처리한다.</summary>
    private static IReadOnlyList<string> ResolveMixed(CleanupDefinition definition)
    {
        var result = new List<string>();
        result.AddRange(Paths(definition.Paths.Select(Expand).ToArray()));

        foreach (var profileRoot in definition.ProfileRoots)
        {
            var root = Expand(profileRoot.Path);

            if (profileRoot.RootIsProfile)
            {
                foreach (var cache in definition.Caches)
                {
                    var path = Path.Combine(root, cache);
                    if (Directory.Exists(path))
                    {
                        result.Add(path);
                    }
                }
            }
            else
            {
                result.AddRange(ProfileCaches(root, definition.Caches.ToArray()));
            }
        }

        return result.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private static string Expand(string template) =>
        Environment.ExpandEnvironmentVariables(template);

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
            Log.Warn($"캐시 경로 조회 실패({profilesRoot}): {ex.Message}");
        }

        return result;
    }

    /// <summary>Steam 설치 루트 아래의 하위 경로(appcache, htmlcache 등).</summary>
    private static IReadOnlyList<string> SteamSubPaths(IReadOnlyList<string> subPaths) =>
        Paths(SteamRoots()
            .SelectMany(root => subPaths.Select(sub => Path.Combine(root, sub)))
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

    /// <summary>Steam 라이브러리(다른 드라이브 포함)의 shadercache.</summary>
    private static IReadOnlyList<string> SteamShaderCaches(IReadOnlyList<string> subPaths)
    {
        var candidates = new List<string>();

        foreach (var subPath in subPaths)
        {
            candidates.AddRange(SteamRoots().Select(root => Path.Combine(root, subPath)));

            foreach (var drive in DriveInfo.GetDrives())
            {
                if (!drive.IsReady || drive.DriveType != DriveType.Fixed)
                {
                    continue;
                }

                var root = drive.RootDirectory.FullName;
                candidates.Add(Path.Combine(root, "SteamLibrary", subPath));
                candidates.Add(Path.Combine(root, "Steam", subPath));
                candidates.Add(Path.Combine(root, @"Games\SteamLibrary", subPath));
            }
        }

        return Paths(candidates.Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
    }

    /// <summary>
    /// `앱\EBWebView\프로필\Cache` 형태로 흩어져 있는 WebView2 캐시만 모은다.
    /// 쿠키·로그인 정보가 있는 프로필 루트는 건드리지 않는다.
    /// </summary>
    private static IReadOnlyList<string> WebView2Caches(string localAppData, IReadOnlyList<string> cacheNames)
    {
        var result = new List<string>();

        string[] apps;
        try
        {
            apps = Directory.GetDirectories(localAppData);
        }
        catch (Exception ex)
        {
            Log.Warn($"WebView2 앱 폴더 조회 실패: {ex.Message}");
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
                // 한 앱 폴더가 잠겨 있어도 나머지 앱 캐시는 계속 찾는다.
                Log.Warn($"WebView2 캐시 조회 실패({appDirectory}): {ex.Message}");
            }
        }

        return result;
    }

    /// <summary>NVIDIA가 드라이버 설치 파일을 받아 두는 폴더. 설정이 든 config 폴더는 남긴다.</summary>
    private static IReadOnlyList<string> NvidiaDownloaderCaches(
        IReadOnlyList<string> roots,
        IReadOnlyList<string> exclude)
    {
        var result = new List<string>();

        foreach (var root in roots.Select(Expand))
        {
            try
            {
                if (!Directory.Exists(root))
                {
                    continue;
                }

                foreach (var directory in Directory.GetDirectories(root))
                {
                    var name = Path.GetFileName(directory);
                    if (exclude.Any(e => string.Equals(e, name, StringComparison.OrdinalIgnoreCase)))
                    {
                        continue;
                    }

                    result.Add(directory);
                }
            }
            catch (Exception ex)
            {
                Log.Warn($"NVIDIA 설치 캐시 경로 조회 실패({root}): {ex.Message}");
            }
        }

        return result;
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
