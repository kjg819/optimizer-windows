using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Cleanup;

public enum CleanupKind
{
    /// <summary>디렉터리 안의 파일만 삭제한다 (디렉터리는 남긴다).</summary>
    DirectoryFiles,

    /// <summary>휴지통 비우기 (Shell API).</summary>
    RecycleBin
}

/// <summary>파일 정리 화면에서 묶어서 보여줄 분류.</summary>
public enum CleanupCategory
{
    /// <summary>임시 파일·로그·덤프·업그레이드 잔여물.</summary>
    Temp,

    /// <summary>브라우저·앱·셰이더·업데이트 캐시.</summary>
    Cache,

    /// <summary>휴지통.</summary>
    RecycleBin
}

/// <summary>정리 대상 ID → 분류 매핑.</summary>
public static class CleanupCategories
{
    private static readonly HashSet<string> TempIds = new(StringComparer.OrdinalIgnoreCase)
    {
        "temp.user",
        "temp.windows",
        "crash.dumps",
        "wer.reports",
        "logs.cbs",
        "minidump",
        "dump.livekernel",
        "windows.old",
        "upgrade.leftovers"
    };

    private static readonly HashSet<string> CacheIds = new(StringComparer.OrdinalIgnoreCase)
    {
        "prefetch",
        "thumbcache",
        "inetcache",
        "chrome.cache",
        "edge.cache",
        "firefox.cache",
        "browser.other",
        "shader.d3d",
        "shader.nvidia",
        "shader.amd",
        "discord.cache",
        "steam.appcache",
        "steam.shadercache",
        "chat.cache",
        "cache.webview2",
        "cache.npm",
        "cache.pip",
        "cache.nvidia",
        "cache.roblox",
        "cache.roblox.assets",
        "wu.download",
        "deliveryopt.cache",
        "cache.vscode",
        "cache.office.diag",
        "cache.java",
        "cache.vlc",
        "cache.teamviewer.logs"
    };

    public static CleanupCategory Of(string id)
    {
        if (string.Equals(id, "recycle.bin", StringComparison.OrdinalIgnoreCase))
        {
            return CleanupCategory.RecycleBin;
        }

        return TempIds.Contains(id) ? CleanupCategory.Temp : CleanupCategory.Cache;
    }

    /// <summary>카탈로그에 정의된 ID인지. 새 대상을 추가할 때 분류 누락을 테스트로 잡는다.</summary>
    public static bool IsKnown(string id) =>
        string.Equals(id, "recycle.bin", StringComparison.OrdinalIgnoreCase) ||
        TempIds.Contains(id) ||
        CacheIds.Contains(id);

    public static string Label(CleanupCategory category) => category switch
    {
        CleanupCategory.Temp => "임시 파일",
        CleanupCategory.Cache => "캐시",
        CleanupCategory.RecycleBin => "휴지통",
        _ => category.ToString()
    };
}

/// <summary>정리 대상 하나.</summary>
public sealed class CleanupTarget
{
    public CleanupTarget(
        string id,
        string name,
        string description,
        CleanupKind kind,
        RiskLevel risk,
        bool requiresAdmin,
        bool defaultEnabled,
        Func<IReadOnlyList<string>> resolvePaths,
        string pattern = "*",
        bool recursive = true,
        string? effectNote = null,
        CleanupCategory? category = null,
        TimeSpan minimumAge = default,
        IReadOnlySet<string>? excludedDirectoryNames = null)
    {
        Id = id;
        Name = name;
        Description = description;
        Kind = kind;
        Category = category ?? CleanupCategories.Of(id);
        Risk = risk;
        RequiresAdmin = requiresAdmin;
        DefaultEnabled = defaultEnabled;
        PathResolver = resolvePaths;
        Pattern = pattern;
        Recursive = recursive;
        EffectNote = effectNote;
        MinimumAge = minimumAge;
        ExcludedDirectoryNames = excludedDirectoryNames ??
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    }

    public string Id { get; }
    public string Name { get; }
    public string Description { get; }
    public CleanupKind Kind { get; }
    public CleanupCategory Category { get; }
    public RiskLevel Risk { get; }
    public bool RequiresAdmin { get; }
    public bool DefaultEnabled { get; }
    public string Pattern { get; }
    public bool Recursive { get; }
    public string? EffectNote { get; }

    /// <summary>이 시간보다 최근에 수정된 파일은 건드리지 않는다. (임시 파일 보호)</summary>
    public TimeSpan MinimumAge { get; }

    /// <summary>루트 바로 아래에서 건너뛸 폴더 이름. (예: %TEMP%\.net)</summary>
    public IReadOnlySet<string> ExcludedDirectoryNames { get; }

    /// <summary>실제로 존재하는 경로만 반환한다.</summary>
    public Func<IReadOnlyList<string>> PathResolver { get; }

    public IReadOnlyList<string> ExistingPaths => PathResolver().Where(Directory.Exists).ToList();

    public bool IsAvailable => Kind == CleanupKind.RecycleBin || ExistingPaths.Count > 0;
}
