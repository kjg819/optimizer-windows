using System.Text.Json;
using Optimizer.Core.Infrastructure;

namespace Optimizer.Core.Startup;

public enum StartupImpact
{
    /// <summary>실행 파일을 찾지 못해 판단할 수 없음.</summary>
    Unknown,

    Low,
    Medium,
    High
}

/// <summary>시작프로그램 하나의 부팅 영향도.</summary>
public sealed record StartupImpactResult(
    StartupImpact Impact,
    bool Measured,
    double Milliseconds,
    string Reason)
{
    public static StartupImpactResult Unknown(string reason) =>
        new(StartupImpact.Unknown, false, 0, reason);
}

/// <summary>
/// 시작프로그램의 부팅 영향도를 판단한다.
///
/// 1) 관리자 권한이면 Windows 부팅 진단 로그
///    (Microsoft-Windows-Diagnostics-Performance/Operational, 이벤트 101·109·110)에서
///    항목별 실제 소요 시간을 읽어 작업 관리자와 같은 기준(300ms/1s)으로 분류한다.
/// 2) 로그를 읽을 수 없거나 해당 항목 기록이 없으면 실행 파일 크기·유형으로 추정하고,
///    결과에 '추정'임을 명시한다.
/// </summary>
public sealed class StartupImpactAnalyzer
{
    private const string LogName = "Microsoft-Windows-Diagnostics-Performance/Operational";

    private const double LowThresholdMs = 300;
    private const double HighThresholdMs = 1000;

    /// <summary>시작할 때 부담이 큰 유형(런처·동기화·RGB/팬 유틸). 크기와 무관하게 적용한다.</summary>
    private static readonly string[] HeavyKeywords =
    {
        "steam", "epicgames", "epic launcher", "battle.net", "blizzard", "galaxyclient", "origin",
        "ubisoft", "uplay", "riotclient", "eadesktop", "ea app",
        "onedrive", "dropbox", "googledrive", "icloud", "pcloud", "backup",
        "launcher", "icue", "synapse", "armoury", "g hub", "ghub", "afterburner",
        "wallpaper", "adobe", "creative cloud", "teams", "slack", "discord", "spotify"
    };

    /// <summary>가벼운 도우미 유형. 실행 파일이 어느 정도 클 때만 부담으로 본다.</summary>
    private static readonly string[] LightKeywords =
    {
        "update", "updater", "upgrade", "installer", "agent", "helper", "booster",
        "assist", "tray", "sync", "rgb", "fan control"
    };

    private const long LightKeywordSizeBytes = 10L * 1024 * 1024;
    private const long MediumSizeBytes = 40L * 1024 * 1024;
    private const long HighSizeBytes = 120L * 1024 * 1024;

    public async Task<IReadOnlyDictionary<string, StartupImpactResult>> AnalyzeAsync(
        IReadOnlyList<StartupEntry> entries,
        Func<StartupEntry, string?> targetResolver,
        CancellationToken ct = default)
    {
        return await Task.Run(() =>
        {
            var measured = ReadMeasuredTimes(ct);
            var map = new Dictionary<string, StartupImpactResult>(StringComparer.OrdinalIgnoreCase);

            foreach (var entry in entries)
            {
                ct.ThrowIfCancellationRequested();

                string? target;
                try
                {
                    target = targetResolver(entry);
                }
                catch
                {
                    target = null;
                }

                map[entry.Id] = Classify(entry, target, measured);
            }

            return (IReadOnlyDictionary<string, StartupImpactResult>)map;
        }, ct);
    }

    private static StartupImpactResult Classify(
        StartupEntry entry,
        string? targetPath,
        IReadOnlyDictionary<string, double> measured)
    {
        var fileName = string.IsNullOrWhiteSpace(targetPath)
            ? null
            : Path.GetFileNameWithoutExtension(targetPath);

        // 1) 측정값 우선
        foreach (var key in new[] { fileName, Path.GetFileName(targetPath), entry.Name })
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                continue;
            }

            if (measured.TryGetValue(key, out var ms) && ms > 0)
            {
                var impact = ms switch
                {
                    < LowThresholdMs => StartupImpact.Low,
                    < HighThresholdMs => StartupImpact.Medium,
                    _ => StartupImpact.High
                };

                return new StartupImpactResult(
                    impact,
                    Measured: true,
                    ms,
                    $"부팅 진단 로그 측정값: {ms:0}ms (Windows 기준 300ms/1초)");
            }
        }

        // 2) 추정
        if (string.IsNullOrWhiteSpace(targetPath) || !File.Exists(targetPath))
        {
            return StartupImpactResult.Unknown("실행 파일을 찾지 못해 영향도를 추정하지 못했습니다.");
        }

        long size;
        try
        {
            size = new FileInfo(targetPath).Length;
        }
        catch
        {
            size = 0;
        }

        var haystack = $"{entry.Name} {Path.GetFileName(targetPath)} {targetPath}".ToLowerInvariant();
        var heavyMatch = HeavyKeywords.FirstOrDefault(haystack.Contains);

        if (size >= HighSizeBytes)
        {
            return new StartupImpactResult(StartupImpact.High, false, 0,
                $"추정: 실행 파일이 {FormatSize(size)}로 큽니다.");
        }

        if (size >= MediumSizeBytes)
        {
            return new StartupImpactResult(StartupImpact.Medium, false, 0,
                $"추정: 실행 파일이 {FormatSize(size)}입니다.");
        }

        if (heavyMatch is not null)
        {
            return new StartupImpactResult(StartupImpact.Medium, false, 0,
                $"추정: 런처·동기화·RGB 유형('{heavyMatch}')은 시작 시 부담이 큰 편입니다.");
        }

        var lightMatch = LightKeywords.FirstOrDefault(haystack.Contains);
        if (lightMatch is not null && size >= LightKeywordSizeBytes)
        {
            return new StartupImpactResult(StartupImpact.Medium, false, 0,
                $"추정: 업데이터·도우미 유형('{lightMatch}')이고 실행 파일이 {FormatSize(size)}입니다.");
        }

        return new StartupImpactResult(StartupImpact.Low, false, 0,
            size > 0 ? $"추정: 작은 실행 파일({FormatSize(size)})입니다." : "추정: 부담이 크지 않은 항목입니다.");
    }

    /// <summary>부팅 진단 로그에서 항목별 소요 시간을 읽는다. 관리자 권한이 필요하다.</summary>
    private static IReadOnlyDictionary<string, double> ReadMeasuredTimes(CancellationToken ct)
    {
        var result = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

        if (!AdminGuard.IsElevated)
        {
            return result;
        }

        var script =
            "$ErrorActionPreference='SilentlyContinue'; " +
            $"$ev = Get-WinEvent -LogName '{LogName}' -MaxEvents 400 " +
            "-FilterXPath \"*[System[(EventID=101 or EventID=109 or EventID=110)]]\"; " +
            "$rows = @(); foreach($e in @($ev)){ try { $x = [xml]$e.ToXml(); $d = @{}; " +
            "foreach($n in $x.Event.EventData.Data){ if($n.Name){ $d[[string]$n.Name] = [string]$n.'#text' } }; " +
            "$rows += [pscustomobject]@{ n = [string]$d['Name']; f = [string]$d['File Name']; t = [double]$d['Total Time'] } " +
            "} catch {} }; ConvertTo-Json -InputObject @($rows) -Compress -Depth 3";

        var output = ProcessRunner.RunPowerShell(script, 60_000, ct);

        if (!output.IsSuccess || string.IsNullOrWhiteSpace(output.Output))
        {
            return result;
        }

        try
        {
            using var document = JsonDocument.Parse(output.Output);
            if (document.RootElement.ValueKind != JsonValueKind.Array)
            {
                return result;
            }

            foreach (var element in document.RootElement.EnumerateArray())
            {
                if (element.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                var total = element.TryGetProperty("t", out var t) && t.TryGetDouble(out var parsed) ? parsed : 0;
                if (total <= 0)
                {
                    continue;
                }

                foreach (var field in new[] { "f", "n" })
                {
                    if (!element.TryGetProperty(field, out var value))
                    {
                        continue;
                    }

                    var key = value.GetString();
                    if (string.IsNullOrWhiteSpace(key))
                    {
                        continue;
                    }

                    key = key.Trim();
                    if (result.TryGetValue(key, out var existing) && existing >= total)
                    {
                        continue;
                    }

                    result[key] = total;
                }
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"부팅 진단 로그 파싱 실패: {ex.Message}");
        }

        return result;
    }

    private static string FormatSize(long bytes) => bytes switch
    {
        >= 1024L * 1024 * 1024 => $"{bytes / 1024.0 / 1024 / 1024:0.0}GB",
        >= 1024L * 1024 => $"{bytes / 1024.0 / 1024:0.#}MB",
        >= 1024 => $"{bytes / 1024.0:0}KB",
        _ => $"{bytes}B"
    };
}
