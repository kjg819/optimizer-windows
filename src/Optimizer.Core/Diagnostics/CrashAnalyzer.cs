using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Optimizer.Core.Diagnostics;

/// <summary>크래시·하드웨어 오류 이벤트 한 건.</summary>
public sealed record CrashEvent(
    DateTimeOffset Time,
    string Source,
    string Summary,
    string Detail,
    int EventId)
{
    /// <summary>블루스크린 코드 설명. 코드가 없으면 null.</summary>
    public string? Explanation => BugCheckCatalog.DescribeFromText(Summary);

    public bool HasExplanation => !string.IsNullOrWhiteSpace(Explanation);
}

/// <summary>Crash Analyzer 요약 결과.</summary>
public sealed record CrashReport(
    IReadOnlyList<CrashEvent> Events,
    string Headline,
    string Detail,
    string? Error);

/// <summary>
/// 시스템·응용 프로그램 이벤트 로그에서 최근 크래시를 읽어 한 줄로 요약한다.
/// 읽기 전용이며 어떤 설정도 바꾸지 않는다.
/// </summary>
public sealed class CrashAnalyzer
{
    private const int MaxScanPerLog = 2000;

    public Task<CrashReport> AnalyzeAsync(
        TimeSpan window,
        int maxEvents = 30,
        CancellationToken ct = default) =>
        Task.Run(() => Analyze(window, maxEvents, ct), ct);

    private static CrashReport Analyze(TimeSpan window, int maxEvents, CancellationToken ct)
    {
        if (window <= TimeSpan.Zero)
        {
            window = TimeSpan.FromDays(7);
        }

        maxEvents = Math.Clamp(maxEvents, 1, 200);
        var cutoff = DateTimeOffset.Now - window;
        var events = new List<CrashEvent>();
        var errors = new List<string>();

        ReadLog("System", cutoff, maxEvents, events, errors, ct);
        ReadLog("Application", cutoff, maxEvents, events, errors, ct);

        var list = events
            .OrderByDescending(item => item.Time)
            .Take(maxEvents)
            .ToList();

        var error = errors.Count == 0 ? null : string.Join(" / ", errors.Distinct());

        if (list.Count == 0)
        {
            return new CrashReport(
                list,
                error is null ? "최근 크래시 기록이 없습니다." : "이벤트 로그를 읽지 못했습니다.",
                error ?? $"{window.TotalDays:0}일 동안 시스템·응용 프로그램 로그 확인 완료",
                error);
        }

        var headline = list.Count == 1
            ? list[0].Summary
            : $"최신: {list[0].Summary} 외 {list.Count - 1}건";

        var detail = $"최근 {window.TotalDays:0}일 · {list.Count}건 · 최신 {list[0].Time:MM-dd HH:mm}";
        if (error is not null)
        {
            detail += " · 일부 로그 읽기 실패";
        }

        return new CrashReport(list, headline, detail, error);
    }

    private static void ReadLog(
        string logName,
        DateTimeOffset cutoff,
        int maxEvents,
        List<CrashEvent> events,
        List<string> errors,
        CancellationToken ct)
    {
        var before = events.Count;
        string? filterError = null;

        try
        {
            // 기간 필터를 XPath로 넘겨, 로그가 많아도 7일 밖 이벤트를 읽지 않는다.
            var cutoffUtc = cutoff.UtcDateTime.ToString(
                "yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
            var query = new EventLogQuery(
                logName,
                PathType.LogName,
                $"*[System[TimeCreated[@SystemTime>='{cutoffUtc}']]]")
            {
                ReverseDirection = true
            };

            ReadLogCore(query, cutoff, maxEvents, events, ct);
            return;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            // XPath 필터가 지원되지 않는 로그/OS에서는 필터 없이 다시 읽는다.
            filterError = ex.Message;

            if (events.Count > before)
            {
                events.RemoveRange(before, events.Count - before);
            }
        }

        try
        {
            var fallback = new EventLogQuery(logName, PathType.LogName)
            {
                ReverseDirection = true
            };

            ReadLogCore(fallback, cutoff, maxEvents, events, ct);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            errors.Add($"{logName}: {filterError} / {ex.Message}");
        }
    }

    private static void ReadLogCore(
        EventLogQuery query,
        DateTimeOffset cutoff,
        int maxEvents,
        List<CrashEvent> events,
        CancellationToken ct)
    {
        using var reader = new EventLogReader(query);
        var scanned = 0;

        while (scanned < MaxScanPerLog && events.Count < maxEvents)
        {
            ct.ThrowIfCancellationRequested();

            using var record = reader.ReadEvent();
            if (record is null)
            {
                break;
            }

            scanned++;
            var time = record.TimeCreated is { } created
                ? new DateTimeOffset(created)
                : DateTimeOffset.MinValue;

            if (time != DateTimeOffset.MinValue && time < cutoff)
            {
                break;
            }

            var properties = new List<object?>();
            try
            {
                foreach (var property in record.Properties)
                {
                    properties.Add(property.Value);
                }
            }
            catch
            {
                // 속성을 읽지 못해도 메시지로 요약할 수 있다.
            }

            var crash = CrashEventClassifier.Classify(
                record.Id,
                record.ProviderName ?? string.Empty,
                FormatMessage(record),
                properties);

            if (crash is not null)
            {
                events.Add(crash with { Time = time });
            }
        }
    }

    private static string FormatMessage(EventRecord record)
    {
        try
        {
            return record.FormatDescription() ?? string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }
}

/// <summary>이벤트 ID·제공자·메시지를 사람이 읽는 한 줄로 바꾼다.</summary>
public static class CrashEventClassifier
{
    private static readonly Regex BugcheckRegex = new(
        @"0x[0-9a-fA-F]{8}",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static CrashEvent? Classify(
        int eventId,
        string provider,
        string message,
        IReadOnlyList<object?>? properties = null)
    {
        var detail = FirstLine(message);

        if (eventId == 41)
        {
            var bugcheck = properties is { Count: > 0 } ? ToUInt64(properties[0]) : 0;
            var summary = bugcheck > 0
                ? $"블루스크린 0x{bugcheck:X8}"
                : "예기치 않은 종료 (전원 끊김/강제 종료)";

            return new CrashEvent(default, "Kernel-Power", summary, detail, eventId);
        }

        if (eventId == 1001 && provider.Contains("WER-SystemErrorReporting", StringComparison.OrdinalIgnoreCase))
        {
            var match = BugcheckRegex.Match(message);
            var summary = match.Success
                ? $"블루스크린 {match.Value}"
                : "시스템 오류 보고서";

            return new CrashEvent(default, "WER", summary, detail, eventId);
        }

        if (provider.Contains("WHEA-Logger", StringComparison.OrdinalIgnoreCase))
        {
            return new CrashEvent(default, "WHEA", "하드웨어 오류 (WHEA)", detail, eventId);
        }

        if (eventId == 1000 && provider.Contains("Application Error", StringComparison.OrdinalIgnoreCase))
        {
            return new CrashEvent(default, "Application Error", "앱 크래시", detail, eventId);
        }

        if (eventId == 1026 && provider.Contains(".NET Runtime", StringComparison.OrdinalIgnoreCase))
        {
            return new CrashEvent(default, ".NET Runtime", ".NET 예외", detail, eventId);
        }

        if (eventId == 1002 && provider.Contains("Application Hang", StringComparison.OrdinalIgnoreCase))
        {
            return new CrashEvent(default, "Application Hang", "앱 응답 없음", detail, eventId);
        }

        return null;
    }

    private static string FirstLine(string message)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return "세부 정보 없음";
        }

        var line = message
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(value => value.Trim())
            .FirstOrDefault(value => value.Length > 0) ?? "세부 정보 없음";

        return line.Length <= 180 ? line : line[..180] + "…";
    }

    private static ulong ToUInt64(object? value)
    {
        try
        {
            return value is null ? 0 : Convert.ToUInt64(value);
        }
        catch
        {
            return 0;
        }
    }
}
