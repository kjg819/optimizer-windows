using System.IO;
using System.Text.Json;
using Optimizer.Core.Infrastructure;
using Optimizer.Core.Updates;

namespace Optimizer.Infrastructure;

/// <summary>업데이트 확인 결과.</summary>
internal sealed record UpdateCheckResult(
    bool Checked,
    Version CurrentVersion,
    UpdateInfo? Update,
    string? Error)
{
    public bool HasUpdate => Update is not null;
}

internal sealed class UpdateCheckCache
{
    public DateTimeOffset CheckedAtUtc { get; set; }
    public string? LatestVersion { get; set; }
    public string? ReleaseName { get; set; }
    public string? ReleaseUrl { get; set; }
}

/// <summary>
/// GitHub 최신 릴리스 확인 + 24시간 캐시.
/// 자동 다운로드·설치는 하지 않는다.
/// </summary>
internal sealed class UpdateService
{
    private static readonly TimeSpan CacheLifetime = TimeSpan.FromHours(24);
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly UpdateChecker _checker = new();

    public async Task<UpdateCheckResult> CheckAsync(bool force, CancellationToken ct = default)
    {
        var current = CurrentVersion();
        var settings = AppSettings.Load();

        if (!force && !settings.CheckForUpdates)
        {
            return new UpdateCheckResult(false, current, null, null);
        }

        if (!force)
        {
            var cached = LoadCache();
            if (cached is not null && DateTimeOffset.UtcNow - cached.CheckedAtUtc < CacheLifetime)
            {
                return new UpdateCheckResult(true, current, FromCache(cached, current), null);
            }
        }

        try
        {
            var update = await _checker.CheckAsync(current, ct);
            SaveCache(new UpdateCheckCache
            {
                CheckedAtUtc = DateTimeOffset.UtcNow,
                LatestVersion = update?.Version.ToString(),
                ReleaseName = update?.ReleaseName,
                ReleaseUrl = update?.ReleaseUrl
            });

            return new UpdateCheckResult(true, current, update, null);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            Log.Warn($"업데이트 확인 실패: {ex.Message}");
            return new UpdateCheckResult(false, current, null, "업데이트를 확인하지 못했습니다.");
        }
    }

    public static Version CurrentVersion()
    {
        var version = typeof(App).Assembly.GetName().Version ?? new Version(1, 0, 0);
        return new Version(version.Major, version.Minor, Math.Max(0, version.Build));
    }

    /// <summary>업데이트 릴리스 링크는 GitHub HTTPS 주소만 연다. (로컬 캐시 변조 대비)</summary>
    public static bool IsTrustedReleaseUrl(string? url) => UrlGuard.IsTrustedReleaseUrl(url);

    private static UpdateInfo? FromCache(UpdateCheckCache cache, Version current)
    {
        if (string.IsNullOrWhiteSpace(cache.LatestVersion) ||
            !Version.TryParse(cache.LatestVersion, out var latest) ||
            latest <= current ||
            string.IsNullOrWhiteSpace(cache.ReleaseUrl))
        {
            return null;
        }

        var name = string.IsNullOrWhiteSpace(cache.ReleaseName)
            ? $"v{latest}"
            : cache.ReleaseName;

        return new UpdateInfo(
            latest,
            $"v{latest}",
            name,
            cache.ReleaseUrl,
            null);
    }

    private static UpdateCheckCache? LoadCache()
    {
        try
        {
            if (!File.Exists(AppPaths.UpdateCheck))
            {
                return null;
            }

            var json = File.ReadAllText(AppPaths.UpdateCheck);
            return JsonSerializer.Deserialize<UpdateCheckCache>(json, JsonOptions);
        }
        catch (Exception ex)
        {
            Log.Warn($"업데이트 캐시를 읽지 못했습니다: {ex.Message}");
            return null;
        }
    }

    private static void SaveCache(UpdateCheckCache cache)
    {
        try
        {
            AppPaths.EnsureCreated();
            var json = JsonSerializer.Serialize(cache, JsonOptions);
            var temp = AppPaths.UpdateCheck + ".tmp";
            File.WriteAllText(temp, json);
            File.Move(temp, AppPaths.UpdateCheck, overwrite: true);
        }
        catch (Exception ex)
        {
            Log.Warn($"업데이트 캐시를 저장하지 못했습니다: {ex.Message}");
        }
    }
}
